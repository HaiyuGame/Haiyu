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
    TransferState? Preload
);

public sealed record CloudStart(
    CloudGameLoginSession Session,
    CloudGameNode[] Nodes,
    CloudGameNode Node,
    StreamQualityOptions Options,
    uint PayType
);

[JsonSerializable(typeof(CloudStart))]
[JsonSerializable(typeof(CloudMessageArgs))]
[JsonSerializable(typeof(GameContextStatus))]
[JsonSerializable(typeof(DesktopState))]
[JsonSerializable(typeof(DesktopOperation))]
public partial class DesktopJson : JsonSerializerContext { }

public abstract partial class KuroGameContextBaseV2
{
    public Func<DesktopOperation, Task<bool>>? DesktopCommand { get; set; }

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

    public async ValueTask ApplyDesktopStateAsync(DesktopState state)
    {
        DownloadState = Mirror(DownloadState, state.Download);
        ProdDownloadState = Mirror(ProdDownloadState, state.Preload);
        if (RuntimeState != state.Runtime)
        {
            _isStarting = state.Runtime.IsRunning;
            RuntimeState = state.Runtime;
            RuntimeStateChanged?.Invoke(this, RuntimeState);
        }
        if (state.Progress is { } progress)
            await ProgressState.HandleEventAsync(progress);
    }
}
