
using Haiyu.ViewModel.GameViewModels;
using Waves.Core.Models.CloudGame;

namespace Haiyu.WindowModels;


public sealed partial class CloudGameWindows : Window
{
    private bool _isClosing;
    private IServiceScope? _serviceScope;
    public CloudGameingViewModel ViewModel { get; private set; }
    public CloudGameSettingViewModel CloudSettingModel { get; }

    public CloudGameWindows(BrowserSessionLaunchOptions option)
    {
        InitializeComponent();
        this.ExtendsContentIntoTitleBar = true;
        this.AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        _serviceScope = Instance.Host.Services.CreateScope();
        this.ViewModel = _serviceScope.ServiceProvider.GetRequiredService<CloudGameingViewModel>();
        this.CloudSettingModel = _serviceScope.ServiceProvider.GetRequiredService<CloudGameSettingViewModel>();
        ViewModel.SetWebView(this._browser, this, option);
        this.AppWindow.Closing += CloudGameWindows_Closing;
        this.grid.RequestedTheme = Instance.Host.Services.GetRequiredService<IThemeService>().CurrentTheme;
        this._browser.RequestedTheme = Instance.Host.Services.GetRequiredService<IThemeService>().CurrentTheme;
    }

    private void CloudGameWindows_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        this.AppWindow.Closing -= CloudGameWindows_Closing;
        try
        {
            ViewModel?.ShowSystemCursor();
            ViewModel?.Dispose();
            (CloudSettingModel as IDisposable)?.Dispose();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[CloudGameWindows] Dispose on close: {ex}");
        }
        finally
        {
            this.ViewModel = null;
            this.Content = null;
            _serviceScope?.Dispose();
            _serviceScope = null;
        }
    }

    private void TitleBar_PaneToggleRequested(Microsoft.UI.Xaml.Controls.TitleBar sender, object args)
    {
        this.view.IsPaneOpen = !this.view.IsPaneOpen;
    }

}
