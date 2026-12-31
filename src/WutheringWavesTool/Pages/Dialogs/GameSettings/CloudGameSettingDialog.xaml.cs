using CommunityToolkit.WinUI.Controls;
using Haiyu.Common.Contracts;
using Waves.Core.Contracts.CloudGame;
using Waves.Core.Models.Enums;
using Waves.Core.Services;

namespace Haiyu.Pages.Dialogs;

public sealed partial class CloudGameSettingDialog : ContentDialog,IDialog
{
    public CloudGameSettingDialog(
        CloudGameSettingViewModel viewModel,
        IThemeService themeService
    )
    {
        InitializeComponent();
        ViewModel = viewModel;
        RequestedTheme = themeService.CurrentTheme;
    }

    public CloudGameSettingViewModel ViewModel { get; }
}
