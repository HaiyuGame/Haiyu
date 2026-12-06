using Haiyu.Common.Contracts;
using Haiyu.Pages.Settings;

namespace Haiyu.Services.Navigations;

/// <summary>Settings has its own frame and history; it never changes the shell navigation.</summary>
public sealed class SettingNavigation : NavigationServiceBase
{
    public SettingNavigation() : base(new SettingsPageService()) { }

    public bool Open(string key, SettingViewModel viewModel) =>
        NavigationTo(key, viewModel, new DrillInNavigationTransitionInfo());

    private sealed class SettingsPageService : IPageService
    {
        private readonly Dictionary<string, Type> _pages = new()
        {
            [nameof(GeneralSettingPage)] = typeof(GeneralSettingPage),
            [nameof(HomeSettingPage)] = typeof(HomeSettingPage),
            [nameof(StorageSettingPage)] = typeof(StorageSettingPage),
            [nameof(ProxySettingPage)] = typeof(ProxySettingPage),
        };

        public Type GetPage(string key) => _pages.GetValueOrDefault(key)!;

        public void RegisterView<TView, TViewModel>()
            where TView : Page, IPage
            where TViewModel : ObservableObject => _pages.Add(typeof(TViewModel).FullName!, typeof(TView));
    }
}
