using Haiyu.Plugin.Extensions;
using Haiyu.Plugin.Services;
using Waves.Settings;
using Windows.Graphics.Imaging;
using WinUIEx.Messaging;

namespace Haiyu.Services;

public class ScreenCaptureService : IScreenCaptureService, IDisposable
{
    private WinUIEx.Messaging.WindowMessageMonitor? _monitor;
    private readonly nint _windowHandle;
    private bool _hotKeyRegistered;

    private const int HOTKEY_ID = 141;
    public IAppContext<App> AppContext { get; }
    public AppSettings AppSettings { get; }

    public ScreenCaptureService(IAppContext<App> appContext, AppSettings appSettings)
    {
        AppContext = appContext;
        AppSettings = appSettings;
        _windowHandle = AppContext.WindowManager.Shell.GetWindow().GetWindowHandle();
        _monitor = new WinUIEx.Messaging.WindowMessageMonitor(
            AppContext.WindowManager.Shell.GetWindow()
        );
        _monitor.WindowMessageReceived += Monitor_WindowMessageReceived;
    }

    public (bool, string) Register()
    {
        Unregister();
        int? modifier = 0;
        int? key = 0;
        var captureModifierKey = AppSettings.GetCaptureModifierKeyAsync().GetAwaiter().GetResult();
        var captureKey = AppSettings.GetCaptureKeyAsync().GetAwaiter().GetResult();
        if (string.IsNullOrWhiteSpace(captureModifierKey) || string.IsNullOrWhiteSpace(captureKey))
        {
            modifier = ModifierKey.GetDefault().Where(x => x.Name == "Win").FirstOrDefault()?.Value;
            key = Keys.GetDefault().Where(x => x.Name == "F8").FirstOrDefault()?.Value;
        }
        else
        {
            modifier = ModifierKey
                .GetDefault()
                .Where(x => x.Name == captureModifierKey)
                .FirstOrDefault()
                ?.Value;
            key = Keys.GetDefault().Where(x => x.Name == captureKey).FirstOrDefault()?.Value;
        }
        if (modifier == null || key == null)
        {
            return (false, LanguageService.GetStringByText("热键失效！"));
        }
        bool success = Haiyu.Plugin.Extensions.NativeMethods.RegisterHotKey(
            _windowHandle,
            HOTKEY_ID,
            modifier.Value,
            key.Value
        );
        _hotKeyRegistered = success;
        return (
            false,
            LanguageService.FormatByText(LanguageService.GetStringByText("快捷键注册"))
                + (
                    success
                        ? LanguageService.GetStringByText("成功")
                        : LanguageService.GetStringByText("失败")
                )
        );
    }

    private void Monitor_WindowMessageReceived(
        object sender,
        WinUIEx.Messaging.WindowMessageEventArgs e
    )
    {
        if (e.Message.MessageId == 0x0312)
        {
            if (e.Message.WParam == HOTKEY_ID)
            {
                if (!Convert.ToBoolean(AppSettings.GetIsCaptureAsync().GetAwaiter().GetResult()))
                    return;
                Task.Run(Capture).GetAwaiter().GetResult();
            }
        }
    }

    private async Task Capture()
    {
        int width,
            height;
        byte[] rawPixels = ScreenCapture.CaptureScreenPixels(out width, out height);
        await ScreenCapture.SaveRawPixelsToFileAsync(
            rawPixels,
            width,
            height,
            AppSettings.ScreenCaptures + "\\" + DateTime.Now.ToString("yyyyMMddHHmmssff") + ".png",
            BitmapEncoder.PngEncoderId
        );
    }

    public void Unregister()
    {
        if (!_hotKeyRegistered)
            return;
        Haiyu.Plugin.Extensions.NativeMethods.UnregisterHotKey(
            _windowHandle,
            HOTKEY_ID
        );
        _hotKeyRegistered = false;
    }

    public void Dispose()
    {
        Unregister();
        if (_monitor is not null)
        {
            _monitor.WindowMessageReceived -= Monitor_WindowMessageReceived;
            _monitor.Dispose();
            _monitor = null;
        }
    }
}
