using Haiyu.Common.Contracts;

namespace Haiyu.Pages;

public sealed partial class ToolkitPage : Page, IPage
{
    private IServiceScope? _vmScope;

    public ToolkitPage()
    {
        InitializeComponent();
        (_vmScope, this.ViewModel) = Instance.CreateScopedService<ToolkitViewModel>();
    }

    public Type PageType => typeof(ToolkitPage);

    public ToolkitViewModel? ViewModel { get; private set; }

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
