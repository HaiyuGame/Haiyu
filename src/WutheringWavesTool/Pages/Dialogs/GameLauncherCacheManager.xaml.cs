using Haiyu.Common.Contracts;

namespace Haiyu.Pages.Dialogs
{
    public sealed partial class GameLauncherCacheManager : ContentDialog, IDialog
    {
        public GameLauncherCacheManager(
        GameLauncherCacheViewModel viewModel,
        IThemeService themeService
    )
    {
        InitializeComponent();
        ViewModel = viewModel;

        RequestedTheme = themeService.CurrentTheme;
    }

        public GameLauncherCacheViewModel ViewModel { get; }
    }
}
