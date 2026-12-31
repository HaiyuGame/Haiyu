using Haiyu.IPC.Enums;
using MemoryPack;

namespace Haiyu.IPC.Models;

[MemoryPackable]
public sealed partial record LifeReply(Guid RequestId, string? Error, LifeSnapshot State)
{
    [MemoryPackIgnore]
    public bool Accepted => Error is null;
}
