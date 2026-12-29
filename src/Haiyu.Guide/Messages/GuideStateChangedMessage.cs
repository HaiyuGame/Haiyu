namespace Haiyu.Guide.Messages;

/// <summary>
/// 当操作指引打开、关闭或切换步骤时通过 <see cref="WeakReferenceMessenger"/> 广播的轻量通知消息。
/// </summary>
public sealed record GuideStateChangedMessage(bool IsOpen, string? FlowId, int StepIndex);
