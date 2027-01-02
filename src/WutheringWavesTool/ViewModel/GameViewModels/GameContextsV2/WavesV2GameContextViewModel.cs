using System.Text.RegularExpressions;
using Cacheing.Contracts;
using Waves.Core.Common;
using Waves.Core.Models.CoreApi;
using Waves.Core.Models.Enums;
using Windows.ApplicationModel.DataTransfer;
using ZXing.QrCode.Internal;

namespace Haiyu.ViewModel.GameViewModels.GameContexts;

public partial class WavesV2GameContextViewModel : KuroGameContextViewModelV2
{
    public WavesV2GameContextViewModel(
        IAppContext<App> appContext,
        IWindowManager windowManager,
        IGameLogService gameLogService
    )
        : base(appContext, windowManager)
    {
        WeakReferenceMessenger.Default.Register<LocalGameRefreshBindUser>(
            this,
            LocalGameRefreshBindUserMethod
        );
        GameLogService = gameLogService;
    }

    private async void LocalGameRefreshBindUserMethod(
        object recipient,
        LocalGameRefreshBindUser message
    )
    {
        if (message.data?.PlayerItem?.Type != GameType.Waves)
        {
            return;
        }
        await this.RefreshLocalGameUser(message.data);
    }

    public override void DisposeAfter()
    {
        if (this.Contents != null)
            this.Contents.Clear();

        this.Activity = null;
        this.Notice = null;
        this.News = null;

        if (this.SlideShows != null)
        {
            this.SlideShows.Clear();
            this.SlideShows = null;
        }
    }

    public override Task LoadAfter()
    {
        return Task.CompletedTask;
    }

    public override GameType GameType => GameType.Waves;

    [ObservableProperty]
    public partial ObservableCollection<Slideshow> SlideShows { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<string> Tabs { get; set; }

    public ObservableCollection<string> GetTabs() =>
        new ObservableCollection<string>()
        {
            LanguageService.GetStringByText("活动"),
            LanguageService.GetStringByText("公告"),
            LanguageService.GetStringByText("新闻"),
        };

    [ObservableProperty]
    public partial string? SelectTab { get; set; }

    [ObservableProperty]
    public partial int SwatchIndex { get; set; }

    [ObservableProperty]
    public partial KRSDKLauncherCacheWrapper SelectDisplayerLocalUser { get; set; }

    /// <summary>
    /// 清理着色器命令
    /// </summary>
    /// <returns></returns>
    [RelayCommand]
    public async Task CleanShader()
    {
        this.EnableStartGameBth = false;
        try
        {
            var lan = LanguageService.GetString("ShaderTipMessage");
            var allow = await this.WindowManager.Shell.DialogManager.ShowMessageDialog(
                        new ShowDialogOption()
                        {
                            CloseText = LanguageService.GetString("Display_SDecline"),
                            Context = LanguageService.GetString("ShaderTipMessage"),
                            PrimaryText = LanguageService.GetString("Display_Confirm"),
                            ShowPrimaryButton = true,
                        }
                    );
            if (allow != ContentDialogResult.Primary)
            {
                return;
            }
            var gameFolder = await this.GameContext.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.GameLauncherBassFolder
            );
            if (gameFolder == null)
                return;
            var path = Path.Combine(gameFolder, "Client", "Saved", "PSO");
            if (Directory.Exists(path))
            {
                var result = await CleanShaderAsync(path);
                if (result)
                {
                    this.WindowManager.Shell.TipShow.ShowMessage("清理完成", Symbol.Message);
                }
            }
        }
        catch (Exception) { }
        finally
        {
            this.EnableStartGameBth = true;
        }
        
    }

    public async Task<bool> CleanShaderAsync(string path)
    {
        return await Task.Run(async () =>
        {
            try
            {
                Directory.Delete(path, true);
                await Task.Delay(500);
                return true;
            }
            catch (Exception ex)
            {
                await this.WindowManager.Shell.TipShow.ShowMessageAsync(
                    $"{ex.Message}",
                    Symbol.Message
                );
                return false;
            }
        });
    }

    #region Cache
    [HaiyuCache(
        nameof(Starter),
        ExpirationSeconds = 3500,
        TargetName = nameof(WavesV2GameContextViewModel)
    )]
    public GameLauncherStarter Starter { get; set; }
    #endregion

    partial void OnSelectTabChanged(string value)
    {
        if (value == null)
        {
            Contents?.Clear();
            return;
        }
        if (value == LanguageService.GetStringByText("活动"))
        {
            if (Activity?.Contents is null)
            {
                Contents?.Clear();
                return;
            }
            Contents = Activity.Contents.ToObservableCollection();
        }
        else if (value == LanguageService.GetStringByText("公告"))
        {
            if (Notice?.Contents is null)
            {
                Contents?.Clear();
                return;
            }
            Contents = Notice.Contents.ToObservableCollection();
        }
        else if (value == LanguageService.GetStringByText("新闻"))
        {
            if (News?.Contents is null)
            {
                Contents?.Clear();
                return;
            }
            Contents = News.Contents.ToObservableCollection();
        }
    }

    #region Datas
    public Notice Notice { get; private set; }
    public News News { get; private set; }
    public Waves.Api.Models.Activity Activity { get; private set; }

    [ObservableProperty]
    public partial Visibility PlayerCardVisibility { get; set; }

    #endregion

    [ObservableProperty]
    public partial ObservableCollection<Content> Contents { get; set; } = new();

    #region 本地账户卡片

    /// <summary>
    /// 是否正在刷新本地账户状态
    /// </summary>
    [ObservableProperty]
    public partial bool IsLocalUserRefresh { get; set; }

    /// <summary>
    /// 本地账户标题信息
    /// </summary>
    [ObservableProperty]
    public partial string LocalUserTitle { get; set; }

    private WavesPlayerPrivacySettings? _playerPrivacySettings;
    private int _playerCardRefreshVersion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayerIdText), nameof(PlayerIdVisibilityButtonVisibility))]
    [NotifyCanExecuteChangedFor(nameof(TogglePlayerIdVisibilityCommand))]
    public partial Base Base { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(PlayerIdText),
        nameof(PlayerIdVisibilityGlyph),
        nameof(PlayerIdVisibilityToolTip)
    )]
    public partial bool IsPlayerIdHidden { get; private set; }

    public string PlayerIdText =>
        Base?.Id is > 0
            ? IsPlayerIdHidden
                ? "*********"
                : Base.Id.ToString()
            : string.Empty;

    public Visibility PlayerIdVisibilityButtonVisibility =>
        Base?.Id is > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string PlayerIdVisibilityGlyph => IsPlayerIdHidden ? "\uE890" : "\uED1A";

    public string PlayerIdVisibilityToolTip =>
        LanguageService.GetStringByText(IsPlayerIdHidden ? "显示特征码" : "隐藏特征码");

    [ObservableProperty]
    public partial MusicData MusicData { get; private set; }

    [ObservableProperty]
    public partial BattlePass BattlePass { get; private set; }

    [ObservableProperty]
    public partial MotorData MotorData { get; private set; }
    public IGameLogService GameLogService { get; }

    #endregion

    public async override Task ShowCardAsync(bool showCard)
    {
        var context = GameContext;
        var token = LifetimeToken;
        if (showCard)
        {
            var starter = await this.TryCacheInvokeAsync(
                async ct =>
                    await this.LoadStarterAsync(
                        $"{nameof(WavesV2GameContextViewModel)}:{context.ContextName}",
                        async _ =>
                        {
                            var starter = await context.GetLauncherStarterAsync(token);
                            return starter;
                        },
                        HaiyuCacheMode.Default,
                        ct
                    ),
                token
            );
            if (!IsAlive || token.IsCancellationRequested || !ReferenceEquals(GameContext, context))
                return;
            if (starter.Code == 0 && starter.Result != null)
            {
                this.SlideShows = starter.Result.Slideshow.ToObservableCollection();
                this.Notice = starter.Result.Guidance.Notice;
                this.News = starter.Result.Guidance.News;
                this.Activity = starter.Result.Guidance.Activity;
                var tags = this.GetTabs();
                if (Notice == null || Notice.Contents == null || Notice.Contents.Count == 0)
                {
                    tags.Remove(LanguageService.GetStringByText("公告"));
                }
                if (
                    Activity == null
                    || Activity.Contents == null
                    || Activity.Contents.Count == 0
                )
                {
                    tags.Remove(LanguageService.GetStringByText("活动"));
                }
                if (News == null || News.Contents == null || News.Contents.Count == 0)
                {
                    tags.Remove(LanguageService.GetStringByText("新闻"));
                }
                Tabs = tags;
                PlayerCardVisibility = Visibility.Visible;
                this.SelectTab = null;
                if (Tabs.Count != 0)
                {
                    this.SelectTab = Tabs[0];
                }
            }
            await RefreshLocalGameUser(null, false);
        }
        else
        {
            ++_playerCardRefreshVersion;
            _playerPrivacySettings = null;
            this.Base = null;
            this.MusicData = null;
            this.BattlePass = null;
            this.MotorData = null;
            this.SelectTab = null;
            PlayerCardVisibility = Visibility.Collapsed;
        }
    }

    [RelayCommand]
    private async Task RefreshLocalGameUser(KRSDKLauncherCacheWrapper wrapper = null)
    {
        await RefreshLocalGameUser(wrapper, true);
    }

    private async Task RefreshLocalGameUser(
        KRSDKLauncherCacheWrapper? wrapper = null,
        bool isRefresh = false
    )
    {
        var refreshVersion = ++_playerCardRefreshVersion;
        var context = GameContext;
        var token = LifetimeToken;
        var cacheType = isRefresh ? HaiyuCacheMode.Refresh : HaiyuCacheMode.Default;
        IsLocalUserRefresh = true;
        var lastSelect = await this.GameContext.GameLocalConfig.GetConfigAsync(
            GameLocalSettingName.LasterSelectLocalUser,
            this.CTS.Token
        );
        if (lastSelect == null)
        {
            LocalUserTitle = LanguageService.GetStringByText("请在右侧选择本地游戏账号信息");
            IsLocalUserRefresh = false;
            SwatchIndex = 2;
            return;
        }
        KRSDKLauncherCacheWrapper? selectItem = null;
        if (wrapper != null)
        {
            selectItem = wrapper;
        }
        else
        {
            var localUsers = await this.GameContext.GetLocalGameOAuthAsync(this.CTS.Token);
            if (localUsers == null || localUsers.Count == 0)
            {
                LocalUserTitle = LanguageService.GetStringByText("未获取到本地游戏账号信息");
                this.Base = null;
                this.MusicData = null;
                this.BattlePass = null;
                this.MotorData = null;
                IsLocalUserRefresh = false;
                return;
            }
            foreach (var item in localUsers)
            {
                var code = KrKeyHelper.Xor(item.OauthCode, 5);
                var userPlayerCache = await this.TryInvokeAsync(async () =>
                    await this.CacheService.GetOrCreateAsync(
                        nameof(WavesV2GameContextViewModel),
                        nameof(QueryPlayerInfo),
                        $"{nameof(QueryPlayerInfo)}:{item.Id}",
                        TimeSpan.FromSeconds(400),
                        async ct => await GameContext.QueryPlayerInfoAsync(code, ct),
                        cacheType,
                        CTS.Token
                    )
                );
                if (userPlayerCache.Code != 0 || userPlayerCache.Result == null)
                {
                    continue;
                }
                var userPlayers = userPlayerCache.Result;
                if (userPlayers == null || userPlayers.Code != 0)
                {
                    continue;
                }
                foreach (var player in userPlayers.Items)
                {
                    if (player is not WavesQueryPlayerItem wavesPlayer)
                    {
                        continue;
                    }
                    KRSDKLauncherCacheWrapper info = new KRSDKLauncherCacheWrapper(
                        item,
                        wavesPlayer
                    );
                    if (info.GetKey == lastSelect)
                    {
                        selectItem = info;
                        break;
                    }
                }
            }
        }
        if (selectItem == null)
        {
            LocalUserTitle = LanguageService.GetStringByText("请选择账号");
            this.Base = null;
            this.MusicData = null;
            this.BattlePass = null;
            this.MotorData = null;
            IsLocalUserRefresh = false;
            return;
        }
        if (selectItem.PlayerItem is not WavesQueryPlayerItem playerItem)
        {
            IsLocalUserRefresh = false;
            return;
        }
        LocalUserTitle = playerItem.RoleName;
        var userPlayerInfoCache = await this.TryInvokeAsync(async () =>
            await this.CacheService.GetOrCreateAsync(
                nameof(WavesV2GameContextViewModel),
                nameof(QueryRoleInfo),
                $"{nameof(QueryRoleInfo)}:{playerItem.Id}",
                TimeSpan.FromSeconds(400),
                async ct =>
                    await this.GameContext.QueryRoleInfoAsync(
                        KrKeyHelper.Xor(selectItem.Cache.OauthCode, 5),
                        playerItem.Id,
                        playerItem.ServerName
                    ),
                cacheType,
                CTS.Token
            )
        );
        if (userPlayerInfoCache.Code != 0 || userPlayerInfoCache.Result == null)
        {
            LocalUserTitle = LanguageService.GetStringByText("获取账号信息失败");
            await WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetStringByText("请重新进入游戏获取信息"),
                Symbol.Clear
            );
            this.GameContext.SystemEventPublisher.Publish(
                new()
                {
                    Message = LanguageService.FormatByText(
                        LanguageService.GetStringByText("体力卡片刷新失败，请重新进入游戏获取")
                    ),
                    Delay = 5,
                }
            );
            IsLocalUserRefresh = false;
            this.Base = null;
            this.MusicData = null;
            this.BattlePass = null;
            this.MotorData = null;
            return;
        }
        var result = userPlayerInfoCache.Result;
        var wavesData = (result.Items[0] as WavesLocalGameRoleItem)!;
        var playerBase = wavesData.Base ?? new();
        var privacySettings =
            playerBase.Id > 0
                ? new WavesPlayerPrivacySettings(
                    context.GameLocalConfig,
                    playerItem.ServerName,
                    playerBase.Id
                )
                : null;
        var isPlayerIdHidden =
            privacySettings != null && await privacySettings.GetPlayerIdHiddenAsync(token);
        if (
            !IsAlive
            || token.IsCancellationRequested
            || !ReferenceEquals(GameContext, context)
            || refreshVersion != _playerCardRefreshVersion
        )
            return;

        _playerPrivacySettings = privacySettings;
        IsPlayerIdHidden = isPlayerIdHidden;
        this.Base = playerBase;
        this.MusicData = wavesData.MusicData;
        this.BattlePass = wavesData.BattlePass ?? new();
        this.MotorData = wavesData.MotorData ?? new();
        SwatchIndex = 1;
        IsLocalUserRefresh = false;
    }

    private bool CanTogglePlayerIdVisibility() => Base?.Id is > 0 && _playerPrivacySettings != null;

    [RelayCommand(CanExecute = nameof(CanTogglePlayerIdVisibility))]
    private async Task TogglePlayerIdVisibilityAsync()
    {
        var settings = _playerPrivacySettings;
        if (Base?.Id is not > 0 || settings == null)
            return;

        var hidden = !IsPlayerIdHidden;
        var token = LifetimeToken;
        var saved = await settings.SetPlayerIdHiddenAsync(hidden, token);
        if (
            !IsAlive
            || token.IsCancellationRequested
            || !ReferenceEquals(_playerPrivacySettings, settings)
        )
            return;

        if (saved)
        {
            IsPlayerIdHidden = hidden;
        }
        else
        {
            await WindowManager.Shell.TipShow.ShowMessageAsync(
                LanguageService.GetStringByText("保存特征码显示设置失败，请重试"),
                Symbol.Clear
            );
        }
    }

    [RelayCommand]
    public void CopyGameItemId()
    {
        if (Base?.Id is not > 0)
            return;
        var package = new DataPackage();
        package.SetText(Base.Id.ToString());
        Clipboard.SetContent(package);
    }

    [RelayCommand]
    public async Task BuildRecordPlanDataAsync()
    {
        await this.AppContext.WindowManager.Shell.DialogManager.ShowWavesRecordCreateForGameAsync(
            this.GameContext.ContextName
        );
    }
}
