using Cacheing.Contracts;
using Haiyu.Controls.Models;
using Haiyu.Models.Dialogs;
using Haiyu.Models.Enums;
using Haiyu.DynamicIsland.Views.ServerSelect.Services;
using Waves.Core.Models.Enums;
using Waves.Core.Models.Messanger;
using Waves.Core.Models.Options;
using Waves.Core.Services;
using Waves.Core.Services.GameResourceProvider;
using Windows.ApplicationModel.DataTransfer;

namespace Haiyu.ViewModel.GameViewModels;

public abstract partial class KuroGameContextViewModelV2 : ViewModelBase, IHaiyuCacheOwner
{
    private const int ChartPointKeepSeconds = 5;
    private const int ChartMaxPoints = 300;
    private static readonly TimeSpan ChartPointInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan SeparatorRefreshInterval = TimeSpan.FromMilliseconds(500);

    private DateTime _lastDownloadPointTime = DateTime.MinValue;
    private DateTime _lastVerifyPointTime = DateTime.MinValue;
    private DateTime _lastDecompressPointTime = DateTime.MinValue;
    private DateTime _lastSeparatorRefreshTime = DateTime.MinValue;
    private long _progressRenderVersion;
    private GameContextStatus? _lastGameStatus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeResources))]
    [NotifyPropertyChangedFor(nameof(CanManageGameResources))]
    [NotifyPropertyChangedFor(nameof(IsActivityIndicatorActive))]
    public partial bool IsTransferPreparing { get; set; }
    public bool CanChangeResources => !IsTransferPreparing;
    public bool CanManageGameResources => EnableStartGameBth && !IsTransferPreparing;
    public bool IsActivityIndicatorActive => ProcessAction || IsTransferPreparing;

    public LoggerService Logger { get; }

    public GameResourceParameter ResourceParameter { get; set; } = new();
    public IGameContextV2 GameContext { get; private set; }
    public IAppContext<App> AppContext { get; }
    public IWindowManager WindowManager { get; }
    public IWallpaperService WallpaperService { get; }
    public IViewFactorys ViewFactory { get; }

    [ObservableProperty]
    public partial bool BunleBthEnable { get; set; } = false;

    protected KuroGameContextViewModelV2(IAppContext<App> appContext, IWindowManager windowManager)
    {
        this.Logger = Instance.Host.Services.GetRequiredKeyedService<LoggerService>("AppLog");

        AppContext = appContext;
        WindowManager = windowManager;
        CacheService = Instance.Host.Services.GetRequiredService<IHaiyuMemoryCacheService>();
        WallpaperService = Instance.Host.Services.GetRequiredService<IWallpaperService>();
        this.ViewFactory = Instance.Host.Services.GetRequiredService<IViewFactorys>();
        InitializeTransferChart();
        RegisterMessager();
    }

    private void RegisterMessager()
    {
        this.Messenger.Register<RefreshGamePageMessager>(this, RefreshGamePageMethod);
        this.Messenger.Register<SwitchGameServerRequestMessage>(this, OnSwitchGameServerRequested);
        this.Messenger.Register<RequestGameServerStateMessage>(this, OnRequestGameServerState);
    }

    private async void OnSwitchGameServerRequested(
        object recipient,
        SwitchGameServerRequestMessage message
    )
    {
        if (!IsAlive || message.GameType != this.GameType || message.Server is null)
            return;

        await WindowManager.Shell.TryInvokeAsync(() =>
        {
            if (!IsAlive || message.GameType != this.GameType)
                return Task.CompletedTask;

            var target = this.Servers?.FirstOrDefault(x =>
                string.Equals(x.Key, message.Server.Key, StringComparison.Ordinal)
            ) ?? message.Server;

            if (!string.Equals(this.SelectServer?.Key, target.Key, StringComparison.Ordinal))
            {
                this.SelectServer = target;
            }
            return Task.CompletedTask;
        });
    }

    private void OnRequestGameServerState(
        object recipient,
        RequestGameServerStateMessage message
    )
    {
        if (!IsAlive || this.Servers is not { Count: > 0 } || this.SelectServer is null)
            return;

        message.Reply(
            new GamePageServerContextChangedMessage(
                IsActive: true,
                GameType: this.GameType,
                Servers: this.Servers,
                CurrentServer: this.SelectServer
            )
        );
    }

    private void PublishServerContextChanged(bool isActive)
    {
        WeakReferenceMessenger.Default.Send(
            isActive
                ? new GamePageServerContextChangedMessage(
                    IsActive: true,
                    GameType: this.GameType,
                    Servers: this.Servers,
                    CurrentServer: this.SelectServer
                )
                : new GamePageServerContextChangedMessage(
                    IsActive: false,
                    GameType: this.GameType
                )
        );
    }

    private void RefreshGamePageMethod(object recipient, RefreshGamePageMessager message)
    {
        if (SelectServer is null)
            return;
        _ = RunWhileAliveAsync(_ => RefreshCoreAsync(SelectServer.ShowCard));
    }

    [RelayCommand]
    public Task Loaded() =>
        RunWhileAliveAsync(async token =>
        {
            this.Servers =
                this.GameType == GameType.Waves
                    ? ServerSelectService.GetWavesV2Games
                    : ServerSelectService.GetPunishV2Games;

            var openService =
                this.GameType == GameType.Waves
                    ? await AppSettings.GetWavesAutoOpenContextAsync(token)
                    : await AppSettings.GetPunishAutoOpenContextAsync(token);

            var selectServer = Servers.Where(x => x.Key == openService).FirstOrDefault();
            this.SelectServer = selectServer == null ? Servers[0] : selectServer;
            PublishServerContextChanged(isActive: true);
        });

    [ObservableProperty]
    public partial bool IsDx11Launcher { get; set; } = false;

    async partial void OnIsDx11LauncherChanged(bool value)
    {
        if (GameContext is null)
            return;
        await RunWhileAliveAsync(_ =>
            GameContext.GameLocalConfig.SaveConfigAsync(
                GameLocalSettingName.IsDx11,
                value == true ? "true" : "false"
            )
        );
    }

    #region 下载显示

    /// <summary>
    /// 选择下载路径显示
    /// </summary>
    [ObservableProperty]
    public partial Visibility GameInstallBthVisibility { get; set; } = Visibility.Collapsed;

    /// <summary>
    /// 定位游戏路径显示
    /// </summary>
    [ObservableProperty]
    public partial Visibility GameInputFolderBthVisibility { get; set; } = Visibility.Collapsed;

    /// <summary>
    /// 游戏下载中
    /// </summary>
    [ObservableProperty]
    public partial Visibility GameDownloadingBthVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial bool IsTransferChartLoaded { get; set; }

    partial void OnGameDownloadingBthVisibilityChanged(Visibility value)
    {
        IsTransferChartLoaded = value == Visibility.Visible;
    }

    [ObservableProperty]
    public partial Visibility GameLauncherBthVisibility { get; set; } = Visibility.Collapsed;

    [ObservableProperty]
    public partial string LauncherIcon { get; set; }

    [ObservableProperty]
    public partial ImageSource VersionLogo { get; set; }

    [ObservableProperty]
    public partial string LauncheContent { get; set; }

    [ObservableProperty]
    public partial string DisplayVersion { get; set; }
    #endregion

    [ObservableProperty]
    public partial string PauseIcon { get; set; }

    [ObservableProperty]
    public partial bool PauseStartEnable { get; set; } = true;

    [ObservableProperty]
    public partial string BottomBarContent { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanManageGameResources))]
    public partial bool EnableStartGameBth { get; set; } = false;

    [ObservableProperty]
    public partial ObservableCollection<ServerDisplay> Servers { get; set; }

    [ObservableProperty]
    public partial ServerDisplay SelectServer { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActivityIndicatorActive))]
    public partial bool ProcessAction { get; set; } = false;

    public abstract GameType GameType { get; }

    public IHaiyuMemoryCacheService CacheService { get; }

    [ObservableProperty]
    public partial string GameImageWallpaper { get; set; }

    [ObservableProperty]
    public partial string GameVideoWallpaper { get; set; }

    [RelayCommand]
    public void CopyWallpaperSource(WallpaperShowType sourceType)
    {
        var package = new DataPackage();
        if(sourceType == WallpaperShowType.Image)
        {
            package.SetText(this.GameImageWallpaper);
        }
        else
        {
            package.SetText(this.GameVideoWallpaper);
        }
        Clipboard.SetContent(package);

    }


    async partial void OnSelectServerChanged(ServerDisplay value)
    {
        if (value is null)
            return;
        PublishServerContextChanged(isActive: true);
        await SelectGameContextAsync(value.Key, value.ShowCard);
    }

    public async Task SelectGameContextAsync(string name, bool showCard)
    {
        if (!IsAlive)
            return;

        DetachProgress();
        IsTransferPreparing = false;
        ProcessAction = false;
        _lastGameStatus = null;
        var token = RestartLifetime();
        try
        {
            await Task.Delay(200, token);
            this.GameContext = Instance.Host.Services.GetRequiredKeyedService<IGameContextV2>(name);
            GameContext.ProgressState.OnProgressChanged += ProgressState_OnProgressChanged;
            GameContext.RuntimeStateChanged += GameContext_RuntimeStateChanged;
            _pageEvents = CancellationTokenSource.CreateLinkedTokenSource(token);
            _ = global::Haiyu.Services.DesktopPages.ObserveGameAsync(
                (global::Waves.Core.GameContext.KuroGameContextBaseV2)GameContext,
                name, WindowManager.Shell.GetWindow(), _pageEvents.Token);
            GameContext_RuntimeStateChanged(GameContext, GameContext.RuntimeState);
            CurrentProgressValue = 0;
            // 仅在存在进行中的任务状态时预先渲染，避免切回页面时重放旧的 None/GameExit/TipMessage 引发重复刷新。
            if (
                GameContext.ProgressState.LastArgs is
                {
                    Type: not (
                        GameContextActionType.None
                        or GameContextActionType.GameExit
                        or GameContextActionType.TipMessage
                    )
                }
            )
            {
                ProgressState_OnProgressChanged(GameContext.ProgressState);
            }
            var dx11 = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.IsDx11, token
            );
            if (bool.TryParse(dx11, out var flag))
            {
                this.IsDx11Launcher = flag;
            }
            if (this.GameContext.GameType == GameType.Waves)
            {
                await AppSettings.SetWavesAutoOpenContextAsync(this.GameContext.ContextName, token);
            }
            else if (this.GameContext.GameType == GameType.Punish)
            {
                await AppSettings.SetPunishAutoOpenContextAsync(
                    this.GameContext.ContextName,
                    token
                );
            }
            if (
                this.GameContext.IsBunle
                && this.GameContext.GameResourceProvider is BundleGameResourceProvider p
            )
            {
                this.ResourceParameter = await p.GetLocalGameReosurceParamter(token);
            }
            token.ThrowIfCancellationRequested();
            await RefreshCoreAsync(showCard);
        }
        catch (OperationCanceledException)
        {
            if (token == LifetimeToken)
                DetachProgress();
        }
    }

    private CancellationTokenSource? _pageEvents;

    private void DetachProgress()
    {
        _pageEvents?.Cancel();
        _pageEvents?.Dispose();
        _pageEvents = null;
        Interlocked.Increment(ref _progressRenderVersion);
        if (GameContext is null)
            return;
        GameContext.ProgressState.OnProgressChanged -= ProgressState_OnProgressChanged;
        GameContext.RuntimeStateChanged -= GameContext_RuntimeStateChanged;
    }

    private async void GameContext_RuntimeStateChanged(object? sender, GameRuntimeState state)
    {
        if (!IsAlive || sender is not IGameContextV2 context)
            return;
        await WindowManager.Shell.TryInvokeAsync(async () =>
        {
            if (!IsAlive || !ReferenceEquals(GameContext, context)
                || !ReferenceEquals(state, context.RuntimeState)
                || ((IsTransferPreparing || context.ProgressState.IsActive) && !context.ProgressState.Prod))
                return;
            if (state.IsRunning || _buttonAction == ButtonActionType.InGame)
            {
                await ShowGameLauncherBth(_lastGameStatus?.IsUpdate ?? false,
                    _lastGameStatus?.DisplayVersion ?? DisplayVersion, state.IsRunning);
                if (state.IsRunning)
                    WallpaperService.PauseVideo();
            }
            else if (_buttonAction == ButtonActionType.StartGame)
            {
                ShowGamePlayTime();
            }
        });
    }

    private async void ProgressState_OnProgressChanged(GameProgressTracker tracker)
    {
        if (!IsAlive || GameContext is null)
            return;
        var renderVersion = Interlocked.Increment(ref _progressRenderVersion);
        var context = GameContext;
        var args = tracker.LastArgs;
        if (args is null)
            return;

        await WindowManager.Shell.TryInvokeAsync(async () =>
        {
            if (!IsCurrentProgressRender(renderVersion, context))
                return;
            var actionType = args.Type;
            IsTransferPreparing =
                actionType is GameContextActionType.Preparing or GameContextActionType.CdnSelect;
            if (IsTransferPreparing)
            {
                BunleBthEnable = false;
                PauseStartEnable = false;
                RemainingTimeText = "----";
                CurrentStepText = LanguageService.GetStringByText(
                    string.IsNullOrWhiteSpace(args.TipMessage)
                        ? (
                            actionType == GameContextActionType.CdnSelect
                                ? "正在选择下载节点…"
                                : "正在获取资源列表…"
                        )
                        : args.TipMessage
                );
                SpeedText = "----";
                CurrentProgressValue = 0;
                MaxProgressValue = 100;
                CurrentStep = 0;
                MaxStep = 0;
                CurrentByteText = "----";
                MaxByteText = "----";
                if (args.Prod)
                {
                    PredCardVisibility = Visibility.Visible;
                    PredDownloadingVisibility = Visibility.Visible;
                    PredDownloadBthVisibility = Visibility.Collapsed;
                    PredDownloadDoneVisibility = Visibility.Collapsed;
                    PreSetupHeaderText = CurrentStepText;
                    PreSetupText = CurrentStepText;
                }
                else
                    ShowGameDownloadingBth(_lastGameStatus ?? new GameContextStatus());
                return;
            }
            var terminal =
                actionType is GameContextActionType.None or GameContextActionType.GameExit
                || tracker.IsCancel;
            if (actionType == GameContextActionType.None && args.Prod)
            {
                // 先关闭预下载进度；完成标记来自本地，网络刷新失败也不滞留下载卡片。
                PredDownloadingVisibility = Visibility.Collapsed;
                RemainingTimeText = "----";
                PauseStartEnable = true;
                if (context.DownloadState is null)
                    GameDownloadingBthVisibility = Visibility.Collapsed;
                var done = await context.GameLocalConfig.GetConfigAsync(
                    GameLocalSettingName.ProdDownloadFolderDone
                );
                if (!IsCurrentProgressRender(renderVersion, context))
                    return;
                var completed = bool.TryParse(done, out var flag) && flag;
                PredDownloadDoneVisibility = completed ? Visibility.Visible : Visibility.Collapsed;
                PredDownloadBthVisibility = completed ? Visibility.Collapsed : Visibility.Visible;
                PreAdvanceVisiblity = completed ? Visibility.Visible : Visibility.Collapsed;
                PreProgress = completed ? 100 : 0;
                PreDownloadIcon = completed ? "\uE8FB" : "\uE74B";
            }
            if (actionType == GameContextActionType.None && !args.Prod)
            {
                // 任务已经结束：先用本地记录恢复操作入口，不让网络请求阻塞面板复位。
                GameDownloadingBthVisibility = Visibility.Collapsed;
                ActiveFilesItems = tracker.ActiveFilesItem;
                CurrentProgressValue = 0;
                MaxProgressValue = 0;
                ProgressValue = 0;
                CurrentStep = 0;
                MaxStep = 0;
                CurrentStepText = string.Empty;
                RemainingTimeText = tracker.RemainingTimeText;
                var version = await context.GameLocalConfig.GetConfigAsync(
                    GameLocalSettingName.LocalGameVersion
                );
                if (!IsCurrentProgressRender(renderVersion, context))
                    return;
                if (!string.IsNullOrWhiteSpace(version))
                    await ShowGameLauncherBth(false, version, _lastGameStatus?.Gameing ?? false);
                else
                {
                    var folder = await context.GameLocalConfig.GetConfigAsync(
                        GameLocalSettingName.GameLauncherBassFolder
                    );
                    if (!IsCurrentProgressRender(renderVersion, context))
                        return;
                    if (Directory.Exists(folder))
                        ShowGameDownloadBth(new());
                    else
                        ShowSelectInstallBth(new());
                }
            }
            var status = terminal
                ? await context.GetGameContextStatusAsync(
                    this.CTS == null ? default : this.CTS.Token
                )
                : _lastGameStatus ?? new GameContextStatus();
            if (!IsCurrentProgressRender(renderVersion, context))
                return;
            if (!args.Prod)
            {
                var activeFiles = tracker.ActiveFilesItem;
                if (ShouldReplaceActiveFilesItem(ActiveFilesItems, activeFiles))
                {
                    ActiveFilesItems = activeFiles;
                }
                var allSteps = tracker.AllSteps;
                this.MaxStep = allSteps.Count;
                if (allSteps.Count > 0)
                {
                    var safeStepIndex = Math.Clamp(tracker.CurrentStepIndex, 0, allSteps.Count - 1);
                    this.CurrentStep = safeStepIndex + 1;
                    this.CurrentStepText = allSteps[safeStepIndex];
                }
                else
                {
                    this.CurrentStep = 0;
                    this.CurrentStepText = string.Empty;
                }
                RemainingTimeText = tracker.RemainingTimeText;
                this.SpeedText = tracker.GetSpeedText();
                this.ActiveFile = System.IO.Path.GetFileName(tracker.FilePath);
                if (
                    actionType == Waves.Core.Models.Enums.GameContextActionType.Download
                    || actionType == Waves.Core.Models.Enums.GameContextActionType.Verify
                    || actionType == Waves.Core.Models.Enums.GameContextActionType.Decompress
                    || actionType == GameContextActionType.ZipDecompress
                )
                {
                    if (GameContext.IsDownloadTaskCancel())
                    {
                        return;
                    }
                    UpdateTransferProgressDisplay(tracker, args, status);
                    ShowGameDownloadingBth(status);
                    this.BunleBthEnable = false;
                }
                if (actionType == Waves.Core.Models.Enums.GameContextActionType.BottomText)
                {
                    ShowGameDownloadingBth(status);
                    this.MaxProgressValue = args.FileTotal;
                    this.CurrentProgressValue = args.CurrentFile;
                    this.BottomBarContent = args.DeleteString;
                    this.ActiveFile = args.DeleteString;
                    PauseStartEnable = false;
                    this.BunleBthEnable = false;
                }

                if (actionType == Waves.Core.Models.Enums.GameContextActionType.CdnSelect)
                {
                    ShowGameDownloadingBth(status);
                    PauseStartEnable = false;
                    this.BunleBthEnable = false;
                }
            }
            else
            {
                if (
                    args.Type == GameContextActionType.Download
                    || args.Type == GameContextActionType.Verify
                    || args.Type == GameContextActionType.Decompress
                )
                {
                    BunleBthEnable = false;
                    // 预下载只叠加预下载控制，不切走正式版本的启动和工具入口。
                    PredCardVisibility = Visibility.Visible;
                    PredDownloadingVisibility = Visibility.Visible;
                    PredDownloadBthVisibility = Visibility.Collapsed;
                    PredDownloadDoneVisibility = Visibility.Collapsed;
                    PreAdvanceVisiblity = Visibility.Collapsed;
                    if (GameContext.IsDownloadTaskCancel())
                    {
                        return;
                    }
                    RemainingTimeText = tracker.RemainingTimeText;
                    this.PreProgress = tracker.Percentage;
                    this.PreSpeedText = tracker.GetSpeedText();
                    this.PreDownloadSizeText =
                        $"{GameProgressTracker.FormatBytes(tracker.CurrentBytes)}/{GameProgressTracker.FormatBytes(tracker.TotalBytes)}";
                    var allSteps = tracker.AllSteps;
                    this.MaxStep = allSteps.Count;
                    if (allSteps.Count > 0)
                    {
                        var safeStepIndex = Math.Clamp(
                            tracker.CurrentStepIndex,
                            0,
                            allSteps.Count - 1
                        );
                        PreSetupText = $"{allSteps[safeStepIndex]}";
                        PreSetupHeaderText =
                            $"[{safeStepIndex + 1}/{allSteps.Count}]{tracker.StepName}";
                    }
                    else
                    {
                        this.CurrentStep = 0;
                        this.CurrentStepText = string.Empty;
                    }
                    if (
                        (
                            GameContext.ProdDownloadState != null
                            && GameContext.ProdDownloadState!.IsPaused
                        ) || args.IsPause
                    )
                    {
                        this.PreDownloadIcon = "\uE768";
                    }
                    else
                    {
                        this.PreDownloadIcon = "\uE769";
                    }
                }
            }
            //显示消息
            if (args.Type == Waves.Core.Models.Enums.GameContextActionType.TipMessage)
            {
                await WindowManager.Shell.DialogManager.ShowMessageDialog(
                    new ShowDialogOption()
                    {
                        Context = args.TipMessage,
                        CloseText = LanguageService.GetStringByText("确定"),
                        ShowPrimaryButton = false,
                    }
                );
            }
            if (
                actionType == Waves.Core.Models.Enums.GameContextActionType.None
                || actionType == Waves.Core.Models.Enums.GameContextActionType.GameExit
                || tracker.IsCancel
            )
            {
                this.BunleBthEnable = this.GameContext.IsBunle;
                if (args.Prod)
                {
                    PauseStartEnable = true;
                    this.CurrentProgressValue = 0;
                    this.MaxProgressValue = 100;
                    if (!status.IsGameExists && !status.IsGameInstalled)
                    {
                        ShowSelectInstallBth(status);
                    }
                    if (status.IsGameExists && !status.IsGameInstalled)
                    {
                        ShowGameDownloadBth(status);
                    }
                    if (status.IsLauncher)
                    {
                        await ShowGameLauncherBth(
                            status.IsUpdate,
                            status.DisplayVersion,
                            status.Gameing
                        );
                    }
                    if (
                        status.IsGameExists
                        && !status.IsGameInstalled
                        && (status.IsPause || status.IsAction)
                    )
                    {
                        ShowGameDownloadingBth(status);
                        if (status.IsPause)
                        {
                            this.PauseIcon = "\uE768";
                        }
                        else
                        {
                            this.PauseIcon = "\uE769";
                        }
                    }
                    var donwResult = await GameContext.GameLocalConfig.GetConfigAsync(
                        GameLocalSettingName.ProdDownloadFolderDone
                    );
                    var prodDownVersion = await GameContext.GameLocalConfig.GetConfigAsync(
                        GameLocalSettingName.ProdDownloadVersion
                    );
                    if (bool.TryParse(donwResult, out var downloadDone) && downloadDone)
                    {
                        this.PreDownloadIcon = "\uE8FB";
                        this.PreProgress = 100;
                    }
                    //释放
                }
                else
                {
                    await RefreshCoreAsync(this.SelectServer.ShowCard, isRefreshBackground: true);
                }
                if (actionType == Waves.Core.Models.Enums.GameContextActionType.GameExit)
                {
                    this.WindowManager.Shell.Show();
                    this.AppContext.WallpaperService.RestartVideo();
                }
            }
        });
    }

    private bool IsCurrentProgressRender(long renderVersion, IGameContextV2 context) =>
        IsAlive
        && ReferenceEquals(GameContext, context)
        && Volatile.Read(ref _progressRenderVersion) == renderVersion;

    private void UpdateTransferProgressDisplay(
        GameProgressTracker tracker,
        Waves.Core.Models.GameContextOutputArgs args,
        GameContextStatus status
    )
    {
        if (!IsAlive)
            return;
        var now = DateTime.Now;
        this.MaxProgressValue = tracker.TotalBytes;
        this.CurrentProgressValue = tracker.CurrentBytes;
        this.ProgressValue = tracker.Percentage;
        this.CurrentByteText = GameProgressTracker.FormatBytes(tracker.CurrentBytes);
        this.MaxByteText = GameProgressTracker.FormatBytes(tracker.TotalBytes);
        var previousActiveType = this.CurrentActiveType;
        this.CurrentActiveType = args.Type;
        var isPaused =
            tracker.IsPaused
            || (args.IsAction && args.IsPause)
            || (GameContext.DownloadState != null && GameContext.DownloadState.IsPaused);

        if (args.Type == Waves.Core.Models.Enums.GameContextActionType.Verify)
        {
            if (isPaused)
            {
                this.PauseIcon = "\uE768";
            }
            else
            {
                this.PauseIcon = "\uE769";
            }
            PauseStartEnable = true;
            TryAddChartPoint(
                this.VerifySpeedPoints,
                now,
                ref _lastVerifyPointTime,
                ByteConversion.BytesToMegabytes((long)tracker.VerifySpeed, 2)
            );
        }
        if (args.Type == Waves.Core.Models.Enums.GameContextActionType.Download)
        {
            if (isPaused)
            {
                this.PauseIcon = "\uE768";
            }
            else
            {
                this.PauseIcon = "\uE769";
            }
            TryAddChartPoint(
                this.DownloadSpeedPoints,
                now,
                ref _lastDownloadPointTime,
                ByteConversion.BytesToMegabytes((long)tracker.DownloadSpeed, 2)
            );
            PauseStartEnable = true;
        }
        if (
            args.Type == Waves.Core.Models.Enums.GameContextActionType.Decompress
            || args.Type == GameContextActionType.ZipDecompress
        )
        {
            this.PauseIcon = "\uE769";
            if (args.Type == GameContextActionType.Decompress)
            {
                var speedValue = Math.Round(tracker.DiffSpeed / 1_000_000d, 2);
                TryAddChartPoint(
                    this.DecompressSpeedPoints,
                    now,
                    ref _lastDecompressPointTime,
                    speedValue
                );
            }
            else
            {
                TryAddChartPoint(
                    this.DecompressSpeedPoints,
                    now,
                    ref _lastDecompressPointTime,
                    ByteConversion.BytesToMegabytes((long)tracker.ZipSpeed, 2)
                );
            }

            PauseStartEnable = false;
        }

        TrimChartPoints(this.DownloadSpeedPoints, now);
        TrimChartPoints(this.VerifySpeedPoints, now);
        TrimChartPoints(this.DecompressSpeedPoints, now);

        if ((now - _lastSeparatorRefreshTime) >= SeparatorRefreshInterval)
        {
            _lastSeparatorRefreshTime = now;
            UpdateSeparators(this.DownloadSpeedSeparators, now);
        }
    }

    private static void TrimChartPoints(IList<DateTimeChartPoint> points, DateTime now)
    {
        if (points == null)
            return;
        while (points.Count > 0 && (now - points[0].DateTime).TotalSeconds > ChartPointKeepSeconds)
        {
            points.RemoveAt(0);
        }

        while (points.Count > ChartMaxPoints)
        {
            points.RemoveAt(0);
        }
    }

    private static void TryAddChartPoint(
        IList<DateTimeChartPoint> points,
        DateTime now,
        ref DateTime lastPointTime,
        double value
    )
    {
        if (points == null)
            return;
        if ((now - lastPointTime) < ChartPointInterval)
        {
            return;
        }

        lastPointTime = now;
        points.Add(new DateTimeChartPoint(now, value));
    }

    private ButtonActionType _buttonAction = ButtonActionType.None;
    private bool disposedValue;

    async Task RefreshCoreAsync(bool showCard = true, bool isRefreshBackground = true)
    {
        var refreshContext = GameContext;
        var refreshToken = LifetimeToken;
        var loadAfterInvoked = false;
        if (isRefreshBackground)
            _ = RefreshPageContentAsync(refreshContext, showCard, refreshToken);
        try
        {
            if (
                GameContext.ProgressState.LastArgs is { } snapshot
                && !snapshot.Prod
                && (
                    snapshot.Type
                        is GameContextActionType.Preparing
                            or GameContextActionType.CdnSelect
                    || GameContext.DownloadState != null
                    || GameContext.ProdDownloadState != null
                )
            )
            {
                ProcessAction = false;
                ProgressState_OnProgressChanged(GameContext.ProgressState);
                loadAfterInvoked = true;
                await LoadAfter();
                return;
            }
            ProcessAction = true;
            var token = LifetimeToken;
            this.BunleBthEnable = false;
            var context = GameContext;
            var status = await context.GetGameContextStatusAsync(token);
            var hasAdvanceInstalled = await HasAdvanceInstalledAsync(status);
            if (!IsAlive || refreshToken.IsCancellationRequested || !ReferenceEquals(GameContext, context))
                return;
            _lastGameStatus = status;
            if ((IsTransferPreparing || context.ProgressState.IsActive) && !context.ProgressState.Prod)
                return;
            if (context.RuntimeState.IsRunning)
            {
                await ShowGameLauncherBth(status.IsUpdate, status.DisplayVersion, true);
            }
            else if (!status.IsGameExists)
            {
                ShowSelectInstallBth(status);
            }
            else if (status.IsGameExists && !status.IsLauncher)
            {
                ShowGameDownloadBth(status);
            }
            else if (!status.IsAction && status.IsGameExists)
            {
                await ShowGameLauncherBth(status.IsUpdate, status.DisplayVersion, status.Gameing);
            }
            if ((status.IsPause || status.IsAction) && !status.PredownloaAcion)
            {
                if (status.IsAction && status.IsPause)
                {
                    this.BottomBarContent = LanguageService.GetStringByText("下载已经暂停");
                    this.PauseIcon = "\uE896";
                }
                else
                {
                    this.PauseIcon = "\uE769";
                }
                if (!GameContext.ProgressState.Prod)
                    ShowGameDownloadingBth(status);
            }
            if (status.IsGameExists && !status.IsPause && status.IsAction)
            {
                this.PauseIcon = "\uE769";
            }
            if (status.IsGameExists && status.IsPause && status.IsAction)
            {
                this.PauseIcon = "\uE768";
            }
            if (status.IsPredownloaded && !hasAdvanceInstalled)
            {
                if (IsAdvanceInstallAction(status))
                {
                    ShowAdvanceInstallActionStatus(status);
                }
                else if (status.PredownloaAcion && !status.PredownloadedDone && status.IsPause) // 正在预下载但已经暂停
                {
                    PredCardVisibility = Visibility.Visible;
                    PredDownloadBthVisibility = Visibility.Collapsed;
                    PredDownloadingVisibility = Visibility.Visible;
                    PredDownloadDoneVisibility = Visibility.Collapsed;
                    PreAdvanceVisiblity = Visibility.Collapsed;
                    PreDownloadIcon = "\uE769";
                    PreSetupHeaderText = LanguageService.GetStringByText("预下载暂停");
                }
                else if (status.PredownloaAcion && !status.PredownloadedDone && !status.IsPause)
                {
                    PredCardVisibility = Visibility.Visible;
                    PredDownloadBthVisibility = Visibility.Collapsed;
                    PredDownloadingVisibility = Visibility.Visible;
                    PredDownloadDoneVisibility = Visibility.Collapsed;
                    PreAdvanceVisiblity = Visibility.Collapsed;
                    PreDownloadIcon = "\uE768";
                }
                else if (!status.PredownloadedDone)
                {
                    PredCardVisibility = Visibility.Visible;
                    PredDownloadBthVisibility = Visibility.Visible;
                    PredDownloadingVisibility = Visibility.Collapsed;
                    PredDownloadDoneVisibility = Visibility.Collapsed;
                    PreAdvanceVisiblity = Visibility.Collapsed;
                    PreDownloadIcon = "\uE74B";
                    PreProgress = 0;
                    PreSetupHeaderText = LanguageService.GetStringByText("等待预下载");
                }
                else
                {
                    PredCardVisibility = Visibility.Visible;
                    PredDownloadBthVisibility = Visibility.Collapsed;
                    PredDownloadDoneVisibility = Visibility.Visible;
                    this.PreDownloadIcon = "\uE8FB";
                    this.PreProgress = 100;
                    this.PredDownloadingVisibility = Visibility.Collapsed;
                    PreAdvanceVisiblity = Visibility.Visible;
                    PreSetupHeaderText = LanguageService.GetString("GamePredownload_VerifyReady");
                    ShowAdvanceInstallBth(status);
                }
            }
            else
            {
                HidePreDownloadStatus();
            }
            this.DecompressSpeedPoints?.Clear();
            this.DownloadSpeedPoints?.Clear();
            this.VerifySpeedPoints?.Clear();
            this.DownloadSpeedSeparators?.Clear();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (IsAlive)
                await WindowManager.Shell.TipShow.ShowMessageAsync(ex.Message, Symbol.Clear);
        }
        finally
        {
            // 状态刷新提前返回、背景为空或网络刷新失败，也不能跳过当前页面的初始化。
            // 保留上面的既有调用时机；仅在尚未调用时兜底执行一次。
            try
            {
                if (
                    !loadAfterInvoked
                    && IsAlive
                    && !refreshToken.IsCancellationRequested
                    && ReferenceEquals(GameContext, refreshContext)
                )
                {
                    await LoadAfter();
                }
            }
            catch (OperationCanceledException) when (refreshToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Logger.WriteError($"LoadAfter 初始化失败：{ex}");
            }
            finally
            {
                if (IsAlive && !refreshToken.IsCancellationRequested && ReferenceEquals(GameContext, refreshContext))
                    ProcessAction = false;
            }
        }
    }

    private async Task RefreshPageContentAsync(IGameContextV2 context, bool showCard, CancellationToken token)
    {
        try
        {
            await Task.WhenAll(ShowCardAsync(showCard), RefreshBackgroundAsync(context, token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Logger.WriteError($"游戏页面资料加载失败：{ex}");
        }
    }

    private async Task RefreshBackgroundAsync(IGameContextV2 context, CancellationToken token)
    {
        var index = await context.GetDefaultLauncherValue(token);
        var background = await context.GetLauncherBackgroundDataAsync(index.FunctionCode.Background, token);
        var wallpaperType = await AppSettings.GetWallpaperTypeAsync(token);
        var config = await context.ReadContextConfigAsync(token);
        var status = await context.GetGameContextStatusAsync(token);
        if (!IsAlive || token.IsCancellationRequested || !ReferenceEquals(GameContext, context))
            return;
        if (background is not null)
        {
            GameImageWallpaper = background.FirstFrameImage;
            GameVideoWallpaper = background.BackgroundFile;
            if (status.Gameing)
            {
                WallpaperService.SetMediaForUrl(WallpaperShowType.Image, background.FirstFrameImage);
                WallpaperService.PauseVideo();
            }
            else if (wallpaperType == "Video")
            {
                WallpaperService.SetMediaForUrl(WallpaperShowType.Video,
                    background.BackgroundFile, background.FirstFrameImage);
                WallpaperService.RestartVideo();
            }
            else
            {
                WallpaperService.SetMediaForUrl(WallpaperShowType.Image, background.FirstFrameImage);
                WallpaperService.RestartVideo();
            }
            VersionLogo = new BitmapImage(new(background.Slogan));
        }
        DownloadSpeedValue = config.LimitSpeed / 1000 / 1000;
    }

    public abstract Task ShowCardAsync(bool showCard);

    private async Task ShowGameLauncherBth(bool isUpdate, string version, bool gameing)
    {
        // 资源查询可能比进程检测慢，渲染时始终使用最新的本地运行快照。
        gameing = GameContext.RuntimeState.IsRunning;
        GameInputFolderBthVisibility = Visibility.Collapsed;
        GameInstallBthVisibility = Visibility.Collapsed;
        GameDownloadingBthVisibility = Visibility.Collapsed;
        GameLauncherBthVisibility = Visibility.Visible;
        if (isUpdate && !gameing)
        {
            var launcher = await GameContext.GetResourceSummaryAsync(
                ResourceParameter,
                this.CTS.Token
            );
            this.CurrentProgressValue = 0;
            this.MaxProgressValue = 0;
            var localPredVersion = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.ProdDownloadVersion
            );
            var localVersion = launcher.LocalVersion;
            var cacheSelectionMatches = GameContext.GameResourceProvider is not BundleGameResourceProvider provider
                || await provider.MatchesPredownloadSelectionAsync(launcher.BundleName, CTS.Token);
            var doneDownload = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.ProdDownloadFolderDone
            );
            if (launcher == null)
                return;
            if (
                launcher.OfficialVersion == localPredVersion
                && cacheSelectionMatches
                && localVersion != launcher.OfficialVersion
                && bool.TryParse(doneDownload, out var cacheComplete)
                && cacheComplete
                && Directory.Exists(
                    await GameContext.GameLocalConfig.GetConfigAsync(
                        GameLocalSettingName.ProdDownloadPath
                    )
                )
            )
            {
                if (bool.TryParse(doneDownload, out var done))
                {
                    BottomBarContent = LanguageService.GetStringByText("安装准备就绪");
                    _buttonAction = ButtonActionType.InstallPreDownload;
                    this.BunleBthEnable = false;
                    LauncheContent = LanguageService.GetStringByText("安装更新");
                    DisplayVersion = localPredVersion;
                    EnableStartGameBth = true;
                    LauncherIcon = "\uE896";
                }
            }
            else
            {
                _buttonAction = ButtonActionType.PrepareUpdate;
                this.BunleBthEnable = false;
                LauncheContent = LanguageService.GetStringByText("更新游戏");
                BottomBarContent = LanguageService.GetStringByText("游戏有更新");
                DisplayVersion = version;
                EnableStartGameBth = true;
                LauncherIcon = "\uE898";
            }
        }
        else
        {
            if (gameing)
            {
                _buttonAction = ButtonActionType.InGame;
                this.CurrentProgressValue = 0;
                this.MaxProgressValue = 0;
                this.BunleBthEnable = false;
                LauncheContent = LanguageService.GetStringByText("正在运行");
                EnableStartGameBth = false;
                DisplayVersion = version;
                LauncherIcon = "\uE71A";
            }
            else
            {
                _buttonAction = ButtonActionType.StartGame;
                this.CurrentProgressValue = 0;
                this.MaxProgressValue = 0;

                LauncheContent = LanguageService.GetStringByText("进入游戏");
                EnableStartGameBth = true;
                DisplayVersion = version;
                this.BunleBthEnable = this.GameContext.IsBunle;
                LauncherIcon = "\uE7FC";
            }
            ShowGamePlayTime();
        }
        // 查询更新资源期间游戏也可能从外部启动，防止旧查询覆盖正在运行状态。
        if (!gameing && GameContext.RuntimeState.IsRunning)
            await ShowGameLauncherBth(false, version, true);
    }

    private void ShowGamePlayTime()
    {
        var state = GameContext.RuntimeState;
        BottomBarContent = state.IsRunning || state.TotalTime > TimeSpan.Zero
            ? LanguageService.GetStringByText("已游玩") + " " + DisplayTimeFormatter.FormatDuration(state.TotalTime)
            : LanguageService.GetStringByText("游戏准备就绪");
    }

    [RelayCommand]
    async Task ShowSelectInstallFolder()
    {
        if (_buttonAction == ButtonActionType.SelectInstall)
        {
            var result = await WindowManager.Shell.DialogManager.ShowSelectDownloadFolderV2Async(
                this.GameContext.ContextType,
                ResourceParameter
            );
            if (result == null || result.Result == ContentDialogResult.None)
            {
                return;
            }
            Logger.WriteInfo($"选择游戏安装路径：{result.InstallFolder},即将进入通知核心进行下载");

            StartBackground(() =>
                this.GameContext.StartDownloadTaskAsync(
                    result.InstallFolder,
                    parameter: result.Parameter
                )
            );
        }
        else
        {
            Logger.WriteInfo($"继续更新触发");
            var folder = await GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.GameLauncherBassFolder
            );
            StartBackground(() =>
                this.GameContext.StartDownloadTaskAsync(folder!, parameter: ResourceParameter)
            );
        }
    }

    [RelayCommand]
    async Task ShowSelectGameFolder()
    {
        if (_buttonAction == ButtonActionType.SelectInstall)
        {
            var result = await WindowManager.Shell.DialogManager.ShowSelectGameFolderV2Async(
                this.GameContext.ContextType,
                ResourceParameter
            );
            if (result == null || result.Result == ContentDialogResult.None)
            {
                return;
            }
            Logger.WriteInfo($"选择游戏安装文件：{result.InstallFolder}");
            if (File.Exists(result.InstallFolder + $"//{this.GameContext.Config.GameExeName}"))
            {
                this.PauseIcon = "\uE769";
                StartBackground(() =>
                    this.GameContext.StartDownloadTaskAsync(
                        result.InstallFolder,
                        parameter: result.Parameter
                    )
                );
            }
            else
            {
                WindowManager.Shell.TipShow.ShowMessage(
                    LanguageService.GetStringByText("选择文件路径不合法，请重新选择"),
                    Symbol.Clear
                );
            }
        }
        else
        {
            Logger.WriteInfo($"继续进行下载");
            this.PauseIcon = "\uE769";
            var folder =
                await GameContext.GameLocalConfig.GetConfigAsync(
                    GameLocalSettingName.GameLauncherBassFolder
                ) ?? "";
            StartBackground(() =>
                this.GameContext.StartDownloadTaskAsync(folder, parameter: ResourceParameter)
            );
        }
    }

    [RelayCommand]
    async Task ResetGameFolder()
    {
        var result = await WindowManager.Shell.DialogManager.ShowMessageDialog(
            new()
            {
                ShowPrimaryButton = true,
                CloseText = LanguageService.GetString("Display_SDecline"),
                Context = LanguageService.GetString("GameInstall_ReselectPath"),
                PrimaryText = LanguageService.GetString("Display_Confirm"),
            }
        );
        if (result != ContentDialogResult.Primary)
        {
            return;
        }
        var folder = await WindowManager.Shell.DialogManager.ShowSelectGameFolderV2Async(
            this.GameContext.ContextType,
            ResourceParameter
        );
        if (folder == null || folder.Result == ContentDialogResult.None)
        {
            return;
        }
        Logger.WriteInfo($"选择游戏安装文件：{folder.InstallFolder}");
        if (File.Exists(folder.InstallFolder + $"//{this.GameContext.Config.GameExeName}"))
        {
            this.PauseIcon = "\uE769";
            StartBackground(() =>
                this.GameContext.StartDownloadTaskAsync(
                    folder.InstallFolder,
                    parameter: folder.Parameter
                )
            );
        }
        else
        {
            WindowManager.Shell.TipShow.ShowMessage(
                LanguageService.GetStringByText("选择文件路径不合法，请重新选择"),
                Symbol.Clear
            );
        }
    }

    /// <summary>
    /// 显示
    /// </summary>
    private void ShowSelectInstallBth(GameContextStatus status)
    {
        _buttonAction = ButtonActionType.SelectInstall;
        GameInputFolderBthVisibility = Visibility.Visible;
        GameInstallBthVisibility = Visibility.Visible;
        GameDownloadingBthVisibility = Visibility.Collapsed;
        GameLauncherBthVisibility = Visibility.Collapsed;
        PredCardVisibility = Visibility.Collapsed;
        PreAdvanceVisiblity = Visibility.Collapsed;
    }

    private void ShowGameDownloadingBth(GameContextStatus status)
    {
        // 较早的异步状态查询可能晚于完成通知返回，不能重新打开已结束的任务面板。
        if (
            !IsTransferPreparing
            && GameContext.DownloadState is null
            && GameContext.ProdDownloadState is null
        )
            return;
        Logger.WriteInfo($"游戏正在下载中");
        _buttonAction = ButtonActionType.Downloading;
        if (GameDownloadingBthVisibility == Visibility.Visible)
            return;
        GameInputFolderBthVisibility = Visibility.Collapsed;
        GameInstallBthVisibility = Visibility.Collapsed;
        GameLauncherBthVisibility = Visibility.Collapsed;
        GameDownloadingBthVisibility = Visibility.Visible;
        PreAdvanceVisiblity = Visibility.Collapsed;
        PredCardVisibility = Visibility.Collapsed;
    }

    /// <summary>
    /// 显示继续下载
    /// </summary>
    private void ShowGameDownloadBth(GameContextStatus status)
    {
        _buttonAction = ButtonActionType.Downloading;
        GameInputFolderBthVisibility = Visibility.Collapsed;
        GameInstallBthVisibility = Visibility.Visible;
        GameDownloadingBthVisibility = Visibility.Collapsed;
        GameLauncherBthVisibility = Visibility.Collapsed;
        PredCardVisibility = Visibility.Collapsed;
        PreAdvanceVisiblity = Visibility.Collapsed;
    }

    private static bool IsAdvanceInstallAction(GameContextStatus status)
    {
        return status.IsPredownloaded
            && status.PredownloadedDone
            && (status.IsAction || status.IsPause)
            && !status.PredownloaAcion;
    }

    private async Task<bool> HasAdvanceInstalledAsync(GameContextStatus status)
    {
        if (status.ProdIsAdvance)
        {
            return true;
        }

        var localVersion = await GameContext.GameLocalConfig.GetConfigAsync(
            GameLocalSettingName.LocalGameVersion
        );
        if (!Version.TryParse(localVersion, out var localGameVersion))
        {
            return false;
        }

        var launcher = await GameContext.GetResourceSummaryAsync(ResourceParameter, this.CTS.Token);
        return Version.TryParse(launcher?.PredownloadVersion, out var predownloadVersion)
            && localGameVersion == predownloadVersion;
    }

    private void ShowAdvanceInstallActionStatus(GameContextStatus status)
    {
        ShowGameDownloadingBth(status);
        HidePreDownloadStatus();
    }

    private void HidePreDownloadStatus()
    {
        PredCardVisibility = Visibility.Collapsed;
        PredDownloadBthVisibility = Visibility.Collapsed;
        PredDownloadingVisibility = Visibility.Collapsed;
        PredDownloadDoneVisibility = Visibility.Collapsed;
        PreAdvanceVisiblity = Visibility.Collapsed;
    }

    [RelayCommand]
    async Task RepirGame()
    {
        var state = await this.GameContext.GetGameContextStatusAsync(this.CTS.Token);
        if (state.IsPredownloaded && state.PredownloaAcion)
        {
            await WindowManager.Shell.DialogManager.ShowMessageDialog(
                new ShowDialogOption()
                {
                    Context = LanguageService.GetStringByText("预下载期间，禁止修复游戏"),
                    CloseText = LanguageService.GetStringByText("确定"),
                    ShowPrimaryButton = false,
                }
            );
            return;
        }
        if (
            (
                await WindowManager.Shell.DialogManager.ShowMessageDialog(
                    new ShowDialogOption()
                    {
                        Context = LanguageService.GetString("GameRepair_ShowCacheWarning"),
                        CloseText = LanguageService.GetStringByText("取消"),
                        PrimaryText = LanguageService.GetStringByText("确认修复"),
                        ShowPrimaryButton = true,
                    }
                )
            ) == ContentDialogResult.Primary
        )
        {
            var filePaths = await this.AppSettings.GetskipVerifyFilesAsync();
            var isDelete = await this.AppSettings.GetverifySkilDeleteAsync();
            if(this.GameContext.GameResourceProvider is BundleGameResourceProvider p)
            {
                this.ResourceParameter = await p.GetLocalGameReosurceParamter();
            }
            Logger.WriteInfo($"开始尝试修复游戏文件");
            StartBackground(() =>
                GameContext.RepairGameAsync(!isDelete, filePaths, ResourceParameter)
            );
        }
        else
        {
            Logger.WriteInfo($"取消修复文件");
        }
    }

    [RelayCommand]
    async Task ShowGameResource()
    {
        await WindowManager.Shell.DialogManager.ShowGameResourceV2DialogAsync(
            this.GameContext.ContextName
        );
    }

    [RelayCommand]
    async Task ShowGameSetting()
    {
        await WindowManager.Shell.DialogManager.ShowGameSettingAsync(this.GameContext.ContextName,this.SelectServer.Display);
    }

    [RelayCommand]
    async Task ShowSelectGameBunle()
    {
        await WindowManager.Shell.DialogManager.ShowBunleGameDialogAsync(
            this.GameContext.ContextName
        );
    }

    [RelayCommand]
    async Task DeleteGameResource()
    {
        await this.WindowManager.Shell.DialogManager.ShowDeleteGameResource(
            this.GameContext.ContextName
        );
        this.GameContext.GameEventPublisher.Publish(
            new GameContextOutputArgs() { Type = GameContextActionType.None }
        );
    }

    [RelayCommand]
    async Task ShowGameLauncherCache()
    {
        var data = await this.GameContext.GetLocalGameOAuthAsync(this.CTS.Token);
        if (data == null)
        {
            WindowManager.Shell.TipShow.ShowMessage(
                LanguageService.GetStringByText("不存在任何登陆信息，请登陆游戏后再次查看"),
                Symbol.Clear
            );
            return;
        }
        await WindowManager.Shell.DialogManager.ShowGameLauncherChacheDialogAsync(
            new GameLauncherCacheArgs()
            {
                Datas = data,
                GameContextName = this.GameContext.ContextName,
            }
        );
    }

    [RelayCommand]
    async Task ClearGameConfig()
    {
       await this.GameContext.ClearConfigAsync();
    }

    public abstract Task LoadAfter();

    public abstract void DisposeAfter();

    protected override void OnDisposing()
    {
        disposedValue = true;
        PublishServerContextChanged(isActive: false);
        DetachProgress();
        DownloadSpeedPoints?.Clear();
        DownloadSpeedPoints = null;
        DecompressSpeedPoints?.Clear();
        DecompressSpeedPoints = null;
        VerifySpeedPoints?.Clear();
        VerifySpeedPoints = null;
        DownloadSpeedSeparators?.Clear();
        DownloadSpeedSeparators = null;
        DisposeAfter();
    }

    private void StartBackground(Func<Task> taskFunc)
    {
        _ = RunWhileAliveAsync(async _ =>
        {
            try
            {
                if (taskFunc is Func<Task<bool>> func)
                {
                    var result = await func();
                    if (!result)
                    {
                        await WindowManager.Shell.TipShow.ShowMessageAsync(
                            LanguageService.GetString("GameTask_ExecutionFailed"),
                            Symbol.Clear
                        );
                    }
                }
                else
                {
                    await taskFunc();
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.WriteError($"后台任务异常: {ex.Message}");
                if (IsAlive)
                {
                    await WindowManager.Shell.TryInvokeAsync(() =>
                        WindowManager.Shell.TipShow.ShowMessageAsync(ex.Message, Symbol.Clear)
                    );
                }
            }
        });
    }
}
