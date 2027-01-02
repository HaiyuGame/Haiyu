using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.ViewModels;
using Waves.Api.Models;
using Waves.Core.Contracts.Events;
using Waves.Core.Services;

namespace Haiyu.DynamicIsland.Views.Notification.Services;

/// <summary>
/// 应用消息通知胶囊的轻量协调器。
/// 随窗口作用域存活，订阅 <see cref="SystemEventPublisher"/> 并在有通知到达时按需创建 1 级最高优先级胶囊；
/// 全部消息到期或手动清空后自动 <c>Release</c> 释放内存，并恢复被打断前的原先胶囊及其状态。
/// </summary>
public sealed class SystemNotificationCapsuleCoordinator : IDynamicIslandCoordinator
{
    public const string CapsuleId = "system-notification";
    public const string CapsuleKind = "notification";
    private const int MaxHistoryCount = 20;

    private readonly IDynamicIslandService _islandService;
    private readonly SystemEventPublisher _systemEventPublisher;
    private readonly DispatcherQueue? _dispatcherQueue;
    private readonly object _historyLock = new();
    private readonly List<SystemMessagerModel> _history = new();
    private IGameEventSubscription? _subscription;
    private SystemNotificationIslandItemViewModel? _attachedCapsule;
    private string? _restoreItemId;
    private DynamicIslandState _restoreState = DynamicIslandState.Hidden;
    private int _disposed;

    public int HistoryCount
    {
        get
        {
            lock (_historyLock)
            {
                return _history.Count;
            }
        }
    }

    public bool OpenHistory()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return false;
        }

        List<SystemMessagerModel> snapshot;
        lock (_historyLock)
        {
            if (_history.Count == 0)
            {
                return false;
            }
            snapshot = new List<SystemMessagerModel>(_history);
        }

        RunOnUIThread(() =>
        {
            bool isNotificationCurrentlyShown = string.Equals(
                _islandService.CurrentItem?.Id,
                CapsuleId,
                StringComparison.Ordinal
            );
            if (!isNotificationCurrentlyShown)
            {
                _restoreItemId = _islandService.CurrentItem?.Id;
                _restoreState = _islandService.CurrentState;
            }

            var capsule = _islandService.Acquire<SystemNotificationIslandItemViewModel>(CapsuleId);
            if (capsule is null)
            {
                return;
            }

            AttachCapsule(capsule);
            capsule.LoadHistoryItems(snapshot);
            var targetState = snapshot.Count > 1
                ? DynamicIslandState.Extended
                : DynamicIslandState.Expanded;
            _islandService.SwitchTo(CapsuleId, targetState);
        });
        return true;
    }

    public SystemNotificationCapsuleCoordinator(
        IDynamicIslandService islandService,
        SystemEventPublisher systemEventPublisher
    )
    {
        _islandService = islandService ?? throw new ArgumentNullException(nameof(islandService));
        _systemEventPublisher =
            systemEventPublisher ?? throw new ArgumentNullException(nameof(systemEventPublisher));
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        _ = SubscribeAsync();
    }

    private async Task SubscribeAsync()
    {
        try
        {
            var subscription = await _systemEventPublisher
                .SubscribeAsync(OnSystemMessagePublished)
                .ConfigureAwait(false);

            if (Volatile.Read(ref _disposed) != 0)
            {
                subscription.Dispose();
                return;
            }

            var previous = Interlocked.Exchange(ref _subscription, subscription);
            previous?.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // 发布器已随宿主关闭。
        }
    }

    private ValueTask OnSystemMessagePublished(SystemMessagerModel model)
    {
        if (Volatile.Read(ref _disposed) != 0 || model is null)
        {
            return ValueTask.CompletedTask;
        }

        RunOnUIThread(() => HandleIncomingMessage(model));
        return ValueTask.CompletedTask;
    }

    private void HandleIncomingMessage(SystemMessagerModel model)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var historyEntry = new SystemMessagerModel
        {
            Title = model.Title,
            Message = model.Message,
            Level = model.Level,
            Delay = 0,
            Time = model.Time,
        };
        if (!string.IsNullOrWhiteSpace(model.TimeString))
        {
            historyEntry.TimeString = model.TimeString;
        }
        lock (_historyLock)
        {
            _history.Insert(0, historyEntry);
            while (_history.Count > MaxHistoryCount)
            {
                _history.RemoveAt(_history.Count - 1);
            }
        }

        bool isNotificationCurrentlyShown = string.Equals(
            _islandService.CurrentItem?.Id,
            CapsuleId,
            StringComparison.Ordinal
        );

        if (!isNotificationCurrentlyShown)
        {
            _restoreItemId = _islandService.CurrentItem?.Id;
            _restoreState = _islandService.CurrentState;
        }

        var capsule = _islandService.Acquire<SystemNotificationIslandItemViewModel>(CapsuleId);
        if (capsule is null)
        {
            return;
        }

        AttachCapsule(capsule);
        capsule.EnqueueMessage(model);

        bool keepReadingState =
            isNotificationCurrentlyShown
            && _islandService.CurrentState
                is DynamicIslandState.Expanded
                    or DynamicIslandState.Extended;

        if (!keepReadingState)
        {
            _islandService.Activate(CapsuleId, DynamicIslandState.Compact);
        }
    }

    private void AttachCapsule(SystemNotificationIslandItemViewModel capsule)
    {
        if (ReferenceEquals(_attachedCapsule, capsule))
        {
            return;
        }

        DetachCapsule();
        _attachedCapsule = capsule;
        _attachedCapsule.EmptyCleared += OnCapsuleEmptyCleared;
    }

    private void DetachCapsule()
    {
        if (_attachedCapsule is not null)
        {
            _attachedCapsule.EmptyCleared -= OnCapsuleEmptyCleared;
            _attachedCapsule = null;
        }
    }

    private void OnCapsuleEmptyCleared()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        bool wasNotificationCurrent = string.Equals(
            _islandService.CurrentItem?.Id,
            CapsuleId,
            StringComparison.Ordinal
        );
        string? restoreId = _restoreItemId;
        DynamicIslandState restoreState = _restoreState;
        _restoreItemId = null;
        _restoreState = DynamicIslandState.Hidden;

        DetachCapsule();

        if (wasNotificationCurrent)
        {
            bool canRestorePrevious =
                !string.IsNullOrEmpty(restoreId)
                && _islandService.ActiveItems.Any(item =>
                    string.Equals(item.Id, restoreId, StringComparison.Ordinal)
                );

            if (canRestorePrevious)
            {
                var targetState =
                    restoreState == DynamicIslandState.Hidden
                        ? DynamicIslandState.Compact
                        : restoreState;
                _islandService.SwitchTo(restoreId!, targetState);
            }
            else if (_islandService.ActiveItems.Count > 1)
            {
                _islandService.CurrentState = DynamicIslandState.Compact;
            }
        }

        _islandService.Release(CapsuleId);
    }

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

        DetachCapsule();
        _restoreItemId = null;

        var subscription = Interlocked.Exchange(ref _subscription, null);
        subscription?.Dispose();
    }
}
