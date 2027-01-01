using MemoryPack;

namespace Haiyu.IPC.Models;

/// <summary>
/// 跨进程系统通知载荷，用于在后台进程与前台 UI 之间传递系统消息数据。
/// </summary>
[MemoryPackable]
public sealed partial record SystemNotificationPayload(
    string? Title,
    string Message,
    int Level,
    double Delay,
    DateTime Time
)
{
    public byte[] ToBytes()
    {
        MemoryPackFormatterProvider.Register<SystemNotificationPayload>();
        return MemoryPackSerializer.Serialize(this);
    }

    public static SystemNotificationPayload? FromBytes(byte[]? data)
    {
        if (data is null or { Length: 0 })
        {
            return null;
        }

        MemoryPackFormatterProvider.Register<SystemNotificationPayload>();
        return MemoryPackSerializer.Deserialize<SystemNotificationPayload>(data);
    }
}
