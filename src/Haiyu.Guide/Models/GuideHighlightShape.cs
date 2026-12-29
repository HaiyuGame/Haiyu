namespace Haiyu.Guide.Models;

/// <summary>
/// 聚光灯挖孔的高亮轮廓形状。
/// </summary>
public enum GuideHighlightShape
{
    /// <summary>
    /// 圆角矩形（默认）。
    /// </summary>
    RoundedRectangle = 0,

    /// <summary>
    /// 胶囊形（圆角半径自动取宽高较小值的一半）。
    /// </summary>
    Pill = 1,

    /// <summary>
    /// 圆形（自动取外接正方形并按半径一半绘制）。
    /// </summary>
    Circle = 2,
}
