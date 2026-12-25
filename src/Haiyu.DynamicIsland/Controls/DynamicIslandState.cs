namespace Haiyu.DynamicIsland.Controls;

/// <summary>
/// <see cref="DynamicIslandControl"/> 的显示状态枚举。
/// </summary>
public enum DynamicIslandState
{
    /// <summary>无活跃内容：灵动岛隐藏且不占用交互区域（若存在预载胶囊则显示待机圆点）。</summary>
    Hidden = 0,

    /// <summary>悬浮于标题栏中央的紧凑胶囊态。</summary>
    Compact = 1,

    /// <summary>展示主要控制与详情信息的展开态。</summary>
    Expanded = 2,

    /// <summary>展示二级列表或详细日志的拓展态。</summary>
    Extended = 3,
}
