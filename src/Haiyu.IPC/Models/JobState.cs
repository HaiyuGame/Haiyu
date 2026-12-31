using Haiyu.IPC.Enums;
using MemoryPack;

namespace Haiyu.IPC.Models;

[MemoryPackable]
public sealed partial record JobState(
    string Context,
    Guid JobId,
    JobPhase Phase,
    long Bytes,
    long Total
);
