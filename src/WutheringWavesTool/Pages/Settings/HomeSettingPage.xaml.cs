using Haiyu.Common.Contracts;

namespace Haiyu.Pages.Settings;

public sealed partial class HomeSettingPage : Page, IPage
{
    public HomeSettingPage() => InitializeComponent();
    public Type PageType => typeof(HomeSettingPage);
    public SettingViewModel ViewModel { get; private set; } = null!;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (SettingViewModel)e.Parameter;
        Bindings.Update();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        Release();
        base.OnNavigatedFrom(e);
    }

    internal void Release()
    {
        Bindings.StopTracking();
        ViewModel = null!;
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string key })
            ViewModel.SettingNavigation.Open(key, ViewModel);
    }
}
