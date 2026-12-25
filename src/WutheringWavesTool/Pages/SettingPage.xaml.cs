using Haiyu.Common.Contracts;
using Haiyu.Pages.Settings;
using Haiyu.Plugin.Services;

namespace Haiyu.Pages;

public sealed partial class SettingPage : Page, IPage
{
    private IServiceScope? _vmScope;

    public SettingPage()
    {
        (_vmScope, ViewModel) = Instance.CreateScopedService<SettingViewModel>();
        InitializeComponent();
    }

    public Type PageType => typeof(SettingPage);
    public SettingViewModel? ViewModel { get; private set; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        var vm = ViewModel!;
        vm.SettingNavigation.Navigated += Settings_Navigated;
        vm.SettingNavigation.RegisterView(SettingsFrame);
        vm.SettingNavigation.Open(nameof(HomeSettingPage), vm);
        await vm.LoadedCommand.ExecuteAsync(null);
    }

    private void Settings_Navigated(object sender, NavigationEventArgs e)
    {
        BackButton.IsEnabled = SettingsFrame.CanGoBack;
        SectionTitle.Text = e.SourcePageType == typeof(GeneralSettingPage)
            ? LanguageService.GetString("Display_General")
            : e.SourcePageType == typeof(StorageSettingPage)
                ? LanguageService.GetString("Display_StorageOther")
                : e.SourcePageType == typeof(ProxySettingPage) ? "代理设置" : "";
    }

    private void Back_Click(object sender, RoutedEventArgs e) => ViewModel?.SettingNavigation.GoBack();

    private void Home_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        vm.SettingNavigation.Open(nameof(HomeSettingPage), vm);
        vm.SettingNavigation.ClearHistory();
        BackButton.IsEnabled = false;
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        try
        {
            Bindings.StopTracking();
            if (ViewModel is { } vm)
            {
                // Frame.Content = null does not navigate: release the active child's bindings explicitly.
                switch (SettingsFrame.Content)
                {
                    case GeneralSettingPage page: page.Release(); break;
                    case HomeSettingPage page: page.Release(); break;
                    case StorageSettingPage page: page.Release(); break;
                    case ProxySettingPage page: page.Release(); break;
                }
                vm.SettingNavigation.UnRegisterView();
                vm.SettingNavigation.Navigated -= Settings_Navigated;
                SettingsFrame.Content = null;
                vm.SettingNavigation.Parameter = null;
                vm.Dispose();
            }
        }
        finally
        {
            ViewModel = null;
            _vmScope?.Dispose();
            _vmScope = null;
            base.OnNavigatedFrom(e);
        }
    }
}
