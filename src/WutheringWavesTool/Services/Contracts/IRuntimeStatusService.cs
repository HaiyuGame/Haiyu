using Waves.Core.GameContext;

namespace Haiyu.Services.Contracts;

public readonly record struct RuntimeStatusSnapshot(
    int? RpcPort,
    bool IsAbiRunning,
    long WorkingSetBytes,
    long ManagedHeapBytes,
    long? DefaultHeapBytes,
    DesktopHealthSnapshot? DesktopHealth
);

public interface IRuntimeStatusService
{
    Task<RuntimeStatusSnapshot> GetSnapshotAsync(CancellationToken token);
    Task CollectAsync();
}
