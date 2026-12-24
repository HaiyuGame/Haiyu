namespace Haiyu.Controls;

public sealed partial class OverlayLayerHeaderControl : UserControl
{
    public OverlayLayerHeaderControl() => InitializeComponent();

    public IOverlayLayer? OverlayLayer
    {
        get => (IOverlayLayer?)GetValue(OverlayLayerProperty);
        set => SetValue(OverlayLayerProperty, value);
    }

    public static readonly DependencyProperty OverlayLayerProperty =
        DependencyProperty.Register(nameof(OverlayLayer), typeof(IOverlayLayer),
            typeof(OverlayLayerHeaderControl), new PropertyMetadata(null));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string),
            typeof(OverlayLayerHeaderControl), new PropertyMetadata(string.Empty));

    private void BackButton_Loaded(object sender, RoutedEventArgs e) =>
        BackButton.Focus(FocusState.Programmatic);

    private void Back_Click(object sender, RoutedEventArgs e) => OverlayLayer?.Back();
}
