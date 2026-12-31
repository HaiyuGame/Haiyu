using Haiyu.IPC.Enums;
using MemoryPack;

namespace Haiyu.IPC.Models;

[MemoryPackable]
internal sealed partial record Request(
    Guid Id,
    LifeAction Action,
    string? Context,
    Guid JobId,
    string? File,
    string? Md5,
    string? TaskId = null
);
