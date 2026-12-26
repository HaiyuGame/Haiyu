namespace Haiyu.DynamicIsland.Controls;

/// <summary>
/// 自定义布局面板：按配置的最大边界独立测量子元素自然尺寸，而不受外层动画壳尺寸限制，
/// 避免布局抖动与反馈死循环，并向外部报告当前活跃子元素的自然期望尺寸。
/// </summary>
public partial class UnconstrainedCenterPanel : Panel
{
    private const double SizeChangeThreshold = 0.5;
    private Size _lastReportedSize = Size.Empty;
    private UIElement? _activeElement;

    public double MaxContentWidth
    {
        get => (double)GetValue(MaxContentWidthProperty);
        set => SetValue(MaxContentWidthProperty, value);
    }

    public static readonly DependencyProperty MaxContentWidthProperty =
        DependencyProperty.Register(
            nameof(MaxContentWidth),
            typeof(double),
            typeof(UnconstrainedCenterPanel),
            new PropertyMetadata(520.0, OnBoundsChanged)
        );

    public double MaxContentHeight
    {
        get => (double)GetValue(MaxContentHeightProperty);
        set => SetValue(MaxContentHeightProperty, value);
    }

    public static readonly DependencyProperty MaxContentHeightProperty =
        DependencyProperty.Register(
            nameof(MaxContentHeight),
            typeof(double),
            typeof(UnconstrainedCenterPanel),
            new PropertyMetadata(440.0, OnBoundsChanged)
        );

    /// <summary>
    /// 当前用于驱动 <see cref="MeasuredContentSizeChanged"/> 的活跃子元素。
    /// 退场中的子元素在淡出期间可保持可见，但不会撑大目标尺寸。
    /// </summary>
    public UIElement? ActiveElement
    {
        get => _activeElement;
        set
        {
            if (ReferenceEquals(_activeElement, value))
            {
                return;
            }

            _activeElement = value;
            _lastReportedSize = Size.Empty;
            InvalidateMeasure();
        }
    }

    /// <summary>
    /// 当 <see cref="ActiveElement"/>（未指定时为最大可见子元素）的自然期望尺寸变化超过 0.5 DIP 时触发。
    /// </summary>
    public event Action<Size>? MeasuredContentSizeChanged;

    private static void OnBoundsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is UnconstrainedCenterPanel panel)
        {
            panel.InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var maxBounds = new Size(
            Math.Max(0.0, MaxContentWidth),
            Math.Max(0.0, MaxContentHeight)
        );

        double maxWidth = 0.0;
        double maxHeight = 0.0;
        Size? activeSize = null;

        foreach (UIElement child in Children)
        {
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }

            child.Measure(maxBounds);
            var desired = child.DesiredSize;

            if (ReferenceEquals(child, _activeElement))
            {
                activeSize = desired;
            }

            if (desired.Width > maxWidth) maxWidth = desired.Width;
            if (desired.Height > maxHeight) maxHeight = desired.Height;
        }

        double reportedW = 0.0;
        double reportedH = 0.0;

        if (_activeElement is not null)
        {
            var reported = activeSize ?? new Size(0.0, 0.0);
            reportedW = reported.Width;
            reportedH = reported.Height;
            NotifySizeIfChanged(reported);
        }
        else if (maxWidth > 0.0 || maxHeight > 0.0)
        {
            reportedW = maxWidth;
            reportedH = maxHeight;
            NotifySizeIfChanged(new Size(maxWidth, maxHeight));
        }

        // 返回经 availableSize 钳制后的活跃子元素自然尺寸，
        // 避免在弹簧引擎更新外壳尺寸之前被拉伸为整个窗口大小。
        return new Size(
            double.IsInfinity(availableSize.Width) ? reportedW : Math.Min(reportedW, availableSize.Width),
            double.IsInfinity(availableSize.Height) ? reportedH : Math.Min(reportedH, availableSize.Height)
        );
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (UIElement child in Children)
        {
            if (child.Visibility == Visibility.Collapsed)
            {
                continue;
            }

            var desired = child.DesiredSize;
            double x = Math.Round((finalSize.Width - desired.Width) * 0.5);
            double y = child is FrameworkElement { VerticalAlignment: VerticalAlignment.Center }
                ? Math.Max(0.0, Math.Round((finalSize.Height - desired.Height) * 0.5))
                : 0.0;
            child.Arrange(new Rect(x, y, desired.Width, desired.Height));
        }

        return finalSize;
    }

    private void NotifySizeIfChanged(Size size)
    {
        if (
            _lastReportedSize.IsEmpty
            || Math.Abs(size.Width - _lastReportedSize.Width) > SizeChangeThreshold
            || Math.Abs(size.Height - _lastReportedSize.Height) > SizeChangeThreshold
        )
        {
            _lastReportedSize = size;
            MeasuredContentSizeChanged?.Invoke(size);
        }
    }
}
