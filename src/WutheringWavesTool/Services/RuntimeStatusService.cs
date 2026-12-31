using Haiyu.ServiceHost;

namespace Haiyu.Services;

public sealed partial class RuntimeStatusService(RpcService rpc, ABIRuntimeService abi)
    : IRuntimeStatusService
{
    public async Task<RuntimeStatusSnapshot> GetSnapshotAsync(CancellationToken token)
    {
        bool abiRunning = await abi.QueryIsRunningAsync(token).ConfigureAwait(false);
        return await Task.Run(() => new RuntimeStatusSnapshot(
            rpc.IsListening ? rpc.Port : null,
            abiRunning,
            Environment.WorkingSet,
            GC.GetTotalMemory(forceFullCollection: false),
            GetDefaultHeapBytes()
        ), token).ConfigureAwait(false);
    }

    public Task CollectAsync() => Task.Run(GC.Collect);

    private static long? GetDefaultHeapBytes()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
            return null;

        var summary = new HeapSummaryInfo { Size = (uint)Unsafe.SizeOf<HeapSummaryInfo>() };
        return HeapSummary(GetProcessHeap(), 0, ref summary) ? (long)summary.Allocated : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HeapSummaryInfo
    {
        public uint Size;
        public nuint Allocated;
        public nuint Committed;
        public nuint Reserved;
        public nuint MaxReserve;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetProcessHeap();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool HeapSummary(nint heap, uint flags, ref HeapSummaryInfo summary);
}
