namespace Haiyu.Guide.Models;

/// <summary>
/// 某次解析锚点元素后得到的实时几何快照。
/// </summary>
public readonly record struct GuideAnchorSnapshot(
    bool IsAvailable,
    Rect Bounds,
    double CornerRadius,
    GuideHighlightShape Shape,
    FrameworkElement? Element
);
