namespace Haiyu.Guide.Models;

/// <summary>
/// 指引浮窗卡片相对于聚光灯目标区域的期望停靠方位。
/// </summary>
public enum GuidePlacement
{
    /// <summary>
    /// 自动挑选完全落入安全视口且不遮挡目标的方位。
    /// </summary>
    Auto = 0,

    /// <summary>
    /// 目标上方。
    /// </summary>
    Top = 1,

    /// <summary>
    /// 目标下方。
    /// </summary>
    Bottom = 2,

    /// <summary>
    /// 目标左侧。
    /// </summary>
    Left = 3,

    /// <summary>
    /// 目标右侧。
    /// </summary>
    Right = 4,

    /// <summary>
    /// 窗口视觉正中央（常用于无锚点步骤或降级模式）。
    /// </summary>
    Center = 5,
}
