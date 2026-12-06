using Haiyu.Common.Contracts;

namespace Haiyu.Pages.Settings;

public sealed partial class StorageSettingPage : Page, IPage
{
    public StorageSettingPage() => InitializeComponent();
    public Type PageType => typeof(StorageSettingPage);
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
}
