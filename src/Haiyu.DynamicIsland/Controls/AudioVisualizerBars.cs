using Haiyu.DynamicIsland.Helpers;

namespace Haiyu.DynamicIsland.Controls;

/// <summary>
/// 基于 Microsoft.UI.Composition Scale.Y 关键帧动画的轻量级 GPU 竖向音柱组件。
/// 纯 UI 控件，不耦合任何音频或媒体播放逻辑。
/// </summary>
public partial class AudioVisualizerBars : Control
{
    private readonly List<Border> _bars = new();
    private StackPanel? _container;
    private bool _isLoaded;

    public int BarCount
    {
        get => (int)GetValue(BarCountProperty);
        set => SetValue(BarCountProperty, value);
    }

    public static readonly DependencyProperty BarCountProperty =
        DependencyProperty.Register(
            nameof(BarCount),
            typeof(int),
            typeof(AudioVisualizerBars),
            new PropertyMetadata(4, OnLayoutPropertyChanged)
        );

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.Register(
            nameof(IsActive),
            typeof(bool),
            typeof(AudioVisualizerBars),
            new PropertyMetadata(false, OnActiveChanged)
        );

    public Brush? BarBrush
    {
        get => (Brush?)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    public static readonly DependencyProperty BarBrushProperty =
        DependencyProperty.Register(
            nameof(BarBrush),
            typeof(Brush),
            typeof(AudioVisualizerBars),
            new PropertyMetadata(null, OnBrushChanged)
        );

    public double BarWidth
    {
        get => (double)GetValue(BarWidthProperty);
        set => SetValue(BarWidthProperty, value);
    }

    public static readonly DependencyProperty BarWidthProperty =
        DependencyProperty.Register(
            nameof(BarWidth),
            typeof(double),
            typeof(AudioVisualizerBars),
            new PropertyMetadata(3.0, OnLayoutPropertyChanged)
        );

    public double BarSpacing
    {
        get => (double)GetValue(BarSpacingProperty);
        set => SetValue(BarSpacingProperty, value);
    }

    public static readonly DependencyProperty BarSpacingProperty =
        DependencyProperty.Register(
            nameof(BarSpacing),
            typeof(double),
            typeof(AudioVisualizerBars),
            new PropertyMetadata(2.5, OnLayoutPropertyChanged)
        );

    public AudioVisualizerBars()
    {
        DefaultStyleKey = typeof(AudioVisualizerBars);
        IsTabStop = false;
        IsHitTestVisible = false;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        ActualThemeChanged += (_, _) => ApplyBrush();
        SizeChanged += (_, _) => UpdateBarHeights();
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _container = GetTemplateChild("PART_BarsHost") as StackPanel;
        RebuildBars();
    }

    private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AudioVisualizerBars control)
        {
            control.RebuildBars();
        }
    }

    private static void OnActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AudioVisualizerBars control)
        {
            control.UpdateAnimations();
        }
    }

    private static void OnBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AudioVisualizerBars control)
        {
            control.ApplyBrush();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        UpdateBarHeights();
        UpdateAnimations();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = false;
        StopAnimations();
    }

    private void RebuildBars()
    {
        if (_container is null)
        {
            return;
        }

        StopAnimations();
        _container.Children.Clear();
        _bars.Clear();

        int count = Math.Clamp(BarCount, 1, 12);
        double width = Math.Max(1.0, BarWidth);
        _container.Spacing = Math.Max(0.0, BarSpacing);

        double barHeight = GetResolvedBarHeight();
        var brush = ResolveBrush();

        for (int i = 0; i < count; i++)
        {
            var bar = new Border
            {
                Width = width,
                Height = barHeight,
                CornerRadius = new CornerRadius(width * 0.5),
                Background = brush,
                VerticalAlignment = VerticalAlignment.Center,
            };

            _bars.Add(bar);
            _container.Children.Add(bar);
        }

        if (_isLoaded)
        {
            UpdateAnimations();
        }
    }

    private void UpdateBarHeights()
    {
        double barHeight = GetResolvedBarHeight();
        for (int i = 0; i < _bars.Count; i++)
        {
            _bars[i].Height = barHeight;
            var visual = ElementCompositionPreview.GetElementVisual(_bars[i]);
            visual.CenterPoint = new Vector3((float)(_bars[i].Width * 0.5), (float)(barHeight * 0.5), 0f);
        }
    }

    private void ApplyBrush()
    {
        var brush = ResolveBrush();
        for (int i = 0; i < _bars.Count; i++)
        {
            _bars[i].Background = brush;
        }
    }

    private Brush ResolveBrush()
    {
        if (BarBrush is not null)
        {
            return BarBrush;
        }

        if (Foreground is not null)
        {
            return Foreground;
        }

        return DynamicIslandBrushCache.Get(Colors.White);
    }

    private double GetResolvedBarHeight()
    {
        if (!double.IsNaN(Height) && Height > 0.0)
        {
            return Height;
        }

        return ActualHeight > 0.0 ? ActualHeight : 14.0;
    }

    private void UpdateAnimations()
    {
        if (!_isLoaded || _bars.Count == 0)
        {
            return;
        }

        float[][] profiles =
        [
            [0.35f, 0.95f, 0.45f, 0.80f, 0.35f],
            [0.55f, 0.35f, 1.00f, 0.50f, 0.55f],
            [0.85f, 0.40f, 0.72f, 0.96f, 0.85f],
            [0.42f, 0.82f, 0.32f, 0.65f, 0.42f],
        ];
        int[] durationsMs = [780, 620, 900, 710];

        double barHeight = GetResolvedBarHeight();

        for (int i = 0; i < _bars.Count; i++)
        {
            var bar = _bars[i];
            var visual = ElementCompositionPreview.GetElementVisual(bar);
            var compositor = visual.Compositor;
            visual.CenterPoint = new Vector3((float)(bar.Width * 0.5), (float)(barHeight * 0.5), 0f);
            visual.StopAnimation("Scale");

            if (!IsActive)
            {
                using var restAnim = compositor.CreateVector3KeyFrameAnimation();
                restAnim.Duration = TimeSpan.FromMilliseconds(220);
                restAnim.InsertKeyFrame(1f, new Vector3(1f, 0.28f, 1f));
                visual.StartAnimation("Scale", restAnim);
                continue;
            }

            float[] profile = profiles[i % profiles.Length];
            using var anim = compositor.CreateVector3KeyFrameAnimation();
            anim.Duration = TimeSpan.FromMilliseconds(durationsMs[i % durationsMs.Length] + (i * 37 % 140));
            anim.IterationBehavior = AnimationIterationBehavior.Forever;

            using var easing = compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.45f, 0.0f),
                new Vector2(0.55f, 1.0f)
            );

            for (int k = 0; k < profile.Length; k++)
            {
                float progress = k / (float)(profile.Length - 1);
                anim.InsertKeyFrame(progress, new Vector3(1f, profile[k], 1f), easing);
            }

            visual.StartAnimation("Scale", anim);
        }
    }

    private void StopAnimations()
    {
        for (int i = 0; i < _bars.Count; i++)
        {
            var visual = ElementCompositionPreview.GetElementVisual(_bars[i]);
            visual.StopAnimation("Scale");
        }
    }
}
