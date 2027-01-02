using Haiyu.ServiceHost;
using Waves.Core.GameContext;

namespace Haiyu.Services;

public sealed partial class RuntimeStatusService(RpcService rpc, ABIRuntimeService abi)
    : IRuntimeStatusService
{
    public async Task<RuntimeStatusSnapshot> GetSnapshotAsync(CancellationToken token)
    {
        DesktopHealthSnapshot? health = null;
        try
        {
            using var queryCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            queryCts.CancelAfter(TimeSpan.FromMilliseconds(1500));
            health = await DesktopPages.GetHealthAsync(queryCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or InvalidOperationException)
        {
        }

        bool abiRunning = health?.IsAbiRunning ?? await abi.QueryIsRunningAsync(token).ConfigureAwait(false);
        return await Task.Run(() => new RuntimeStatusSnapshot(
            rpc.IsListening ? rpc.Port : null,
            abiRunning,
            Environment.WorkingSet,
            GC.GetTotalMemory(forceFullCollection: false),
            GetDefaultHeapBytes(),
            health
        ), token).ConfigureAwait(false);
    }

    public async Task CollectAsync()
    {
        await Task.Run(GC.Collect).ConfigureAwait(false);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await DesktopPages.CollectDesktopGcAsync(timeout.Token).ConfigureAwait(false);
        }
        catch
        {
        }
    }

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
