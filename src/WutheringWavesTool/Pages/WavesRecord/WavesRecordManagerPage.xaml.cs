using Haiyu.Common.Contracts;
using Haiyu.ViewModel.WavesRecordManagerVM;

namespace Haiyu.Pages.WavesRecord;

public sealed partial class WavesRecordManagerPage : Page, IWindowInitializable
{
    public WavesRecordManagerPage(WavesRecordManagerViewModel viewModel)
    {
        InitializeComponent();
        this.ViewModel = viewModel;
        this.RequestedTheme = Instance
            .Host.Services.GetRequiredService<IThemeService>()
            .CurrentTheme;
    }

    public WavesRecordManagerViewModel ViewModel { get; private set; }

    public void Dispose()
    {
        this.Bindings.StopTracking();
        this.ViewModel.WinSession.Context.DialogManager.UnRegisterRoot();
        this.ViewModel.WinSession.Context.TipShow.Owner = null;
        this.ViewModel.Dispose();
    }

    public void Initialize() { }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        this.titleBar.Window = this.ViewModel.WinSession.Context.GetWindow();
        this.ViewModel.WinSession.Context.DialogManager.RegisterRoot(this.XamlRoot);
        this.ViewModel.WinSession.Context.TipShow.Owner = this.grid;
    }
}
