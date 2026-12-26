namespace Haiyu.DynamicIsland.Models;

/// <summary>
/// 状态胶囊示例日志条目模型。
/// </summary>
public sealed class StatusLogEntry
{
    public required string Time { get; init; }
    public required string Step { get; init; }
    public required string Detail { get; init; }
}
