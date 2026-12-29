namespace Haiyu.DynamicIsland.Models;

/// <summary>
/// 灵动岛固定四级胶囊优先级枚举（数值越小优先级越高，自动显示与排序严格遵循 1 → 2 → 3 → 4）。
/// </summary>
public enum DynamicIslandPriority
{
    Notification = 1,

    Context = 2,

    Status = 3,

    Media = 4,
}
