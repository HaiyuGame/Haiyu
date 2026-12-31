using MemoryPack;

namespace Haiyu.IPC.Models;

[MemoryPackable]
public sealed partial record ScheduledTaskState(
    string Id,
    string Header,
    string Description,
    string SettingName,
    bool Running,
    bool Busy,
    Guid OperationId,
    string? Error
);
