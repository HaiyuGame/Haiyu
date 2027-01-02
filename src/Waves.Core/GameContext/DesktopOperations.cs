using System.Text.Json.Serialization;
using Waves.Core.Models.Options;

namespace Waves.Core.GameContext;

public sealed record DesktopOperation(
    string Action,
    string? Folder = null,
    bool Delete = false,
    GameResourceParameter? Selection = null,
    List<string>? Skip = null,
    long Speed = 0,
    InstallOption? Install = null
);

public sealed record TransferState(bool Active, bool Paused, bool Cancelled);

public sealed record DesktopState(
    GameRuntimeState Runtime,
    GameContextOutputArgs? Progress,
    TransferState? Download,
    TransferState? Preload,
    long ProgressVersion = 0
);

public sealed record CloudStart(
    CloudGameLoginSession Session,
    CloudGameNode[] Nodes,
    CloudGameNode Node,
    StreamQualityOptions Options,
    uint PayType
);

public sealed record DesktopHealthSnapshot(
    int ProcessId,
    long UptimeSeconds,
    long WorkingSetBytes,
    long ManagedHeapBytes,
    int ActiveTransferCount,
    int RunningGameCount,
    string[] ActiveGameKeys,
    int ActiveTaskCount,
    bool IsCloudQueueing,
    bool IsAbiRunning
);

[JsonSerializable(typeof(CloudStart))]
[JsonSerializable(typeof(CloudMessageArgs))]
[JsonSerializable(typeof(GameContextStatus))]
[JsonSerializable(typeof(DesktopState))]
[JsonSerializable(typeof(DesktopOperation))]
[JsonSerializable(typeof(DesktopHealthSnapshot))]
public partial class DesktopJson : JsonSerializerContext { }

public abstract partial class KuroGameContextBaseV2
{
    public Func<DesktopOperation, Task<bool>>? DesktopCommand { get; set; }

    private Guid _lastDesktopProgressHost;
    private long _lastDesktopProgressVersion;

    // 兼容依赖检查 DownloadState 标志位的旧视图；UI 进程内不会执行实际下载任务。
    private static DownloadState? Mirror(DownloadState? old, TransferState? snapshot)
    {
        if (
            snapshot == null
            || old?.CancelToken.IsCancellationRequested == true && !snapshot.Cancelled
        )
        {
            old?.CancelToken.Dispose();
            old = null;
        }
        if (snapshot == null)
            return null;
        old ??= new DownloadState { CancelToken = new() };
        old.IsActive = snapshot.Active;
        old._isPaused = snapshot.Paused;
        if (snapshot.Cancelled)
            old.CancelToken.Cancel();
        return old;
    }

    public ValueTask ApplyDesktopStateAsync(DesktopState state) =>
        ApplyDesktopStateAsync(state, Guid.Empty, isInitialSnapshot: false);

    public async ValueTask ApplyDesktopStateAsync(
        DesktopState state,
        Guid hostId,
        bool isInitialSnapshot = false
    )
    {
        DownloadState = Mirror(DownloadState, state.Download);
        ProdDownloadState = Mirror(ProdDownloadState, state.Preload);
        if (RuntimeState != state.Runtime)
        {
            _isStarting = state.Runtime.IsRunning;
            RuntimeState = state.Runtime;
            RuntimeStateChanged?.Invoke(this, RuntimeState);
        }
        if (state.Progress is not { } progress)
            return;

        // 仅在后台真正产生了新的进度事件时才投递，避免运行计时心跳重复触发 ProgressState_OnProgressChanged。
        if (state.ProgressVersion > 0)
        {
            var isSameVersion =
                _lastDesktopProgressHost == hostId
                && _lastDesktopProgressVersion == state.ProgressVersion;
            if (isSameVersion)
                return;

            var firstHostAttach = _lastDesktopProgressHost == Guid.Empty;
            _lastDesktopProgressHost = hostId;
            _lastDesktopProgressVersion = state.ProgressVersion;

            // UI 首次附着后台快照时跳过已结束的旧终态或一次性提示，避免刚进页面重复刷新或误弹旧弹窗。
            if (
                isInitialSnapshot
                && firstHostAttach
                && !ProgressState.IsActive
                && progress.Type
                    is GameContextActionType.None
                        or GameContextActionType.GameExit
                        or GameContextActionType.TipMessage
            )
            {
                return;
            }
        }

        await ProgressState.HandleEventAsync(progress);
    }
}
