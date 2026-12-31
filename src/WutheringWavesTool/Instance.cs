using Cacheing;
using GrayExtension;
using Haiyu.Common.Contracts;
using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Models;
using Haiyu.DynamicIsland.Services;
using Haiyu.DynamicIsland.ViewModels;
using Haiyu.DynamicIsland.Views.GameTask.Services;
using Haiyu.DynamicIsland.Views.Music.Services;
using Haiyu.DynamicIsland.Views.Notification.Services;
using Haiyu.DynamicIsland.Views.ServerSelect.Services;
using Haiyu.Guide.Services;
using Haiyu.Pages.Communitys;
using Haiyu.Pages.Dialogs.WavesRecords;
using Haiyu.Pages.Toolkits;
using Haiyu.Pages.WavesRecord;
using Haiyu.Plugin.Common;
using Haiyu.Plugin.Contracts;
using Haiyu.ServiceHost;
using Haiyu.ServiceHost.Contracts;
using Haiyu.ServiceHost.Services;
using Haiyu.Services.Guide;
using Haiyu.Services.Navigations.NavigationViewServices;
using Haiyu.Services.Tasks;
using Haiyu.ViewModel.Communitys;
using Haiyu.ViewModel.DialogViewModels.WavesRecords;
using Haiyu.ViewModel.GameViewModels;
using Haiyu.ViewModel.GameViewModels.GameContexts;
using Haiyu.ViewModel.OOBEViewModels;
using Haiyu.ViewModel.ToolkitsViewModel;
using Haiyu.ViewModel.WavesRecordManagerVM;
using Haiyu.ViewModel.WikiViewModels;
using MemoryPack;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Waves.Api.Models.CloudGame;
using Waves.Api.Models.Record;
using Waves.Api.Models.Wrappers;
using Waves.Core.Contracts.CloudGame;
using Waves.Core.Models;
using Waves.Core.Services;
using Waves.Core.Services.CloudGameServices;
using Waves.Settings;

namespace Haiyu;

public static class Instance
{
    public static IHost Host { get; private set; }

    public static IHost CreateHost(string[] args)
    {
        EnsureMemoryPackFormatters();
        Host = Microsoft
            .Extensions.Hosting.Host.CreateDefaultBuilder(args)
            .RegisterCache()
            .AppBuilder()
            .Build();
        return Host;
    }

    static void EnsureMemoryPackFormatters()
    {
        MemoryPackFormatterProvider.Register<RecordCardItemWrapper>();
        MemoryPackFormatterProvider.Register<RecordCacheDetily>();
        MemoryPackFormatterProvider.Register<WavesAnalysisPlayerCard>();
        MemoryPackFormatterProvider.Register<WavesAnalysisPlayerCardItem>();
        MemoryPackFormatterProvider.Register<Datum>();
        MemoryPackFormatterProvider.Register<LocalAccount>();
    }

    /// <summary>
    /// 主窗口获取Service位置
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    /// <exception cref="ArgumentException"></exception>
    public static T? GetService<T>()
        where T : notnull
    {
        var windowManager = Host.Services.GetService<IWindowManager>();
        var shellContext = windowManager?.GetWindowContext(IWindowManager.ShellKey);
        var provider = shellContext?.Service.ServiceProvider ?? Host.Services;

        if (provider.GetRequiredService<T>() is not T v)
        {
            throw new ArgumentException(LanguageService.GetStringByText("服务未注入"));
        }
        return v;
    }

    public static (IServiceScope Scope, T Service) CreateScopedService<T>()
        where T : notnull
    {
        var windowManager = Host.Services.GetService<IWindowManager>();
        var shellContext = windowManager?.GetWindowContext(IWindowManager.ShellKey);
        var rootProvider = shellContext?.Service.ServiceProvider ?? Host.Services;
        var scope = rootProvider.CreateScope();
        try
        {
            return (scope, scope.ServiceProvider.GetRequiredService<T>());
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }
}

public static class InstanceBuilderExtensions
{
    /// <summary>
    /// 构建容器
    /// </summary>
    /// <param name="builder"></param>
    /// <returns></returns>
    public static IHostBuilder AppBuilder(this IHostBuilder builder)
    {
        builder.ConfigureServices(
            (Service) =>
            {
                Service.AddSingleton<WinUiApplicationHost>();
                Service.AddSingleton<App>();
                #region View and ViewModel
                Service
                    .AddSingleton<RpcService>(
                        (s) =>
                        {
                            RpcService service = new RpcService(
                                s.GetRequiredKeyedService<LoggerService>("AppLog"),
                                s.GetRequiredService<RpcSettings>()
                            );
                            service.RegisterMethod(
                                s.GetRequiredService<IRpcMethodService>().Method
                            );
                            return service;
                        }
                    )
                    .AddHostedService<RpcService>(s => s.GetRequiredService<RpcService>())
                    .AddSingleton<IRuntimeStatusService, RuntimeStatusService>()
                    .AddDynamicIsland(island =>
                    {
                        island.AddLazyCapsule<SystemNotificationIslandItemViewModel>(
                            id: SystemNotificationCapsuleCoordinator.CapsuleId,
                            kind: SystemNotificationCapsuleCoordinator.CapsuleKind,
                            priority: DynamicIslandPriority.Notification,
                            isPreloaded: false
                        );
                        island.AddCoordinator<SystemNotificationCapsuleCoordinator>();
                        island.AddLazyCapsule<
                            ServerSelectIslandItemViewModel,
                            IServerSelectService,
                            ServerSelectService
                        >(
                            id: ServerSelectCapsuleCoordinator.CapsuleId,
                            kind: "server-select",
                            priority: DynamicIslandPriority.Context,
                            isPreloaded: false,
                            visibleScopes: (string[])
                                [HaiyuGuideScopes.WavesV2, HaiyuGuideScopes.PunishV2],
                            outsideScopePolicy: DynamicIslandOutsideScopePolicy.Release
                        );
                        island.AddCoordinator<ServerSelectCapsuleCoordinator>();
                        island.AddLazyCapsule<GameTaskIslandItemViewModel>(
                            id: GameTaskCapsuleCoordinator.CapsuleId,
                            kind: GameTaskCapsuleCoordinator.CapsuleKind,
                            priority: DynamicIslandPriority.Status,
                            isPreloaded: false
                        );
                        island.AddCoordinator<GameTaskCapsuleCoordinator>();
                        island.AddLazyCapsule<
                            MusicIslandItemViewModel,
                            IMusicPlayerService,
                            MusicPlayerService
                        >(
                            id: "music",
                            kind: "music",
                            priority: DynamicIslandPriority.Media,
                            isPreloaded: false
                        );
                    })
                    .AddGuide(guide =>
                    {
                        guide.UsePersistence<Haiyu.Services.Guide.AppSettingsGuidePersistence>();
                        guide.AddFlowProvider<Haiyu.Services.Guide.HaiyuGuideFlowProvider>();
                    })
                    .AddTransient<RuntimeStatusViewModel>()
                    .AddSingleton<AppSettings>()
                    .AddSingleton<RpcSettings>()
                    .AddSingleton<MusicPlayerSettings>()
                    .AddTransient<IAppActivation, AppActivation>()
                    #region XBox
                    .AddSingleton<XBoxConfig>()
                    #endregion
                    .AddTransient<IRpcMethodService, RpcMethodService>()
                    .AddTransient<ShellPage>()
                    .AddTransient<ShellViewModel>()
                    .AddTransient<OOBEPage>()
                    .AddTransient<OOBEViewModel>()
                    #region WavesRecord
                    .AddTransient<WavesRecordManagerPage>()
                    .AddTransient<WavesRecordManagerViewModel>()
                    #endregion
                    .AddTransient<SettingViewModel>()
                    .AddTransient<SettingNavigation>()
                    .AddSingleton<SystemProxySettings>()
                    .AddTransient<GamerSignPage>()
                    .AddTransient<GamerSignViewModel>()
                    .AddTransient<DeviceInfoPage>()
                    .AddTransient<DeviceInfoViewModel>()
                    .AddTransient<HomeViewModel>()
                    .AddTransient<LanguageSelectViewModel>()
                    .AddTransient<CloudGameingViewModel>()
                    #region GameContext
                    .AddTransient<PunishV2GameContextViewModel>()
                    .AddTransient<WavesV2GameContextViewModel>()
                    .AddTransient<WavesCloudGameViewModel>()
                    #endregion
                    #region Wiki
                    .AddTransient<WavesWikiViewModel>()
                    .AddTransient<PunishWikiViewModel>()
                    #endregion
                    #region Dialog
                    .AddTransient<LoginDialog>()
                    .AddTransient<LoginGameViewModel>()
                    .AddTransient<GameLauncherCacheManager>()
                    .AddTransient<GameLauncherCacheViewModel>()
                    .AddTransient<WebGameLogin>()
                    .AddTransient<WebGameViewModel>()
                    .AddTransient<SelectGameFolderDialogV2>()
                    .AddTransient<SelectGameFolderViewModelV2>()
                    .AddTransient<SelectGameBunleDialog>()
                    .AddTransient<SelectGameBunleViewModel>()
                    .AddTransient<CloseDialog>()
                    .AddTransient<SelectDownloadGameDialogV2>()
                    .AddTransient<SelectDownloadGameViewModelV2>()
                    .AddTransient<QRLoginDialog>()
                    .AddTransient<QrLoginViewModel>()
                    .AddTransient<LocalUserManagerDialog>()
                    .AddTransient<LocalUserManagerViewModel>()
                    .AddTransient<DeleteFileDialog>()
                    .AddTransient<DeleteFileViewModel>()
                    .AddTransient<UpdateGameDialogV2>()
                    .AddTransient<UpdateGameViewModelV2>()
                    .AddTransient<GameResourceDialogV2>()
                    .AddTransient<GameResourceViewModelV2>()
                    .AddTransient<UpdateAppDialog>()
                    .AddTransient<DownloadFileDialog>()
                    .AddTransient<UpdateAppViewModel>()
                    .AddTransient<DownloadFileViewModel>()
                    .AddTransient<CloudGameSettingViewModel>()
                    .AddTransient<CloudGameSettingDialog>()
                    .AddTransient<KuroGameSettingDialog>()
                    .AddTransient<KuroGameSettingViewModel>()
                    .AddTransient<LocalGameTokenDialog>()
                    .AddTransient<LocalGameTokenViewModel>()
                    .AddTransient<WebViewCabManagerDialog>()
                    .AddTransient<WavesCloudUserViewModel>()
                    .AddTransient<WavesCloudUserDialog>()
                    .AddTransient<WebViewCabManagerViewModel>()
                    .AddTransient<CloudSelectNodeDialog>()
                    .AddTransient<CloudSelectNodeViewModel>()
                    .AddTransient<ClearMemoryDialog>()
                    .AddTransient<ClearMemoryViewModel>()
                    .AddTransient<GrayMenuDialog>()
                    .AddTransient<GrayMenuViewModel>()
                    .AddTransient<CreateForGameContextDialog>()
                    .AddTransient<CreateForGameContextViewModel>()
                    .AddTransient<MergeRecordDialog>()
                    .AddTransient<WutheringWavesToolImportDialog>()
                    .AddTransient<MergeRecordViewModel>()
                    .AddTransient<RenameRecordDialog>()
                    .AddTransient<RenameRecordViewModel>()
                    #endregion
                #endregion
                    #region More
                    .AddTransient<IPageService, PageService>()
                    .AddSingleton<IWavesCloudGameService, WavesCloudGameService>()
                    .AddKeyedSingleton<IUpdateService, GithubUpdateService>("GitHub")
                    .AddKeyedSingleton<IUpdateService, MirrorUpdateService>("Mirror")
                    .AddKeyedTransient<IUpdateService, CloudflareUpdateService>("Cloudflare")
                    .AddSingleton<GrayOpenService>()
                    .AddSingleton<WavesRecordManager>()
                    #endregion
                    #region Base
                    .AddSingleton<IAppContext<App>, AppContext<App>>()
                    .AddSingleton<IKuroClient, global::Haiyu.KuroClient.KuroClient>()
                    .AddTransient<IPlayerCardService, PlayerCardService>()
                    .AddSingleton<IScreenCaptureService, ScreenCaptureService>()
                    .AddTransient<
                        IOfficialLauncherRecordService,
                        Haiyu.Services.OfficialLauncherRecordService
                    >()
                    .AddSingleton<IGameWikiClient, GameWikiClient>()
                    .AddTransient<IViewFactorys, ViewFactorys>()
                    .AddSingleton<IThemeService, ThemeService>()
                    .AddSingleton<IKuroAccountService, KuroAccountService>()
                    .AddSingleton<IGameLogService, GameLogService>()
                    .AddSingleton<AutoKuroGameSignService>()
                    .AddSingleton<AutoKuroClientSignService>()
                    .AddSingleton<ITaskManager, TaskManager>(s => CreateTask(s))
                    .AddSingleton<CloudConfigManager>(
                        (s) =>
                        {
                            var mananger = new CloudConfigManager(AppSettings.CloudFolderPath);
                            return mananger;
                        }
                    )
                    .AddSingleton<IWallpaperService, WallpaperService>(
                        (s) =>
                        {
                            var service = new WallpaperService(
                                s.GetRequiredService<IWindowManager>()
                            );
                            service.RegisterHostPath(AppSettings.WrallpaperFolder);
                            return service;
                        }
                    )
                    #endregion
                    #region Navigation
                    //作用域
                    .AddScoped<INavigationService, ShellNavigationService>()
                    .AddScoped<IOverlayLayer, OverlayLayer>()
                    .AddScoped<INavigationViewService, ShellNavigationViewService>()
                    .AddKeyedTransient<INavigationService, GameWikiNavigationService>(
                        nameof(GameWikiNavigationService)
                    )
                    .AddKeyedSingleton<INavigationService, OOBENavigationService>(
                        nameof(OOBENavigationService)
                    )
                    #endregion
                    #region Plugin
                    .AddTransient<IWavesPlayerCardCacheServices, WavesPlayerCardCacheServices>(
                        _ => new WavesPlayerCardCacheServices(AppSettings.WavesRecordFolder)
                    )
                    .AddKeyedTransient<IWavesPlayerCardCacheServices, WavesPlayerCardCacheServices>(
                        $"{nameof(WavesPlayerCardCacheServices)}V3",
                        (s, o) => new WavesPlayerCardCacheServices(AppSettings.WavesRecordFolderV3)
                    )
                    .AddSingleton<ABIRuntimeService>()
                    #endregion
                    #region Toolkit
                    .AddTransient<ToolkitPage>()
                    .AddTransient<ToolkitViewModel>()
                    .AddTransient<AutoKuroTokenPage>()
                    .AddTransient<AutoKuroTokenViewModel>()
                    .AddTransient<MonitorToolPage>()
                    .AddTransient<MonitorToolViewModel>()
                    .AddTransient<MonitorSettingPage>()
                    .AddTransient<MonitorSettingViewModel>()
                    #endregion
                    #region WindowContext
                    .AddScoped<ITipShow, TipShow>()
                    .AddScoped<IDialogManager, DialogManager>()
                    .AddScoped<IPickersService, NativePickersService>()
                    .AddScoped<DialogSession>()
                    .AddScoped<WindowSession>()
                    .AddScoped<KuroDataCenterWindow>()
                    .AddSingleton<IWindowManager, Services.WindowManager>()
                    #endregion
                    .AddKeyedSingleton<LoggerService>(
                        "AppLog",
                        (s, e) =>
                        {
                            var logger = new LoggerService();
                            logger.InitLogger(AppSettings.LogPath, Serilog.RollingInterval.Day);
                            return logger;
                        }
                    )
                    #region Record
                    .AddScoped<ITipShow, TipShow>()
                    .AddKeyedScoped<INavigationService, RecordNavigationService>(
                        nameof(RecordNavigationService)
                    )
                    .AddScoped<IRecordCacheService, RecordCacheService>()
                    .AddKeyedScoped<IGamerRoilContext, GamerRoilContext>(nameof(GamerRoilContext))
                    .AddKeyedScoped<INavigationService, GameRoilNavigationService>(
                        nameof(GameRoilNavigationService)
                    )
                    #endregion
                    .AddGameContext();
            }
        );
        return builder;
    }

    private static TaskManager CreateTask(IServiceProvider s)
    {
        TaskManager taskManager = new TaskManager(s.GetRequiredService<AppSettings>());
        #region 自动签到
        var autoSignTask = s.GetRequiredService<AutoKuroGameSignService>();
        var kuroTask = s.GetRequiredService<AutoKuroClientSignService>();
        taskManager.RegsiterTask(autoSignTask);
        taskManager.RegsiterTask(kuroTask);
        #endregion
        return taskManager;
    }
}
