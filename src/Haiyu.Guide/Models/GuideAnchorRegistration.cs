namespace Haiyu.Guide.Models;

/// <summary>
/// 锚点注册记录：仅通过 <see cref="WeakReference{T}"/> 持有目标元素，避免任何视觉树内存泄漏。
/// </summary>
public sealed class GuideAnchorRegistration
{
    public GuideAnchorRegistration(
        string anchorId,
        FrameworkElement element,
        double? paddingOverride,
        double? cornerRadiusOverride,
        GuideHighlightShape? shapeOverride
    )
    {
        AnchorId = anchorId;
        ElementRef = new WeakReference<FrameworkElement>(element);
        PaddingOverride = paddingOverride;
        CornerRadiusOverride = cornerRadiusOverride;
        ShapeOverride = shapeOverride;
    }

    /// <summary>
    /// 锚点标识。
    /// </summary>
    public string AnchorId { get; }

    /// <summary>
    /// 目标控件的弱引用。
    /// </summary>
    public WeakReference<FrameworkElement> ElementRef { get; }

    /// <summary>
    /// 控件侧通过附加属性指定的内边距覆盖值。
    /// </summary>
    public double? PaddingOverride { get; set; }

    /// <summary>
    /// 控件侧通过附加属性指定的圆角覆盖值。
    /// </summary>
    public double? CornerRadiusOverride { get; set; }

    /// <summary>
    /// 控件侧通过附加属性指定的形状覆盖值。
    /// </summary>
    public GuideHighlightShape? ShapeOverride { get; set; }
}
