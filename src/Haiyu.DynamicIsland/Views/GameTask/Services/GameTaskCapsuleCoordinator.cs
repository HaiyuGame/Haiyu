using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Models.GameTask;
using Haiyu.DynamicIsland.ViewModels;
using Haiyu.DynamicIsland.Views.ServerSelect.Services;
using Waves.Core.Contracts;
using Waves.Core.Contracts.Events;
using Waves.Core.Models;
using Waves.Core.Models.Enums;
using Waves.Core.Services;

namespace Haiyu.DynamicIsland.Views.GameTask.Services;

/// <summary>
/// 游戏核心任务胶囊的轻量协调器（零改动 <c>Waves.Core</c>）。
/// 50ms 高频回调热路径零对象分配、零 UI 投递；仅在 350ms 合并节流或首次激活/暂停切换时构建快照，
/// 并通过下载滞回窗口消除并行校验与下载交替回调导致的胶囊闪烁。
/// </summary>
public sealed class GameTaskCapsuleCoordinator : IDynamicIslandCoordinator
{
    public const string CapsuleId = "game-task";
    public const string CapsuleKind = "game-task";

    private static readonly TimeSpan ThrottleInterval = TimeSpan.FromMilliseconds(350);
    private const long DownloadHysteresisMs = 1500;
    private const double DownloadSpeedThresholdBytes = 1024.0;

    private sealed class ContextBinding
    {
        public required IGameContextV2 Context { get; init; }
        public required ServerDisplay Server { get; init; }
        public required string GameName { get; init; }
        public required string IconUri { get; init; }
        public OnTrakcerChanged<GameProgressTracker>? Handler { get; set; }
        public int IsDirty;
        public bool IsActiveTask;
        public bool LastPaused;
        public long LastDownloadTickMs;
    }

    private readonly IDynamicIslandService _islandService;
    private readonly DispatcherQueue? _dispatcherQueue;
    private readonly List<ContextBinding> _bindings = new();
    private readonly object _stateLock = new();
    private DispatcherQueueTimer? _flushTimer;
    private int _flushScheduled;
    private int _disposed;

    public GameTaskCapsuleCoordinator(
        IDynamicIslandService islandService,
        IServiceProvider serviceProvider
    )
    {
        _islandService = islandService ?? throw new ArgumentNullException(nameof(islandService));
        ArgumentNullException.ThrowIfNull(serviceProvider);
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        AttachContexts(serviceProvider, ServerSelectService.GetWavesV2Games, GameType.Waves, "鸣潮");
        AttachContexts(serviceProvider, ServerSelectService.GetPunishV2Games, GameType.Punish, "战双");
    }

    private void AttachContexts(
        IServiceProvider serviceProvider,
        IEnumerable<ServerDisplay> servers,
        GameType gameType,
        string gameName
    )
    {
        foreach (var server in servers)
        {
            if (string.IsNullOrWhiteSpace(server.Key))
            {
                continue;
            }

            var context = serviceProvider.GetKeyedService<IGameContextV2>(server.Key);
            if (context is null)
            {
                continue;
            }

            var binding = new ContextBinding
            {
                Context = context,
                Server = server,
                GameName = gameName,
                IconUri = ResolveIconUri(gameType, server),
            };
            binding.Handler = tracker => OnContextProgressChanged(binding, tracker);

            context.ProgressState.OnProgressChanged += binding.Handler;
            _bindings.Add(binding);

            // 窗口重建时若后台核心单例仍有任务运行，立即接管显示。
            if (context.ProgressState.LastArgs is not null)
            {
                OnContextProgressChanged(binding, context.ProgressState);
            }
        }
    }

    private void OnContextProgressChanged(ContextBinding binding, GameProgressTracker tracker)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var args = tracker.LastArgs;
        if (args is null)
        {
            return;
        }

        var actionType = args.Type;
        if (actionType == GameContextActionType.TipMessage)
        {
            return;
        }

        bool isTerminal = actionType is GameContextActionType.None
            or GameContextActionType.GameExit
            or GameContextActionType.Error
            || tracker.IsCancel;

        if (isTerminal)
        {
            bool wasActive;
            lock (_stateLock)
            {
                wasActive = binding.IsActiveTask;
                binding.IsActiveTask = false;
                binding.LastPaused = false;
                Volatile.Write(ref binding.LastDownloadTickMs, 0);
                Volatile.Write(ref binding.IsDirty, 0);
            }

            if (wasActive)
            {
                RunOnUIThread(() => HandleTaskEnded(binding.Server.Key));
            }
            return;
        }

        bool isActiveStage = actionType is GameContextActionType.Preparing
            or GameContextActionType.CdnSelect
            or GameContextActionType.Download
            or GameContextActionType.Verify
            or GameContextActionType.Decompress
            or GameContextActionType.ZipDecompress
            or GameContextActionType.BottomText
            || (actionType == GameContextActionType.PublishStep
                && (tracker.TotalSteps > 0 || tracker.IsActive));

        if (!isActiveStage)
        {
            return;
        }

        if (actionType == GameContextActionType.Download)
        {
            Volatile.Write(ref binding.LastDownloadTickMs, Environment.TickCount64);
        }

        bool isPaused = tracker.IsPaused || args.IsPause;
        bool isImmediate;
        lock (_stateLock)
        {
            // 仅首次激活或暂停状态变化时立即派发；Verify <-> Download 切换统一走 350ms 合并节流避免闪烁。
            isImmediate = !binding.IsActiveTask || binding.LastPaused != isPaused;
            binding.IsActiveTask = true;
            binding.LastPaused = isPaused;
            Volatile.Write(ref binding.IsDirty, 1);
        }

        if (isImmediate)
        {
            RunOnUIThread(() => FlushBindingImmediate(binding));
        }
        else if (Interlocked.CompareExchange(ref _flushScheduled, 1, 0) == 0)
        {
            RunOnUIThread(EnsureFlushTimerRunning);
        }
    }

    private void FlushBindingImmediate(ContextBinding binding)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        bool active;
        lock (_stateLock)
        {
            active = binding.IsActiveTask;
            Volatile.Write(ref binding.IsDirty, 0);
        }

        if (!active)
        {
            return;
        }

        var snapshot = BuildSnapshot(binding);
        ApplySnapshotOnUI(snapshot);
    }

    private static GameTaskSnapshot BuildSnapshot(ContextBinding binding)
    {
        var tracker = binding.Context.ProgressState;
        long lastDownloadTick = Volatile.Read(ref binding.LastDownloadTickMs);
        bool preferDownload = tracker.DownloadSpeed > DownloadSpeedThresholdBytes
            || (lastDownloadTick > 0 && Environment.TickCount64 - lastDownloadTick < DownloadHysteresisMs);

        return GameTaskSnapshot.FromTracker(
            binding.Context,
            binding.Server,
            binding.GameName,
            binding.IconUri,
            tracker,
            preferDownload
        );
    }

    private void ApplySnapshotOnUI(GameTaskSnapshot snapshot)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var capsule = _islandService.Acquire<GameTaskIslandItemViewModel>(CapsuleId);
        if (capsule is null)
        {
            return;
        }

        capsule.UpsertTask(snapshot);
        if (!capsule.IsActive)
        {
            _islandService.Activate(CapsuleId, DynamicIslandState.Compact);
        }
    }

    private void HandleTaskEnded(string contextKey)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        bool hasAnyActive = false;
        lock (_stateLock)
        {
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (_bindings[i].IsActiveTask)
                {
                    hasAnyActive = true;
                    break;
                }
            }
        }

        var loaded = _islandService.GetLoaded<GameTaskIslandItemViewModel>(CapsuleId);
        bool stillHasTasks = loaded?.RemoveTask(contextKey) ?? hasAnyActive;

        if (!stillHasTasks && !hasAnyActive)
        {
            StopFlushTimer();
            if (loaded is not null)
            {
                _islandService.Release(CapsuleId);
            }
        }
    }

    private void EnsureFlushTimerRunning()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            Interlocked.Exchange(ref _flushScheduled, 0);
            return;
        }

        if (_dispatcherQueue is null)
        {
            FlushDirtyBindings();
            return;
        }

        if (_flushTimer is null)
        {
            _flushTimer = _dispatcherQueue.CreateTimer();
            _flushTimer.Interval = ThrottleInterval;
            _flushTimer.Tick += OnFlushTimerTick;
        }

        if (!_flushTimer.IsRunning)
        {
            _flushTimer.Start();
        }
    }

    private void OnFlushTimerTick(DispatcherQueueTimer sender, object args)
    {
        FlushDirtyBindings();
    }

    private void FlushDirtyBindings()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            StopFlushTimer();
            return;
        }

        bool flushedAny = false;
        for (int i = 0; i < _bindings.Count; i++)
        {
            var binding = _bindings[i];
            if (Interlocked.Exchange(ref binding.IsDirty, 0) == 0)
            {
                continue;
            }

            bool active;
            lock (_stateLock)
            {
                active = binding.IsActiveTask;
            }

            if (!active)
            {
                continue;
            }

            flushedAny = true;
            ApplySnapshotOnUI(BuildSnapshot(binding));
        }

        if (!flushedAny)
        {
            StopFlushTimer();
        }
    }

    private void StopFlushTimer()
    {
        Interlocked.Exchange(ref _flushScheduled, 0);
        if (_flushTimer is not null)
        {
            _flushTimer.Stop();
            _flushTimer.Tick -= OnFlushTimerTick;
            _flushTimer = null;
        }
    }

    private static string ResolveIconUri(GameType gameType, ServerDisplay server) =>
        gameType switch
        {
            GameType.Waves when string.Equals(server.Tag, "BiliBili", StringComparison.OrdinalIgnoreCase)
                => "ms-appx:///Assets/GameIcons/bilibili.ico",
            GameType.Waves => "ms-appx:///Assets/GameIcons/global.ico",
            GameType.Punish => "ms-appx:///Assets/GameIcons/pgr.ico",
            _ => "ms-appx:///Assets/applogo.png",
        };

    private void RunOnUIThread(Action action)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
        {
            action();
            return;
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                action();
            }
        });
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        StopFlushTimer();

        foreach (var binding in _bindings)
        {
            if (binding.Handler is not null)
            {
                binding.Context.ProgressState.OnProgressChanged -= binding.Handler;
                binding.Handler = null;
            }
        }
        _bindings.Clear();
    }
}
