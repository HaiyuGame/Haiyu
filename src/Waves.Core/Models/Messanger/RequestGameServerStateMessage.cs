namespace Waves.Core.Models.Messanger;

/// <summary>
/// 灵动岛按需向当前活跃游戏页面拉取区服状态快照的请求消息。
/// </summary>
public sealed record RequestGameServerStateMessage(
    Action<GamePageServerContextChangedMessage> Reply
);
