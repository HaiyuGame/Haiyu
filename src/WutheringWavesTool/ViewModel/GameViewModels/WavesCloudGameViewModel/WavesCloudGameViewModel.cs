using System.Text;
using Haiyu.Controls.Models;
using Waves.Api.Models.CloudGame;
using Waves.Core.Common;
using Waves.Core.Contracts.CloudGame;
using Waves.Core.Models.CloudGame;
using Waves.Core.Models.Enums;
using Waves.Core.Services.CloudGameServices;
using Windows.Wdk;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Haiyu.ViewModel.GameViewModels;

public sealed partial class WavesCloudGameViewModel : ViewModelBase
{
    public IKuroCloudGameContext KuroCloudGameContext { get; }
    public IWindowManager WindowManager { get; }
    public IAppContext<App> App { get; }
    public IViewFactorys ViewFactorys { get; }
    public IWavesCloudGameService WavesCloudGameService { get; }
    public Haiyu.Services.WavesRecordManager WavesRecordManager { get; }
    public IWallpaperService WallpaperService { get; }

    [ObservableProperty]
    public partial ObservableCollection<CloudGameLoginSession> Logins { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [ObservableProperty]
    public partial WallDataWrapper WallData { get; set; } = CreateEmptyWallData();

    [ObservableProperty]
    public partial int NodesCount { get; set; }

    CloudGameUIActive _startBthActive;

    // 用于阻止删除用户之前启动的余额请求在完成后把旧数据重新写回界面。
    private int _wallDataRefreshVersion;

    private static WallDataWrapper CreateEmptyWallData() =>
        new()
        {
            FreeString = string.Empty,
            PlayerCardString = string.Empty,
            ExperienseTimeString = string.Empty,
            PayString = string.Empty,
        };

    public WavesCloudGameViewModel(
        IWallpaperService wallpaperService,
        [FromKeyedServices(nameof(Waves.Core.Services.KuroCloudGameContext))]
            IKuroCloudGameContext kuroCloudGameContext,
        IWindowManager windowManager,
        IAppContext<App> app,
        IViewFactorys viewFactorys,
        IWavesCloudGameService wavesCloudGameService,
        Haiyu.Services.WavesRecordManager wavesRecordManager
    )
    {
        WallpaperService = wallpaperService;
        KuroCloudGameContext = kuroCloudGameContext;
        WindowManager = windowManager;
        App = app;
        ViewFactorys = viewFactorys;
        WavesCloudGameService = wavesCloudGameService;
        WavesRecordManager = wavesRecordManager;
        KuroCloudGameContext.CloudGameProcessTracker.OnProgressChanged +=
            CloudGameProcessTracker_OnProgressChanged;
        ;
        RegisterMessager();
    }

    private async void CloudGameProcessTracker_OnProgressChanged(CloudGameProcessTracker obj)
    {
        if (!IsAlive)
            return;

        await WindowManager.Shell.TryInvokeAsync(async () =>
        {
            if (!IsAlive)
                return;
            var state = await this.KuroCloudGameContext.GetCloudStateAsync();
            if (obj == null)
                return;
            if (obj.CoreType == CloudCoreType.OpeningWeb && obj.QueueResult != null)
            {
                BottomText = LanguageService.FormatByText(
                    LanguageService.GetStringByText("正在游戏")
                );
                StartGameText = LanguageService.GetStringByText("停止游戏");
                if (
                    (state.WindowHandle != null && state.WindowHandle != nint.MinValue)
                    || !string.IsNullOrWhiteSpace(state.WindowTitleKey)
                )
                {
                    //防止重复启动
                    return;
                }
                CloudGameWindows window = new CloudGameWindows(obj.QueueResult);
                var title = Guid.NewGuid().ToString();
                window.Title = title;
                window.Activate();

                this.KuroCloudGameContext.SetGameingWindow((nint) window.GetWindowHandle(), title);
                this._startBthActive = CloudGameUIActive.StopGame;
                _ = global::Haiyu.Services.DesktopPages.CloudAckAsync();
            }
            else if (obj.CoreType == CloudCoreType.QueueUp)
            {
                BottomText = LanguageService.FormatByText(
                    LanguageService.GetStringByText("排队：{0}，{1}秒内"),
                    obj.QueueQty,
                    obj.QueueWaitSecond
                );
                StartGameText = LanguageService.GetStringByText("停止排队");
                this._startBthActive = CloudGameUIActive.QueueUp;
            }
            else if (obj.CoreType == CloudCoreType.Message)
            {
                if (
                    state.WindowHandle is null
                    || state.WindowHandle == nint.MinValue
                    || string.IsNullOrWhiteSpace(state.WindowTitleKey)
                )
                {
                    this._startBthActive = CloudGameUIActive.StartGame;
                    StartGameText = LanguageService.GetStringByText("进入游戏");
                    BottomText = LanguageService.GetStringByText("准备就绪");
                }
                _ = global::Haiyu.Services.DesktopPages.CloudAckAsync();
                if (!string.IsNullOrWhiteSpace(obj.Message))
                    await ShowStartErrorAsync(obj.Message);
            }
            else
            {
                if (
                    state.WindowHandle is null
                    || state.WindowHandle == nint.MinValue
                    || string.IsNullOrWhiteSpace(state.WindowTitleKey)
                )
                {
                    this._startBthActive = CloudGameUIActive.StartGame;
                    StartGameText = LanguageService.GetStringByText("进入游戏");
                    BottomText = LanguageService.GetStringByText("准备就绪");
                }
                else
                {
                    Span<char> buffer = new char[512];
                    var len = Windows.Win32.PInvoke.GetWindowText(
                        new HWND((IntPtr) state.WindowHandle),
                        buffer
                    );
                    var text = new string(buffer[..len]) ?? "";
                    StartGameText = LanguageService.GetStringByText("终止游戏");
                    BottomText = LanguageService.GetStringByText("游戏中");
                    this._startBthActive = CloudGameUIActive.StopGame;
                }
            }
        });
    }

    void RefreshUIAsync()
    {
        CloudGameProcessTracker_OnProgressChanged(
            this.KuroCloudGameContext.CloudGameProcessTracker
        );
    }

    private void RegisterMessager()
    {
        this.Messenger.Register<CloudLoginMessager>(this, CloudLoginMethod);
        this.Messenger.Register<RefreshGamePageMessager>(this, RefreshGamePageMethod);
        this.Messenger.Register<DeleteCloudUserMessager>(this, DeleteCloudUserMethod);
    }

    private void DeleteCloudUserMethod(object recipient, DeleteCloudUserMessager message)
    {
        if (string.IsNullOrWhiteSpace(this._userId))
            return;
        if (message.id == this._userId)
        {
            Interlocked.Increment(ref this._wallDataRefreshVersion);
            this.WallData = CreateEmptyWallData();
            this.UserName = string.Empty;
            this._userId = string.Empty;
        }
    }

    private void RefreshGamePageMethod(object recipient, RefreshGamePageMessager message)
    {
        _ = Loaded();
    }

    private void CloudLoginMethod(object recipient, CloudLoginMessager message)
    {
        _ = RunWhileAliveAsync(async _ =>
        {
            await this.WavesCloudGameService.SetCurrentUserSession(message.UserName);
            await this.RefreshUserAsync();
        });
    }

    private CancellationTokenSource? _cloudEvents;
    protected override void OnDisposing()
    {
        _cloudEvents?.Cancel();
        _cloudEvents?.Dispose();
        KuroCloudGameContext.CloudGameProcessTracker.OnProgressChanged -=
            CloudGameProcessTracker_OnProgressChanged;
    }

    [RelayCommand]
    Task Loaded() =>
        RunWhileAliveAsync(async loadToken =>
        {
            try
            {
                _cloudEvents?.Cancel();
                _cloudEvents?.Dispose();
                _cloudEvents = CancellationTokenSource.CreateLinkedTokenSource(LifetimeToken);
                _ = global::Haiyu.Services.DesktopPages.ObserveCloudAsync(
                    KuroCloudGameContext, WindowManager.Shell.GetWindow(), _cloudEvents.Token);
                IsRefreshing = true;
                WallpaperService.SetMediaForUrl(
                    WallpaperShowType.Image,
                    "https://aki-gm-resources-back.aki-game.com/pv/cg/login.webp"
                );
                WallpaperService.RestartVideo();
                await RefreshUserAsync();
                this.RefreshUIAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                this.Logger.WriteError(ex.Message + ex.StackTrace);
            }
            finally
            {
                if (IsAlive)
                    IsRefreshing = false;
            }
        });

    [RelayCommand]
    async Task InvokeTask()
    {
        if (this._startBthActive == CloudGameUIActive.StartGame)
        {
            try
            {
                await RunWhileAliveAsync(StartGameAsync);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Logger.WriteError(ex.Message + ex.StackTrace);
                if (IsAlive)
                    await ShowStartErrorAsync("云鸣潮启动失败，请重试。");
            }
        }
        else if (_startBthActive == CloudGameUIActive.QueueUp)
        {
            await this.KuroCloudGameContext.StopQueueAsync();
        }
        else if (_startBthActive == CloudGameUIActive.StopGame)
        {
            this.KuroCloudGameContext.CloudGameEventPublisher.Publish(new(CloudCoreType.ReqExit));
        }
    }

    public uint GetDefaultPayType(WalletData walletInfo)
    {
        // 先判空再取值
        if (
            walletInfo.TimeCardInfo is not null
            && walletInfo.TimeCardInfo.ExpireTimeSeconds > DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        )
        {
            return (uint) CloudPayType.Pay;
        }
        if (
            walletInfo.ExperienceCardInfo is not null
            && (
                walletInfo.ExperienceCardInfo.Day > 0
                || walletInfo.ExperienceCardInfo.Hour > 0
                || walletInfo.ExperienceCardInfo.Minute > 0
                || walletInfo.ExperienceCardInfo.Second > 0
            )
        )
        {
            return (uint) CloudPayType.Experience; // 体验卡 → Experience(4)
        }
        var freeSeconds = walletInfo.FreeTimeInfo?.LeftSeconds ?? 0;
        var paySeconds = walletInfo.PayTimeInfo?.LeftSeconds ?? 0;
        if (freeSeconds > 0)
            return (uint) CloudPayType.Free;
        if (paySeconds > 0)
            return (uint) CloudPayType.Pay;
        return (uint) CloudPayType.Pay;
    }

    /// <summary>
    /// 构建当前设备最佳的清晰度
    /// </summary>
    /// <returns></returns>
    public async Task<StreamQualityOptions?> GetOptionsAsync()
    {
        try
        {
            var dpi = (int)
                HwndExtensions.GetDpiForWindow(
                    App.WindowManager.Shell.GetWindow().GetWindowHandle()
                );
            var area = DisplayArea.Primary.OuterBounds;
            return await KuroCloudGameContext.GetOptionsAsync(dpi, area.Width, area.Height);
        }
        catch (Exception ex)
        {
            Logger.WriteError($"构建清晰度出错:{ex.Message}");
            return null;
        }
    }

    [RelayCommand]
    async Task OpenSettingsDialog()
    {
        await this.WindowManager.Shell.DialogManager.ShowWavesCloudSettingAsync(GameType.Waves);
    }

    [RelayCommand]
    async Task ShowWavesAnalysis()
    {
        var selectLogin = await this.WavesCloudGameService.GetCurrentUserSession();
        if (selectLogin == null)
        {
            SystemEventMessager.Publish(
                new() { Message = LanguageService.GetStringByText("请登录并选中一个鸣潮账号") }
            );
            return;
        }
        try
        {
            var sessionId = await WavesRecordManager.CreateCloudRecordAsync(
                selectLogin,
                selectLogin.PhoneToken.Phone,
                LifetimeToken
            );
            if (IsAlive) ViewFactorys.ShowWavesRecordManagerWindow(sessionId);
        }
        catch (OperationCanceledException) when (!IsAlive) { }
        catch (Exception ex)
        {
            if (IsAlive) SystemEventMessager.Publish(new() { Message = ex.Message });
        }
    }

    [RelayCommand]
    async Task OpenWavesCloudManagerDialog()
    {
        await this.WindowManager.Shell.DialogManager.ShowCloudUserManagerDialogAsync();
        await RefreshCardAsync();
    }
}

public enum CloudGameUIActive : uint
{
    /// <summary>
    /// 终止游戏
    /// </summary>
    StopGame,

    /// <summary>
    /// 排队中
    /// </summary>
    QueueUp,

    /// <summary>
    /// 开始游戏
    /// </summary>
    StartGame,
}
