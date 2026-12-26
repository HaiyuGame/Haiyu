using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.ViewModels;
using Waves.Core.Models.Messanger;

namespace Haiyu.DynamicIsland.Views.ServerSelect.Services;

/// <summary>
/// 区服选择胶囊的轻量协调器。
/// 随窗口作用域存活，仅监听游戏页面切换消息并按需 <c>Acquire</c> / <c>Release</c> 懒加载胶囊；
/// 本身不持有任何胶囊 ViewModel、业务服务或图片资源引用。
/// </summary>
public sealed class ServerSelectCapsuleCoordinator : IDynamicIslandCoordinator
{
    public const string CapsuleId = "server-select";

    private readonly IDynamicIslandService _islandService;
    private readonly DispatcherQueue? _dispatcherQueue;
    private bool _disposed;

    public ServerSelectCapsuleCoordinator(IDynamicIslandService islandService)
    {
        _islandService = islandService ?? throw new ArgumentNullException(nameof(islandService));
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        WeakReferenceMessenger.Default.Register<GamePageServerContextChangedMessage>(
            this,
            OnGamePageContextChanged
        );

        WeakReferenceMessenger.Default.Send(
            new RequestGameServerStateMessage(HandleContextMessage)
        );
    }

    private void OnGamePageContextChanged(
        object recipient,
        GamePageServerContextChangedMessage message
    )
    {
        HandleContextMessage(message);
    }

    private void HandleContextMessage(GamePageServerContextChangedMessage message)
    {
        RunOnUIThread(() =>
        {
            if (_disposed)
            {
                return;
            }

            if (!message.IsActive)
            {
                var loaded = _islandService.GetLoaded<ServerSelectIslandItemViewModel>(CapsuleId);
                if (loaded is not null
                    && (message.GameType is null || loaded.CurrentGameType == message.GameType))
                {
                    _islandService.Release(CapsuleId);
                }
                return;
            }

            if (message.GameType is null)
            {
                return;
            }

            var capsule = _islandService.Acquire<ServerSelectIslandItemViewModel>(CapsuleId);
            if (capsule is null)
            {
                return;
            }

            capsule.ApplyContext(message);

            if (!capsule.IsActive)
            {
                _islandService.Activate(CapsuleId, DynamicIslandState.Compact);
            }
        });
    }

    private void RunOnUIThread(Action action)
    {
        if (_disposed)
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
            if (!_disposed)
            {
                action();
            }
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        WeakReferenceMessenger.Default.UnregisterAll(this);
    }
}
