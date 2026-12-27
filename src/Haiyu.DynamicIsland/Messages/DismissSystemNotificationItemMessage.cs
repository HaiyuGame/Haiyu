using Haiyu.DynamicIsland.Models.Notification;

namespace Haiyu.DynamicIsland.Messages;

/// <summary>
/// 关闭单条灵动岛应用消息通知的弱引用消息。
/// </summary>
public sealed record DismissSystemNotificationItemMessage(SystemNotificationItem Item);
