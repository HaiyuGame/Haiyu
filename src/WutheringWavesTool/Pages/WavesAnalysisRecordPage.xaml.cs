namespace Haiyu.Pages;

public sealed partial class WavesAnalysisRecordPage : Page, IDisposable
{
    public WavesAnalysisRecordViewModel ViewModel { get; }

    public WavesAnalysisRecordPage(WavesAnalysisRecordViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e) =>
        ViewModel.LoadedCommand.Execute(null);

    public void Dispose() => Bindings.StopTracking();
}
