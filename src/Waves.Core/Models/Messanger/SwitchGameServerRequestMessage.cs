using Waves.Core.Models.Enums;

namespace Waves.Core.Models.Messanger;

/// <summary>
/// 灵动岛或外部组件向当前活跃游戏页面请求切换区服的消息。
/// </summary>
public sealed record SwitchGameServerRequestMessage(
    GameType GameType,
    ServerDisplay Server
);
