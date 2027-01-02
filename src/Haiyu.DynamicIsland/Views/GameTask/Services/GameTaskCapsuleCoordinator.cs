using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Messages;
using Haiyu.DynamicIsland.Models.GameTask;
using Haiyu.DynamicIsland.ViewModels;
using Haiyu.DynamicIsland.Views.ServerSelect.Services;
using Waves.Api.Models;
using Waves.Core.Contracts;
using Waves.Core.Contracts.CloudGame;
using Waves.Core.Contracts.Events;
using Waves.Core.Models;
using Waves.Core.Models.Enums;
using Waves.Core.Services;
using Waves.Core.Services.CloudGameServices;

namespace Haiyu.DynamicIsland.Views.GameTask.Services;

/// <summary>
/// 游戏核心任务胶囊的轻量协调器（零改动 <c>Waves.Core</c>）。
/// </summary>
public sealed class GameTaskCapsuleCoordinator : IDynamicIslandCoordinator
{
    public const string CapsuleId = "game-task";
    public const string CapsuleKind = "game-task";

    private static readonly TimeSpan ThrottleInterval = TimeSpan.FromMilliseconds(350);
    private const long DownloadHysteresisMs = 1500;
    private const double DownloadSpeedThresholdBytes = 1024.0;



    private readonly IDynamicIslandService _islandService;
    private readonly DispatcherQueue? _dispatcherQueue;
    private readonly SystemEventPublisher? _eventPublisher;
    private readonly IKuroCloudGameContext? _cloudContext;
    private CloudGameProcessTracker? _cloudTracker;
    private readonly List<ContextBinding> _bindings = new();
    private readonly object _stateLock = new();
    private DispatcherQueueTimer? _flushTimer;
    private DispatcherQueueTimer? _sessionTimer;
    private bool _isCloudQueueActive;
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
        _eventPublisher = serviceProvider.GetService<SystemEventPublisher>();
        _cloudContext = serviceProvider.GetKeyedService<IKuroCloudGameContext>(
            nameof(Waves.Core.Services.KuroCloudGameContext)
        );

        AttachContexts(serviceProvider, ServerSelectService.GetWavesV2Games, GameType.Waves, "鸣潮");
        AttachContexts(serviceProvider, ServerSelectService.GetPunishV2Games, GameType.Punish, "战双");
        AttachCloudContext();
        WeakReferenceMessenger.Default.Register<GameTaskCapsuleCoordinator, ToggleGameTaskPauseMessage>(
            this,
            static (recipient, message) => recipient.OnTogglePauseRequested(message)
        );
    }

    private void OnTogglePauseRequested(ToggleGameTaskPauseMessage message)
    {
        if (Volatile.Read(ref _disposed) != 0 || string.IsNullOrWhiteSpace(message.ContextKey))
        {
            return;
        }

        var binding = _bindings.FirstOrDefault(b =>
            string.Equals(b.Server.Key, message.ContextKey, StringComparison.Ordinal)
        );
        if (binding is null)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                if (message.ShouldPause)
                    await binding.Context.PauseDownloadAsync();
                else
                    await binding.Context.ResumeDownloadAsync();
            }
            catch { }
        });
    }

    private void AttachCloudContext()
    {
        var tracker = _cloudContext?.CloudGameProcessTracker;
        if (tracker is null)
        {
            return;
        }

        _cloudTracker = tracker;
        tracker.OnProgressChanged += OnCloudProgressChanged;
        if (tracker.CoreType == CloudCoreType.QueueUp)
        {
            OnCloudProgressChanged(tracker);
        }
    }

    private void OnCloudProgressChanged(CloudGameProcessTracker tracker)
    {
        if (Volatile.Read(ref _disposed) != 0 || tracker is null)
        {
            return;
        }

        if (tracker.CoreType == CloudCoreType.QueueUp)
        {
            lock (_stateLock)
            {
                _isCloudQueueActive = true;
            }
            var snapshot = GameTaskSnapshot.FromCloudQueue(tracker);
            RunOnUIThread(() => ApplySnapshotOnUI(snapshot));
            return;
        }

        bool wasCloudQueueActive;
        lock (_stateLock)
        {
            wasCloudQueueActive = _isCloudQueueActive;
            _isCloudQueueActive = false;
        }

        if (tracker.CoreType == CloudCoreType.OpeningWeb)
        {
            if (wasCloudQueueActive)
            {
                RunOnUIThread(() => HandleTaskEnded(GameTaskSnapshot.CloudWavesContextKey));
                _eventPublisher?.Publish(
                    new SystemMessagerModel
                    {
                        Title = "云鸣潮",
                        Message = "云鸣潮排号完成，已准备进入串流",
                        Level = SystemMessageLevel.Success,
                        Delay = 5,
                    }
                );
            }
            return;
        }

        if (wasCloudQueueActive)
        {
            RunOnUIThread(() => HandleTaskEnded(GameTaskSnapshot.CloudWavesContextKey));
        }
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
            binding.RuntimeHandler = (_, state) => OnContextRuntimeStateChanged(binding, state);

            context.ProgressState.OnProgressChanged += binding.Handler;
            context.RuntimeStateChanged += binding.RuntimeHandler;
            _bindings.Add(binding);

            // 窗口重建时若后台核心单例仍有任务运行，立即接管显示。
            if (context.ProgressState.LastArgs is not null)
            {
                OnContextProgressChanged(binding, context.ProgressState);
            }
            if (context.RuntimeState.IsRunning)
            {
                OnContextRuntimeStateChanged(binding, context.RuntimeState);
            }
        }
    }

    private void OnContextRuntimeStateChanged(ContextBinding binding, GameRuntimeState state)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        bool isRunning = state.IsRunning;
        bool hasActiveTask;
        bool wasRunning;
        lock (_stateLock)
        {
            wasRunning = binding.IsGameRunning;
            binding.IsGameRunning = isRunning;
            binding.SessionBaseUtc = DateTime.UtcNow;
            binding.SessionBaseElapsed = state.SessionTime < TimeSpan.Zero ? TimeSpan.Zero : state.SessionTime;
            binding.TotalBaseElapsed = state.TotalTime < TimeSpan.Zero ? TimeSpan.Zero : state.TotalTime;
            hasActiveTask = binding.IsActiveTask;
        }

        if (isRunning)
        {
            if (!hasActiveTask)
            {
                RunOnUIThread(() =>
                {
                    ApplySnapshotOnUI(BuildSessionSnapshot(binding));
                    EnsureSessionTimerRunning();
                });
            }
        }
        else if (wasRunning && !hasActiveTask)
        {
            RunOnUIThread(() =>
            {
                HandleTaskEnded(binding.Server.Key);
                StopSessionTimerIfIdle();
            });
        }
    }

    private static GameTaskSnapshot BuildSessionSnapshot(ContextBinding binding)
    {
        var elapsedSinceBase = DateTime.UtcNow - binding.SessionBaseUtc;
        if (elapsedSinceBase < TimeSpan.Zero)
        {
            elapsedSinceBase = TimeSpan.Zero;
        }
        var liveState = new GameRuntimeState(
            true,
            binding.SessionBaseElapsed + elapsedSinceBase,
            binding.TotalBaseElapsed + elapsedSinceBase
        );
        return GameTaskSnapshot.FromRunningSession(
            binding.Context,
            binding.Server,
            binding.GameName,
            binding.IconUri,
            liveState
        );
    }

    private void EnsureSessionTimerRunning()
    {
        if (Volatile.Read(ref _disposed) != 0 || _dispatcherQueue is null)
        {
            return;
        }

        if (_sessionTimer is null)
        {
            _sessionTimer = _dispatcherQueue.CreateTimer();
            _sessionTimer.Interval = TimeSpan.FromSeconds(1);
            _sessionTimer.Tick += OnSessionTimerTick;
        }

        if (!_sessionTimer.IsRunning)
        {
            _sessionTimer.Start();
        }
    }

    private void OnSessionTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            StopSessionTimer();
            return;
        }

        bool anySession = false;
        for (int i = 0; i < _bindings.Count; i++)
        {
            var binding = _bindings[i];
            bool showSession;
            lock (_stateLock)
            {
                showSession = binding.IsGameRunning && !binding.IsActiveTask;
            }
            if (showSession)
            {
                anySession = true;
                ApplySnapshotOnUI(BuildSessionSnapshot(binding));
            }
        }

        if (!anySession)
        {
            StopSessionTimer();
        }
    }

    private void StopSessionTimerIfIdle()
    {
        bool anySession = false;
        lock (_stateLock)
        {
            for (int i = 0; i < _bindings.Count; i++)
            {
                if (_bindings[i].IsGameRunning && !_bindings[i].IsActiveTask)
                {
                    anySession = true;
                    break;
                }
            }
        }

        if (!anySession)
        {
            StopSessionTimer();
        }
    }

    private void StopSessionTimer()
    {
        if (_sessionTimer is not null)
        {
            _sessionTimer.Stop();
            _sessionTimer.Tick -= OnSessionTimerTick;
            _sessionTimer = null;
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
            bool isGameRunning;
            lock (_stateLock)
            {
                wasActive = binding.IsActiveTask;
                isGameRunning = binding.IsGameRunning;
                binding.IsActiveTask = false;
                binding.LastPaused = false;
                Volatile.Write(ref binding.LastDownloadTickMs, 0);
                Volatile.Write(ref binding.IsDirty, 0);
            }

            if (wasActive)
            {
                if (isGameRunning)
                {
                    RunOnUIThread(() =>
                    {
                        ApplySnapshotOnUI(BuildSessionSnapshot(binding));
                        EnsureSessionTimerRunning();
                    });
                }
                else
                {
                    RunOnUIThread(() => HandleTaskEnded(binding.Server.Key));
                }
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
            hasAnyActive = _isCloudQueueActive;
            if (!hasAnyActive)
            {
                for (int i = 0; i < _bindings.Count; i++)
                {
                    if (_bindings[i].IsActiveTask || _bindings[i].IsGameRunning)
                    {
                        hasAnyActive = true;
                        break;
                    }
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
        StopSessionTimer();
        WeakReferenceMessenger.Default.UnregisterAll(this);

        if (_cloudTracker is not null)
        {
            _cloudTracker.OnProgressChanged -= OnCloudProgressChanged;
            _cloudTracker = null;
        }

        foreach (var binding in _bindings)
        {
            if (binding.Handler is not null)
            {
                binding.Context.ProgressState.OnProgressChanged -= binding.Handler;
                binding.Handler = null;
            }
            if (binding.RuntimeHandler is not null)
            {
                binding.Context.RuntimeStateChanged -= binding.RuntimeHandler;
                binding.RuntimeHandler = null;
            }
        }
        _bindings.Clear();
    }
}
