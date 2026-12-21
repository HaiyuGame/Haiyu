namespace Haiyu.Controls;

public sealed partial class RuntimeStatusPanel : UserControl
{
    public RuntimeStatusViewModel ViewModel { get; set; } = null!;

    public RuntimeStatusPanel()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.Start();
        Unloaded += (_, _) => ViewModel.Stop();
    }
}
