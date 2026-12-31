using Haiyu.Common.Contracts;

namespace Haiyu.Pages.Dialogs
{
    public sealed partial class QRLoginDialog : ContentDialog, IDialog
    {
        public QRLoginDialog(
        QrLoginViewModel viewModel,
        IThemeService themeService
    )
    {
        InitializeComponent();
        ViewModel = viewModel;
        RequestedTheme = themeService.CurrentTheme;
    }

        public QrLoginViewModel? ViewModel { get; }
    }
}
