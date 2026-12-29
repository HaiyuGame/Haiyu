using CommunityToolkit.WinUI;
using GrayExtension;
using Haiyu.Plugin.Contracts;
using Microsoft.UI.Dispatching;
using Waves.Core.Contracts.CloudGame;
using Waves.Core.GameContext.ContextsV2;
using Waves.Core.GameContext.ContextsV2.Punish;
using Waves.Core.GameContext.ContextsV2.Waves;
using Waves.Core.Services;
using Waves.Settings;
using Windows.UI.StartScreen;
using TitleBar = Haiyu.Controls.TitleBar;

namespace Haiyu.Services;

public class AppContext<T> : IAppContext<T>
    where T : ClientApplication
{
    public AppContext(
        IKuroClient wavesClient,
        IWallpaperService wallpaperService,
        [FromKeyedServices("AppLog")] LoggerService loggerService,
        IWindowManager windowManager,
        IAppActivation appActivation,
        ABIRuntimeService aBIRuntimeService,
        GrayOpenService grayOpenService
    )
    {
        KuroClient = wavesClient;
        WallpaperService = wallpaperService;
        LoggerService = loggerService;
        WindowManager = windowManager;
        AppActivation = appActivation;
        ABIRuntimeService = aBIRuntimeService;
        GrayOpenService = grayOpenService;
    }

    private ContentDialog _dialog;

    public T App { get; private set; }

    public IKuroClient KuroClient { get; }
    public IWallpaperService WallpaperService { get; }
    public LoggerService LoggerService { get; }
    public IWindowManager WindowManager { get; }
    public IAppActivation AppActivation { get; }
    public ABIRuntimeService ABIRuntimeService { get; }
    public GrayOpenService GrayOpenService { get; }
    public NotifyIconWinUI NotifyIcon { get; private set; }

    public async Task LauncherAsync(T app)
    {
        try
        {
            RegisterNotifyIcon();
            var xboxConfig = Instance.Host.Services.GetRequiredService<XBoxConfig>();
            this.App = app;
            #region Mirror
            if (
                Instance.Host.Services.GetRequiredKeyedService<IUpdateService>("Mirror")
                is IMirrorUpdateService mirror
            )
            {
                mirror.SetMirrorKey(await WindowManager.AppSettings.GetMirrorKeyAsync());
            }
            #endregion
            try
            {
                await WindowManager.CreateShellWindowAsync();
            }
            catch (Exception ex) { }
            WindowManager.Shell.GetWindow().Activate();
            await InitGameCoreAsync();
            await CreateJumpListAsync();
        }
        catch (Exception ex)
        {
            LoggerService.WriteError(ex.Message);
            WindowExtension.MessageBox(
                IntPtr.Zero,
                LanguageService.GetString("App_ShowFatalError"),
                "Haiyu",
                0
            );
            WindowExtension.ShellExecute(
                IntPtr.Zero,
                "open",
                AppSettings.BassFolder + "\\appLogs",
                null,
                null,
                WindowExtension.SW_SHOWNORMAL
            );
        }
    }

    private void RegisterNotifyIcon()
    {
        this.NotifyIcon = new();
        this.NotifyIcon.RegisterWin(new WindowEx());
        this.NotifyIcon.CreateTrayIcon(
            AppDomain.CurrentDomain.BaseDirectory + "\\Assets\\appLogo.ico",
            "Haiyu"
        );
        this.NotifyIcon.ContextMenu = new NotifyIconMenu()
        {
            Items = new List<NotifyIconMenuItem>()
            {
                new()
                {
                    Header = LanguageService.GetStringByText("显示主界面"),
                    Command = this.ShowWindowCommand,
                },
                new()
                {
                    Header = LanguageService.GetString("Window_CloseMainWindow"),
                    Command = this.LowPowerModeCommand,
                },
                new()
                {
                    Header = LanguageService.GetStringByText("退出启动器"),
                    Command = this.ExitWindowCommand,
                },
            },
        };
        this.NotifyIcon.LeftDoubleClick += (s, e) =>
        {
            this.ShowWindowCommand.Execute(null);
        };
    }

    IAsyncRelayCommand ShowWindowCommand =>
        new AsyncRelayCommand(async () =>
        {
            if (WindowManager.GetWindowContext(IWindowManager.ShellKey) == null)
            {
                await WindowManager.CreateShellWindowAsync();
            }
            else
            {
                WindowManager.GetWindowContext(IWindowManager.ShellKey)!.Show();
            }
        });

    IAsyncRelayCommand LowPowerModeCommand =>
        new AsyncRelayCommand(async () =>
        {
            await WindowManager.RemoveShellWindowAsync();
        });

    IRelayCommand ExitWindowCommand =>
        new RelayCommand(() =>
        {
            Instance.Host.Services.GetRequiredService<WinUiApplicationHost>().RequestShutdown();
        });

    public void Shutdown()
    {
        if (NotifyIcon is null)
            return;

        var trayWindow = NotifyIcon.Window;
        try
        {
            NotifyIcon.ContextMenu = null;
            NotifyIcon.Dispose();
        }
        finally
        {
            NotifyIcon = null!;
            trayWindow?.Close();
            App = null!;
        }
    }

    private async Task InitGameCoreAsync()
    {
        await this.GrayOpenService.InitAsync(AppSettings.GrayTestFile);
        foreach (var item in GameContextFactory.GetAllLocalContextName())
        {
            var context = Instance.Host.Services.GetRequiredKeyedService<IGameContextV2>(item);
            await context.InitAsync();
        }
        foreach (var item in GameContextFactory.GetAllCloudContextName())
        {
            var context = Instance.Host.Services.GetRequiredKeyedService<IKuroCloudGameContext>(
                item
            );
            await context.InitAsync();
        }
        var wavesCloudService = Instance.Host.Services.GetRequiredService<IWavesCloudGameService>();
        await wavesCloudService.InitAsync();
        await KuroClient.InitAsync();
    }

    private async Task CreateJumpListAsync()
    {
        var jumpList = await JumpList.LoadCurrentAsync();
        #region 鸣潮
        jumpList.Items.Clear();
        foreach (var item in GameContextFactory.GetAllLocalContextName())
        {
            var context = Instance.Host.Services.GetRequiredKeyedService<IGameContextV2>(item);
            var jumpItem = await AppActivation.CreateJumpListsAndInitCoreAsync(context);
            if (jumpItem != null)
            {
                jumpList.Items.Add(jumpItem);
            }
        }
        #endregion
        await jumpList.SaveAsync();
    }

    private void AppWindow_Closing(
        Microsoft.UI.Windowing.AppWindow sender,
        Microsoft.UI.Windowing.AppWindowClosingEventArgs args
    )
    {
        args.Cancel = true;
    }

    public async Task UpdateAppAsync(bool isApply = false, CancellationToken token = default)
    {
        try
        {
            if (DesktopBridge.IsRunningAsMsix())
            {
                return;
            }
            IUpdateService? service = null;
            var source = await WindowManager.AppSettings.GetUpdateTypeAsync();
            if (source == "Cloudflare")
                service = Instance.Host.Services.GetRequiredKeyedService<IUpdateService>(
                    "Cloudflare"
                );
            else if (source == "Github")
            {
                service =
                    Instance.Host.Services.GetKeyedService<Haiyu.Plugin.Contracts.IUpdateService>(
                        "GitHub"
                    );
            }
            else
            {
                service =
                    Instance.Host.Services.GetKeyedService<Haiyu.Plugin.Contracts.IUpdateService>(
                        "Mirror"
                    );
            }
            if (service == null)
                return;
            bool available;
            try
            {
                available = await service.CheckProgramUpdateAsync(Haiyu.App.AppVersion, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (System.IO.InvalidDataException) when (source == "Cloudflare")
            {
                Instance
                    .Host.Services.GetRequiredService<SystemEventPublisher>()
                    .Publish(
                        new SystemMessagerModel
                        {
                            Message = LanguageService.GetStringByText("获取更新信息失败"),
                            Delay = 5,
                        }
                    );
                return;
            }
            if (available)
            {
                var info = await service.GetLasterProgramInfoAsync(token);
                if (info != null)
                {
                    if (
                        !isApply
                        && info.Version == await WindowManager.AppSettings.GetSkipAppVersionAsync()
                    )
                    {
                        return;
                    }
                    info.IsApply = isApply;
                    if (WindowManager.Shell == null)
                    {
                        return;
                    }
                    else
                    {
                        await this.WindowManager.Shell.DialogManager.ShowUpdateDialog(info);
                    }
                }
                else
                {
                    Instance
                        .Host.Services.GetRequiredService<SystemEventPublisher>()
                        .Publish(
                            new SystemMessagerModel()
                            {
                                Message = LanguageService.GetStringByText("获取更新信息失败"),
                                Delay = 5,
                            }
                        );
                }
            }
            else
            {
                Instance
                    .Host.Services.GetRequiredService<SystemEventPublisher>()
                    .Publish(
                        new SystemMessagerModel()
                        {
                            Message = LanguageService.GetStringByText("当前已是最新版本"),
                            Delay = 5,
                        }
                    );
            }
        }
        catch (Exception)
        {
            throw;
        }
    }
}
