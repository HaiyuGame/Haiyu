using Haiyu.Common.Contracts;
using Haiyu.ViewModel.GameViewModels;

namespace Haiyu.Pages.GamePages;

public sealed partial class WavesCloudGamePage : Page, IPage
{
    private IServiceScope? _vmScope;

    public WavesCloudGamePage()
    {
        InitializeComponent();
        (_vmScope, this.ViewModel) = Instance.CreateScopedService<WavesCloudGameViewModel>();
    }

    public Type PageType => typeof(WavesCloudGamePage);

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        try
        {
            this.Bindings.StopTracking();
            this.ViewModel?.Dispose();
        }
        finally
        {
            this.ViewModel = null;
            _vmScope?.Dispose();
            _vmScope = null;
            base.OnNavigatedFrom(e);
        }
    }

    public WavesCloudGameViewModel? ViewModel { get; set; }
}
