using Waves.Core.Models.Enums;

namespace Waves.Core.Models.Messanger;

/// <summary>
/// 游戏页面向灵动岛同步当前区服上下文与活跃状态的消息。
/// </summary>
public sealed record GamePageServerContextChangedMessage(
    bool IsActive,
    GameType? GameType = null,
    IReadOnlyList<ServerDisplay>? Servers = null,
    ServerDisplay? CurrentServer = null
);
