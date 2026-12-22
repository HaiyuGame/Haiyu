using System.Collections.Specialized;
using Haiyu.Common.WindowContext;
using Haiyu.Pages.GamePages;
using Microsoft.UI.Xaml.Hosting;

namespace Haiyu.Pages;

public sealed partial class ShellPage : Page, IDisposable
{
    private bool _disposed;

    public ShellPage(ShellViewModel viewModel)
    {
        this.InitializeComponent();
        this.ViewModel = viewModel;
        this.Loaded += ShellPage_Loaded;
        navigationView.ItemInvoked += RecordNavigationInvoked;
        this.ViewModel.WindowManager.Shell.NavigationService.Navigated +=
            HomeNavigationService_Navigated;
        this.ViewModel.WindowManager.Shell.NavigationService.RegisterView(this.frame);
        this.ViewModel.WindowManager.Shell.NavigationViewService.Register(
            this.navigationView,
            this.ViewModel.WindowManager.Shell.NavigationService
        );
        this.ViewModel.WindowManager.Shell.TipShow.Owner = this.panel;
        if (this.ViewModel.WindowManager.Shell is ShellWindowContext shell)
        {
            shell.MainTitle = this.titlebar;
        }
        this.ViewModel.AppContext.WallpaperService.RegisterMediaHost(mediaControl);
    }

    private void HomeNavigationService_Navigated(object sender, NavigationEventArgs e)
    {
        HideRecords(restoreBackdrop: false);
        ApplyPageBackdrop(e.SourcePageType);
        ViewModel.SetSelectItem(e.SourcePageType);
        this.ViewModel.WindowManager.Shell.NavigationService.ClearHistory();
        GC.Collect();
    }

    // Inline pages bypass Frame.Navigated. Use the same wallpaper and Mica
    // treatment for them as for ordinary navigation, including Settings.
    private void ApplyPageBackdrop(Type? pageType)
    {
        bool useWallpaper = pageType == typeof(PunishV2GamePage)
            || pageType == typeof(WavesV2GamePage)
            || pageType == typeof(WavesCloudGamePage);
        if (useWallpaper) To0.Start();
        else To8.Start();
        titlebar.UpDate();
        mediaControl.SetNavigationPaused(!useWallpaper);
    }

    public ShellViewModel ViewModel { get; }

    private void ShellPage_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        this.ViewModel.WindowManager.Shell.DialogManager.RegisterRoot(this.XamlRoot);
    }

    private void ComboBox_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        this.titlebar.UpDate();
    }

    private void notify_LeftDoubleClick(object sender, EventArgs args)
    {
        this.ViewModel.ShowWindowCommand.Execute(null);
    }

    private void OpenMessagePane(object sender, RoutedEventArgs e)
    {
        view.IsPaneOpen = !view.IsPaneOpen;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        navigationView.ItemInvoked -= RecordNavigationInvoked;
        HideRecords(restoreBackdrop: false);
        ViewModel.RuntimeStatus.Stop();
        Loaded -= ShellPage_Loaded;
        ViewModel.WindowManager.Shell.NavigationService.Navigated -=
            HomeNavigationService_Navigated;
        ViewModel.WindowManager.Shell.NavigationService.UnRegisterView();
        ViewModel.WindowManager.Shell.NavigationViewService.UnRegister();
        ViewModel.WindowManager.Shell.TipShow.Owner = null;
        ViewModel.WindowManager.Shell.DialogManager.UnRegisterRoot();
        ViewModel.AppContext.WallpaperService.UnregisterMediaHost(mediaControl);
        Bindings.StopTracking();
    }

    private async void Page_PreviewKeyDown(
        object sender,
        Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e
    )
    {
        if (e.Key != Windows.System.VirtualKey.F12)
            return;

        e.Handled = true;
        await ViewModel.OpenDevShellDialogCommand.ExecuteAsync(e);
    }
}
