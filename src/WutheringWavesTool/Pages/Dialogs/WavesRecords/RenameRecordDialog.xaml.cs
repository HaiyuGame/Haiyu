using Haiyu.Common.Contracts;
using Haiyu.ViewModel.DialogViewModels.WavesRecords;

namespace Haiyu.Pages.Dialogs.WavesRecords;

public sealed partial class RenameRecordDialog : ContentDialog, IDialog
{
    public RenameRecordDialog(RenameRecordViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;

        RequestedTheme = Instance.Host.Services.GetRequiredService<IThemeService>().CurrentTheme;
    }

    public RenameRecordViewModel ViewModel { get; }
}
