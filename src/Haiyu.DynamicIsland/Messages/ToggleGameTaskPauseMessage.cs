namespace Haiyu.DynamicIsland.Messages;

/// <summary>
/// 从游戏核心任务胶囊发起暂停/继续操作的弱引用消息。
/// </summary>
public sealed record ToggleGameTaskPauseMessage(string ContextKey, bool ShouldPause);
