using Haiyu.Common.Contracts;
using Haiyu.Models.Settings;

namespace Haiyu.Pages.Settings;

public sealed partial class ProxySettingPage : Page, IPage
{
    public ProxySettingPage() => InitializeComponent();
    public Type PageType => typeof(ProxySettingPage);
    public SettingViewModel ViewModel { get; private set; } = null!;

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel = (SettingViewModel)e.Parameter;
        Bindings.Update();
        if (!ViewModel.ProxySettingsLoaded && !ViewModel.ProxySettingsBusy)
            await ViewModel.LoadProxySettingsCommand.ExecuteAsync(null);
    }

    private async void TestProxy_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ProxySettingItem item } && ViewModel is not null)
        {
            await ViewModel.TestProxyItemAsync(item);
        }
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
}
