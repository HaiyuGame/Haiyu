using Waves.Core.Helpers;
using Waves.Core.Services;

namespace Haiyu.ViewModel;

public sealed partial class RuntimeStatusViewModel(
    IRuntimeStatusService service,
    [FromKeyedServices("AppLog")] LoggerService logger
) : ObservableObject
{
    private CancellationTokenSource? _monitor;
    private const string Running = "Running";
    private const string Stopped = "Stopping";

    [ObservableProperty]
    public partial bool IsRpcRunning { get; set; }

    [ObservableProperty]
    public partial bool IsAbiRunning { get; set; }

    [ObservableProperty]
    public partial bool IsDesktopLifeRunning { get; set; }

    [ObservableProperty]
    public partial string RpcStatus { get; set; } = "—";

    [ObservableProperty]
    public partial string AbiStatus { get; set; } = "—";

    [ObservableProperty]
    public partial string DesktopLifeStatus { get; set; } = "—";

    [ObservableProperty]
    public partial string DesktopActivitySummary { get; set; } = "—";

    [ObservableProperty]
    public partial string WorkingSet { get; set; } = "—";

    [ObservableProperty]
    public partial string ManagedHeap { get; set; } = "—";

    [ObservableProperty]
    public partial string NativeHeap { get; set; } = "—";

    [ObservableProperty]
    public partial string DesktopWorkingSet { get; set; } = "—";

    [ObservableProperty]
    public partial string DesktopManagedHeap { get; set; } = "—";

    [ObservableProperty]
    public partial string CollectionStatus { get; set; } = "";

    public void Start()
    {
        Stop();
        _monitor = new CancellationTokenSource();
        _ = MonitorAsync(_monitor.Token);
    }

    public void Stop()
    {
        _monitor?.Cancel();
        _monitor?.Dispose();
        _monitor = null;
    }

    private async Task MonitorAsync(CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            do
            {
                var snapshot = await service.GetSnapshotAsync(token);
                token.ThrowIfCancellationRequested();
                IsRpcRunning = snapshot.RpcPort.HasValue;
                IsAbiRunning = snapshot.IsAbiRunning;
                RpcStatus = snapshot.RpcPort is int port ? $"{Running} · {port}" : Stopped;
                AbiStatus = IsAbiRunning ? Running : Stopped;
                WorkingSet = FormatSize(snapshot.WorkingSetBytes);
                ManagedHeap = FormatSize(snapshot.ManagedHeapBytes);
                NativeHeap = snapshot.DefaultHeapBytes is long bytes ? FormatSize(bytes) : "—";
                if (snapshot.DesktopHealth is { } health)
                {
                    IsDesktopLifeRunning = true;
                    DesktopLifeStatus =
                        $"PID {health.ProcessId} · {DesktopTrayFormatter.FormatUptime(TimeSpan.FromSeconds(health.UptimeSeconds))}";
                    DesktopWorkingSet = FormatSize(health.WorkingSetBytes);
                    DesktopManagedHeap = FormatSize(health.ManagedHeapBytes);
                    bool idle =
                        health.RunningGameCount == 0
                        && health.ActiveTransferCount == 0
                        && health.ActiveTaskCount == 0
                        && !health.IsCloudQueueing;
                    DesktopActivitySummary = idle
                        ? "空闲待命"
                        : health.IsCloudQueueing
                            ? $"游戏中 {health.RunningGameCount} · 传输 {health.ActiveTransferCount} · 任务 {health.ActiveTaskCount} · 云排队中"
                            : $"游戏中 {health.RunningGameCount} · 传输 {health.ActiveTransferCount} · 任务 {health.ActiveTaskCount}";
                }
                else
                {
                    IsDesktopLifeRunning = false;
                    DesktopLifeStatus = "Offline";
                    DesktopActivitySummary = "未连接";
                    DesktopWorkingSet = "—";
                    DesktopManagedHeap = "—";
                }
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.WriteError(ex.ToString());
            if (token.IsCancellationRequested)
                return;

            IsRpcRunning = IsAbiRunning = IsDesktopLifeRunning = false;
            RpcStatus = AbiStatus = DesktopLifeStatus = DesktopActivitySummary = WorkingSet = ManagedHeap = NativeHeap = DesktopWorkingSet = DesktopManagedHeap = "—";
        }
    }

    [RelayCommand]
    private async Task CollectAsync()
    {
        CollectionStatus = "Running…";
        try
        {
            await service.CollectAsync();
            CollectionStatus = $"{DateTime.Now:HH:mm:ss} Complete";
            if (_monitor != null)
                Start();
        }
        catch (Exception ex)
        {
            logger.WriteError(ex.ToString());
            CollectionStatus = "GC Failure";
        }
    }

    [RelayCommand]
    private Task ShutdownAllAsync() => DesktopPages.ShutdownAllAsync();

    private static string FormatSize(long bytes) => $"{bytes / (1024d * 1024):N1} MiB";
}
