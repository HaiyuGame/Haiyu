namespace Haiyu.Pages;

public sealed partial class OOBEPage : Page, IDisposable
{
    private bool _disposed;
    private IServiceScope? _vmScope;

    public OOBEPage()
    {
        InitializeComponent();
        (_vmScope, this.ViewModel) = Instance.CreateScopedService<OOBEViewModel>();
        this.ViewModel.NavigationService.RegisterView(this.frame);
    }

    public OOBEViewModel ViewModel { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ViewModel.NavigationService.UnRegisterView();
        Bindings.StopTracking();
        ViewModel.Dispose();
        _vmScope?.Dispose();
        _vmScope = null;
    }
}
