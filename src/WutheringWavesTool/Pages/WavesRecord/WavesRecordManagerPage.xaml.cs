using Haiyu.ViewModel.WavesRecordManagerVM;

namespace Haiyu.Pages.WavesRecord;

public sealed partial class WavesRecordManagerPage : Page, IDisposable
{
    public WavesRecordManagerViewModel ViewModel { get; }

    public WavesRecordManagerPage(WavesRecordManagerViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e) =>
        ViewModel.LoadedCommand.Execute(null);

    public void Dispose() => Bindings.StopTracking();
}
