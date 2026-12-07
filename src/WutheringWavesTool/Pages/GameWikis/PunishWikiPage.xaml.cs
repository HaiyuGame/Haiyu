using Haiyu.Common.Contracts;
using Haiyu.ViewModel.WikiViewModels;


namespace Haiyu.Pages.GameWikis;

public sealed partial class PunishWikiPage : Page, IPage, IDisposable
{
    private IServiceScope? _vmScope;

    public PunishWikiPage()
    {
        InitializeComponent();
        (_vmScope, this.ViewModel) = Instance.CreateScopedService<PunishWikiViewModel>();
    }
    public PunishWikiViewModel? ViewModel { get; private set; }
    public Type PageType => typeof(PunishWikiPage);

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
}
