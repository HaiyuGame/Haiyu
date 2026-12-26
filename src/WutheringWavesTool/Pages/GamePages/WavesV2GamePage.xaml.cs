using Haiyu.Common.Contracts;
using Haiyu.ViewModel.GameViewModels.GameContexts;

namespace Haiyu.Pages.GamePages;

public sealed partial class WavesV2GamePage : Page, IPage
{
    private IServiceScope? _vmScope;

    public WavesV2GamePage()
    {
        InitializeComponent();
        (_vmScope, ViewModel) = Instance.CreateScopedService<WavesV2GameContextViewModel>();
    }

    public WavesV2GameContextViewModel? ViewModel { get; set; }

    public Type PageType => typeof(WavesV2GamePage);

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        try
        {
            filpViewAutoPlay.IsPlay = false;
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

    protected override void OnNavigatedTo(NavigationEventArgs e) { }

    private void Button_Click(object sender, RoutedEventArgs e)
    {
        switcher.Switch();
        if (switcher.CurrentIndex == 1)
        {
            filpViewAutoPlay.IsPlay = true;
        }
        else
        {
            filpViewAutoPlay.IsPlay = false;
        }
    }
}
