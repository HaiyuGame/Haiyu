namespace Haiyu.Services.Contracts;

public readonly record struct RuntimeStatusSnapshot(
    int? RpcPort,
    bool IsAbiRunning,
    long WorkingSetBytes,
    long ManagedHeapBytes,
    long? DefaultHeapBytes
);

public interface IRuntimeStatusService
{
    Task<RuntimeStatusSnapshot> GetSnapshotAsync(CancellationToken token);
    Task CollectAsync();
}
