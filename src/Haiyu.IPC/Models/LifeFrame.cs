using MemoryPack;

namespace Haiyu.IPC.Models;

public enum FrameKind : byte { Query, Subscribe, State, Ready, Event, Command, Result, Error, Resync }

// 每条双工流独占一次请求或订阅；关闭流即取消该订阅。
[MemoryPackable]
public sealed partial record LifeFrame(
    FrameKind Kind, string Topic, string Key, byte[]? Data = null,
    Guid HostId = default, long Revision = 0, string? Error = null
);
