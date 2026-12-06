

using Haiyu.Common.Contracts;

namespace Haiyu.Pages.Dialogs
{
    public sealed partial class KuroGameSettingDialog : ContentDialog, IDialog
    {
        public KuroGameSettingDialog(
        KuroGameSettingViewModel viewModel,
        IThemeService themeService
    )
    {
        InitializeComponent();
        ViewModel = viewModel;
        RequestedTheme = themeService.CurrentTheme;
    }

        public KuroGameSettingViewModel ViewModel { get; }

        public static Visibility SectionVisibility(int selectedIndex, int targetIndex) =>
            (selectedIndex < 0 ? 0 : selectedIndex) == targetIndex
                ? Visibility.Visible
                : Visibility.Collapsed;

        public void SetData(object data)
        {
            if(data is GameSettingDialogConfig config)
            {
                this.ViewModel.SetConfig(config);
            }
        }
    }
}
