namespace Haiyu.Guide.Models;

/// <summary>
/// 单个操作指引步骤的静态描述元数据，不含任何 UI 对象引用。
/// </summary>
public sealed record GuideStepDescriptor
{
    /// <summary>
    /// 步骤在当前流程内的唯一标识。
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// 目标控件在界面中声明的 <c>GuideAnchor.Id</c>；为空时以无聚光灯居中卡片形式展示。
    /// </summary>
    public string? AnchorId { get; init; }

    /// <summary>
    /// 步骤主标题。
    /// </summary>
    public required string Title { get; init; }

    /// <summary>
    /// 步骤详细说明文案。
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// 可选的补充提示或快捷键说明。
    /// </summary>
    public string? Tip { get; init; }

    /// <summary>
    /// Segoe Fluent Icons 图标字形（默认信息图标）。
    /// </summary>
    public string IconGlyph { get; init; } = "\uE946";

    /// <summary>
    /// 卡片期望停靠方位。
    /// </summary>
    public GuidePlacement PreferredPlacement { get; init; } = GuidePlacement.Auto;

    /// <summary>
    /// 聚光灯挖孔四周的外扩留白（DIP）。
    /// </summary>
    public double HighlightPadding { get; init; } = 8.0;

    /// <summary>
    /// 聚光灯挖孔默认圆角半径（DIP）。
    /// </summary>
    public double HighlightCornerRadius { get; init; } = 10.0;

    /// <summary>
    /// 聚光灯挖孔形状。
    /// </summary>
    public GuideHighlightShape Shape { get; init; } = GuideHighlightShape.RoundedRectangle;

    /// <summary>
    /// 预留字段：是否允许直接透传点击高亮目标区域。
    /// </summary>
    public bool AllowTargetInteraction { get; init; }
}
