using Haiyu.Common.Contracts;
using Haiyu.Models.Dialogs;
using Haiyu.ViewModel.DialogViewModels.WavesRecords;

namespace Haiyu.Pages.Dialogs.WavesRecords;

public sealed partial class MergeRecordDialog : ContentDialog, IDialog
{
    public MergeRecordDialog(MergeRecordViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;

        if (viewModel.Session?.Parameter is WavesRecordMergeRequest request)
        {
            ViewModel.Initialize(request);
        }

        RequestedTheme = Instance.Host.Services.GetRequiredService<IThemeService>().CurrentTheme;
        Closing += (_, args) => args.Cancel = ViewModel.IsBusy;
    }

    public MergeRecordViewModel ViewModel { get; }

    public static Visibility ErrorVisibility(string message) =>
        string.IsNullOrWhiteSpace(message) ? Visibility.Collapsed : Visibility.Visible;

    public static bool IsIdle(bool isBusy) => !isBusy;
}
