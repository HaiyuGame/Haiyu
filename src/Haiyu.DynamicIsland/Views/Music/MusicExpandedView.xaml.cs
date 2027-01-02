using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.Models.Music;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Views.Music;

public sealed partial class MusicExpandedView : UserControl
{
    private readonly PointerEventHandler _seekPointerPressedHandler;
    private readonly PointerEventHandler _seekPointerReleasedHandler;
    private bool _isDraggingSeek;
    private Color _cachedVolumeAuraColor;
    private bool _cachedVolumeAuraIsLight;
    private RadialGradientBrush? _cachedVolumeAuraBrush;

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
        VolumeFlyout?.Hide();
        SleepTimerFlyout?.Hide();
        SeekSlider.RemoveHandler(PointerPressedEvent, _seekPointerPressedHandler);
        SeekSlider.RemoveHandler(PointerReleasedEvent, _seekPointerReleasedHandler);
        SeekSlider.RemoveHandler(PointerCaptureLostEvent, _seekPointerReleasedHandler);
        Bindings.StopTracking();
        ViewModel = null;
    }

    private void VolumeControl_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (e.Handled || ViewModel is null)
        {
            return;
        }

        var properties = e.GetCurrentPoint(sender as UIElement).Properties;
        if (properties.IsHorizontalMouseWheel)
        {
            return;
        }

        int delta = properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        ViewModel.AdjustVolumeByWheel(delta);
        e.Handled = true;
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

    public Brush CreateVolumeAuraBrush(Color? color)
    {
        Color accent = ResolveAccentColor(color);
        bool isLight = ActualTheme == ElementTheme.Light;

        if (_cachedVolumeAuraBrush is not null
            && _cachedVolumeAuraColor == accent
            && _cachedVolumeAuraIsLight == isLight)
        {
            return _cachedVolumeAuraBrush;
        }

        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.0),
            GradientOrigin = new Point(0.5, 0.0),
            RadiusX = 0.85,
            RadiusY = 1.15,
        };
        brush.GradientStops.Add(
            new GradientStop
            {
                Offset = 0.0,
                Color = Color.FromArgb((byte)(isLight ? 0x1C : 0x2C), accent.R, accent.G, accent.B),
            }
        );
        brush.GradientStops.Add(
            new GradientStop
            {
                Offset = 0.55,
                Color = Color.FromArgb((byte)(isLight ? 0x08 : 0x0D), accent.R, accent.G, accent.B),
            }
        );
        brush.GradientStops.Add(
            new GradientStop
            {
                Offset = 1.0,
                Color = Color.FromArgb(0x00, accent.R, accent.G, accent.B),
            }
        );

        _cachedVolumeAuraColor = accent;
        _cachedVolumeAuraIsLight = isLight;
        _cachedVolumeAuraBrush = brush;
        return brush;
    }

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
