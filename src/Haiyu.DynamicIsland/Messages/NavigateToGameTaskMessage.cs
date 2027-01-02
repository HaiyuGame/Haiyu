using Waves.Core.Models.Enums;

namespace Haiyu.DynamicIsland.Messages;

/// <summary>
/// 从游戏核心任务胶囊跳转至对应游戏页面与区服的弱引用消息。
/// </summary>
public sealed record NavigateToGameTaskMessage(GameType GameType, string ContextKey, bool IsCloud = false);
