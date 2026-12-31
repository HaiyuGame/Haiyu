using System.Globalization;
using Haiyu.Plugin.Common.LegacyMessageBox;
using Microsoft.Extensions.Hosting;
using Microsoft.UI.Xaml.Settings;
using Microsoft.Windows.ApplicationModel.Resources;
using Microsoft.Windows.AppLifecycle;
using Waves.Core.Services;
using Waves.Settings;
using Windows.ApplicationModel.Activation;
using Windows.ApplicationModel.Background;
using Windows.Globalization;
using Windows.UI.StartScreen;
using WinRT;

namespace Haiyu;

public partial class App : ClientApplication
{
    [DllImport("shcore.dll", SetLastError = true)]
    private static extern int SetProcessDpiAwareness(int dpiAwareness);

    private const int PROCESS_PER_MONITOR_DPI_AWARE = 2;
    private AppInstance mainInstance;
    private readonly WinUiApplicationHost _applicationHost;
    private IScreenCaptureService? _screenCaptureService;
    private bool _launchStarted;
    internal bool IsLaunchStarted => _launchStarted;

    public static string AppVersion => "1.6.1";

    public AppSettings AppSettings { get; private set; }

    public App(WinUiApplicationHost applicationHost)
    {
        _applicationHost = applicationHost;
        this.InitializeComponent();
        this.DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        mainInstance = Microsoft.Windows.AppLifecycle.AppInstance.FindOrRegisterForKey(
            "Haiyu_Main"
        );
        mainInstance.Activated += MainInstance_Activated;
    }

    private async void MainInstance_Activated(object? sender, AppActivationArguments e)
    {
        var active = Instance.Host.Services.GetRequiredService<IAppActivation>();
        await active.ExecLaunchActivatedEventArgs(e);
    }

    void CreateFolder()
    {
        Directory.CreateDirectory(AppSettings.BassFolder);
        Directory.CreateDirectory(AppSettings.RecordFolder);
        Directory.CreateDirectory(AppSettings.WavesRecordFolder);
        Directory.CreateDirectory(AppSettings.ColorGameFolder);
        Directory.CreateDirectory(AppSettings.WrallpaperFolder);
        Directory.CreateDirectory(AppSettings.ScreenCaptures);
        Directory.CreateDirectory(AppSettings.LocalUserFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(AppSettings.LogPath)!);
        Directory.CreateDirectory(AppSettings.CloudFolderPath);
    }

    private void App_UnhandledException(
        object sender,
        Microsoft.UI.Xaml.UnhandledExceptionEventArgs e
    )
    {
        if (e.Exception is OperationCanceledException or TaskCanceledException)
        {
            try
            {
                Instance
                    .Host.Services.GetRequiredKeyedService<LoggerService>("AppLog")
                    .WriteWarning(
                        $"[UnhandledCancel] {e.Exception.GetType().Name}: {e.Exception.Message}\n{e.Exception.StackTrace}"
                    );
            }
            catch { }

            e.Handled = true;
            return;
        }
        try
        {
            Instance
                .Host.Services.GetRequiredKeyedService<LoggerService>("AppLog")
                .WriteError($"{e.Exception}\n{e.Exception.StackTrace}");
            LegacyMessageBox.ShowError(
                e.Message + e.Exception.StackTrace,
                LanguageService.GetString("App_ShowErrorWarning")
            );
        }
        catch (Exception ex)
        {
            Instance
                .Host.Services.GetRequiredKeyedService<LoggerService>("AppLog")
                .WriteError($"UnhandledException 处理失败：{ex}");
        }
        finally
        {
            e.Handled = true;
        }
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        _applicationHost.Initialize(LaunchAsync);
    }

    internal async Task<bool> RedirectToMainInstanceAsync()
    {
        if (!mainInstance.IsCurrent)
        {
            var activatedEventArgs = Microsoft
                .Windows.AppLifecycle.AppInstance.GetCurrent()
                .GetActivatedEventArgs();
            await mainInstance.RedirectActivationToAsync(activatedEventArgs);
            return true;
        }
        return false;
    }

    private async Task LaunchAsync()
    {
        _launchStarted = true;
        this.AppSettings = Instance.Host.Services.GetRequiredService<AppSettings>();
        this.UnhandledException += App_UnhandledException;
        CreateFolder();
        if (await AppSettings.GetWallpaperTypeAsync() == null)
        {
            await AppSettings.SetWallpaperTypeAsync("video");
        }
        GameContextFactory.GameBassPath = AppSettings.BassFolder;

        Instance.Host.Services.GetKeyedService<LoggerService>("AppLog").WriteInfo("启动程序中……");

        await LanguageService.InitAsync(Instance.Host.Services.GetRequiredService<AppSettings>());
        await SetTheme();
        await Instance.Host.Services.GetRequiredService<IAppContext<App>>().LauncherAsync(this);
        _screenCaptureService = Instance.Host.Services.GetRequiredService<IScreenCaptureService>();
        _screenCaptureService.Register();
    }

    internal async Task ShutdownAsync()
    {
        mainInstance.Activated -= MainInstance_Activated;
        this.UnhandledException -= App_UnhandledException;
        if (!_launchStarted)
            return;
        try
        {
            await global::Haiyu.Services.DesktopPages.CloudCommandAsync(null)
                .WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception error) { Debug.WriteLine(error); }
        try
        {
            if (_screenCaptureService is IDisposable disposable)
                disposable.Dispose();
            else
                _screenCaptureService?.Unregister();
        }
        finally
        {
            try
            {
                await Instance
                    .Host.Services.GetRequiredService<IWindowManager>()
                    .CloseAllWindowsAsync();
            }
            finally
            {
                Instance.Host.Services.GetRequiredService<IAppContext<App>>().Shutdown();
            }
        }
    }

    private async Task SetTheme()
    {
        var theme = Instance.Host.Services.GetRequiredService<IThemeService>();
        var elementTheme = await AppSettings.GetElementThemeAsync();
        switch (elementTheme)
        {
            case "Light":
                theme.SetTheme(ElementTheme.Light);
                break;
            case "Dark":
                theme.SetTheme(ElementTheme.Dark);
                break;
            case "Default":
                theme.SetTheme(ElementTheme.Default);
                break;
            case null:
            default:
                theme.SetTheme(ElementTheme.Default);
                break;
        }
    }
}
