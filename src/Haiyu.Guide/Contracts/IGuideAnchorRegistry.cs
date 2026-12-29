using Haiyu.Guide.Models;

namespace Haiyu.Guide.Contracts;

/// <summary>
/// 弱引用锚点注册中心契约，负责将声明式 <c>GuideAnchor.Id</c> 解析为覆盖层坐标系内的实时矩形。
/// </summary>
public interface IGuideAnchorRegistry
{
    /// <summary>
    /// 当任意锚点完成注册或反注册时触发。
    /// </summary>
    event EventHandler? AnchorsChanged;

    /// <summary>
    /// 注册目标控件锚点（内部以弱引用保存）。
    /// </summary>
    void Register(
        string anchorId,
        FrameworkElement element,
        double? paddingOverride = null,
        double? cornerRadiusOverride = null,
        GuideHighlightShape? shapeOverride = null
    );

    /// <summary>
    /// 反注册目标控件锚点。
    /// </summary>
    void Unregister(string anchorId, FrameworkElement element);

    /// <summary>
    /// 尝试解析指定锚点在 <paramref name="coordinateSpace"/> 坐标系下的几何快照。
    /// </summary>
    bool TryResolve(
        string anchorId,
        UIElement coordinateSpace,
        double defaultPadding,
        double defaultCornerRadius,
        GuideHighlightShape defaultShape,
        out GuideAnchorSnapshot snapshot
    );

    /// <summary>
    /// 判断当前视觉树内是否存在有效的同名锚点。
    /// </summary>
    bool HasLiveAnchor(string anchorId, UIElement coordinateSpace);
}
