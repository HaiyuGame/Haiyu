using Haiyu.IPC.Enums;
using MemoryPack;

namespace Haiyu.IPC.Models;

[MemoryPackable]
public sealed partial record LifeSnapshot(
    Guid HostId,
    int ProcessId,
    long Revision,
    JobState[] Jobs,
    ScheduledTaskState[] Tasks
);
