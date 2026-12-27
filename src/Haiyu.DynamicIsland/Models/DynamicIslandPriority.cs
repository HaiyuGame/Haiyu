namespace Haiyu.DynamicIsland.Models;

/// <summary>
/// 灵动岛固定四级胶囊优先级枚举（数值越小优先级越高，自动显示与排序严格遵循 1 → 2 → 3 → 4）。
/// </summary>
public enum DynamicIslandPriority
{
    /// <summary>
    /// 1 级（最高）：应用/系统通知，始终自动优先抢占显示。
    /// </summary>
    Notification = 1,

    /// <summary>
    /// 2 级（高）：当前页面上下文快捷操作（如区服选择）。
    /// </summary>
    Context = 2,

    /// <summary>
    /// 3 级（中）：后台任务与状态进度（如校验、下载）。
    /// </summary>
    Status = 3,

    /// <summary>
    /// 4 级（低）：常驻背景媒体（如音乐播放）。
    /// </summary>
    Media = 4,
}
