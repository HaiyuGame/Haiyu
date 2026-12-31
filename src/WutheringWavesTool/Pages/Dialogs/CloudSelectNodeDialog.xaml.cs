using Haiyu.Common.Contracts;
using Waves.Api.Models.CloudGame;
using Waves.Core.Models.CloudGame;

namespace Haiyu.Pages.Dialogs
{
    public sealed partial class CloudSelectNodeDialog : ContentDialog, IDialog
    {
        public CloudSelectNodeDialog(CloudSelectNodeViewModel viewModel, IThemeService themeService)
        {
            InitializeComponent();
            ViewModel = viewModel;
            RequestedTheme = themeService.CurrentTheme;
        }

        public CloudSelectNodeViewModel ViewModel { get; }
    }
}
