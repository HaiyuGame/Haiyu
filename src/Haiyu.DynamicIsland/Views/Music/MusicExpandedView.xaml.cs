using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.Models.Music;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.Music;

public sealed partial class MusicExpandedView : UserControl
{
    private readonly PointerEventHandler _seekPointerPressedHandler;
    private readonly PointerEventHandler _seekPointerReleasedHandler;
    private bool _isDraggingSeek;

    public MusicIslandItemViewModel? ViewModel
    {
        get => (MusicIslandItemViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(
            nameof(ViewModel),
            typeof(MusicIslandItemViewModel),
            typeof(MusicExpandedView),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    public MusicExpandedView()
    {
        InitializeComponent();
        _seekPointerPressedHandler = OnSeekPointerPressed;
        _seekPointerReleasedHandler = OnSeekPointerReleased;

        DataContextChanged += (_, args) =>
        {
            if (args.NewValue is MusicIslandItemViewModel vm && !ReferenceEquals(ViewModel, vm))
            {
                ViewModel = vm;
            }
        };
        ActualThemeChanged += (_, _) => Bindings.Update();

        SeekSlider.AddHandler(PointerPressedEvent, _seekPointerPressedHandler, handledEventsToo: true);
        SeekSlider.AddHandler(PointerReleasedEvent, _seekPointerReleasedHandler, handledEventsToo: true);
        SeekSlider.AddHandler(PointerCaptureLostEvent, _seekPointerReleasedHandler, handledEventsToo: true);

        Unloaded += OnUnloaded;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        SeekSlider.RemoveHandler(PointerPressedEvent, _seekPointerPressedHandler);
        SeekSlider.RemoveHandler(PointerReleasedEvent, _seekPointerReleasedHandler);
        SeekSlider.RemoveHandler(PointerCaptureLostEvent, _seekPointerReleasedHandler);
        Bindings.StopTracking();
        ViewModel = null;
    }

    private void OnSeekPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _isDraggingSeek = true;
        ViewModel?.BeginSeek();
    }

    private void OnSeekPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDraggingSeek)
        {
            return;
        }

        _isDraggingSeek = false;
        ViewModel?.CommitSeek(SeekSlider.Value);
    }

    private void SeekSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isDraggingSeek)
        {
            ViewModel?.PreviewSeek(e.NewValue);
        }
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MusicExpandedView view)
        {
            view.Bindings.Update();
        }
    }

    public Color ResolveAccentColor(Color? color) =>
        color ?? Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8);

    public SolidColorBrush CreateAccentBrush(Color? color) =>
        DynamicIslandBrushCache.Get(ResolveAccentColor(color));

    public SolidColorBrush CreateToggleBrush(bool enabled, Color? accent) =>
        enabled
            ? DynamicIslandBrushCache.Get(accent ?? Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8))
            : GetInactiveForegroundBrush();

    public SolidColorBrush CreateLikeBrush(bool liked) =>
        liked
            ? DynamicIslandBrushCache.Get(Color.FromArgb(0xFF, 0xF4, 0x3F, 0x5E))
            : GetInactiveForegroundBrush();

    public ImageSource CreateGameIconSource(MusicSourceId source) =>
        DynamicIslandGameIconCache.Get(source);

    public SolidColorBrush CreateBadgeBackgroundBrush(MusicSourceId _) =>
        DynamicIslandBrushCache.Get(
            ActualTheme == ElementTheme.Light
                ? Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)
                : Color.FromArgb(0xE6, 0x0F, 0x17, 0x2A)
        );

    private SolidColorBrush GetInactiveForegroundBrush()
    {
        bool isLight = ActualTheme == ElementTheme.Light;
        return DynamicIslandBrushCache.Get(
            isLight
                ? Color.FromArgb(0x99, 0x0F, 0x17, 0x2A)
                : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)
        );
    }
}
