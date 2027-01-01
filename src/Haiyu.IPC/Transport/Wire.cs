using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Haiyu.IPC.Models;
using MemoryPack;

namespace Haiyu.IPC.Transport;

internal static class Wire
{
    static Wire()
    {
        // 原生编译时显式引用源生成的格式化器，避免依赖反射发现协议类型。
        MemoryPackFormatterProvider.Register<LifeFrame>();
        MemoryPackFormatterProvider.Register<Request>();
        MemoryPackFormatterProvider.Register<JobState>();
        MemoryPackFormatterProvider.Register<ScheduledTaskState>();
        MemoryPackFormatterProvider.Register<LifeSnapshot>();
        MemoryPackFormatterProvider.Register<LifeReply>();
        MemoryPackFormatterProvider.Register<SystemNotificationPayload>();
    }

    internal static string Name(string instance, bool events)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instance);
        if (instance.Length > 48 || instance.Any(c => !char.IsAsciiLetterOrDigit(c)))
            throw new ArgumentException("Invalid pipe instance", nameof(instance));
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        return $"Haiyu.Life.v2.{process.SessionId}.{instance}.{(events ? "Events" : "Commands")}";
    }

    const int Maximum = 128 * 1024;

    internal static async Task Send<T>(Stream stream, T value, CancellationToken token)
    {
        byte[] body = MemoryPackSerializer.Serialize(value);
        if (body.Length is < 1 or > Maximum)
            throw new InvalidDataException("Invalid frame size.");
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, body.Length);
        await stream.WriteAsync(header, token).ConfigureAwait(false);
        await stream.WriteAsync(body, token).ConfigureAwait(false);
    }

    internal static async Task<T> Receive<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] T
    >(Stream stream, CancellationToken token)
        where T : class
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 1 or > Maximum)
            throw new InvalidDataException("Invalid frame size.");
        byte[] body = new byte[length];
        await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
        return MemoryPackSerializer.Deserialize<T>(body)
            ?? throw new InvalidDataException("Missing payload.");
    }
}
