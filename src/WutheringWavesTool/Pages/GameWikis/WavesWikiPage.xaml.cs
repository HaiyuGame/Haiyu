using Haiyu.Common.Contracts;
using Haiyu.ViewModel.WikiViewModels;

namespace Haiyu.Pages.GameWikis;

public sealed partial class WavesWikiPage : Page, IPage,IDisposable
{
    private IServiceScope? _vmScope;

    public WavesWikiPage()
    {
        InitializeComponent();
        (_vmScope, this.ViewModel) = Instance.CreateScopedService<WavesWikiViewModel>();
    }
    public WavesWikiViewModel? ViewModel { get; private set; }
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

    public void Dispose()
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
        }
    }

    public Type PageType => typeof(WavesWikiPage);
}