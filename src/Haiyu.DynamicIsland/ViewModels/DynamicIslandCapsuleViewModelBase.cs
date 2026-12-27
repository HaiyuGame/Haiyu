using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Models;

namespace Haiyu.DynamicIsland.ViewModels;

/// <summary>
/// 灵动岛胶囊 ViewModel 统一基类。
/// 基于 <see cref="ObservableObject"/> 实现（避免 <c>ObservableRecipient</c> 带来的 AOT/裁剪警告），
/// 内置 <see cref="IDynamicIslandService"/> 调度服务、UI 线程派发器、<see cref="IMessenger"/> 弱引用消息总线、
/// <see cref="IDynamicIslandItem"/> 契约实现、常用控制命令以及退出时自动注销机制。
/// </summary>
public abstract partial class DynamicIslandCapsuleViewModelBase : ObservableObject, IDynamicIslandItem, IDisposable
{
    private bool _isActive;
    private bool _disposed;

    protected DynamicIslandCapsuleViewModelBase(IDynamicIslandService islandService)
    {
        IslandService = islandService ?? throw new ArgumentNullException(nameof(islandService));
        DispatcherQueue = DispatcherQueue.GetForCurrentThread();
        Messenger = WeakReferenceMessenger.Default;
        IslandService.PropertyChanged += OnIslandServicePropertyChanged;
    }

    /// <summary>
    /// 灵动岛调度服务实例。
    /// </summary>
    protected IDynamicIslandService IslandService { get; }

    /// <summary>
    /// 弱引用消息总线，用于与各业务页面 ViewModel 完全解耦通信。
    /// </summary>
    protected IMessenger Messenger { get; }

    /// <summary>
    /// 创建该胶囊所在窗口的 UI 线程队列。
    /// </summary>
    protected DispatcherQueue DispatcherQueue { get; }

    /// <summary>
    /// 当前胶囊对外暴露的契约接口实例。
    /// </summary>
    public IDynamicIslandItem Capsule => this;

    public bool IsDisposed => _disposed;

    public bool IsActive
    {
        get => _isActive;
        protected set
        {
            if (SetProperty(ref _isActive, value))
            {
                if (value)
                {
                    OnCapsuleActivated();
                }
                else
                {
                    OnCapsuleDeactivated();
                }
            }
        }
    }

    public abstract string Id { get; }

    public abstract string Kind { get; }

    public virtual DynamicIslandPriority Priority => DynamicIslandPriority.Media;

    public virtual bool CanExtend => false;

    public virtual bool IsPreloaded => true;

    [ObservableProperty]
    public partial Color? AccentColor { get; set; }

    [ObservableProperty]
    public partial bool IsExtended { get; protected set; }

    public bool HasMultipleActive => IslandService.HasMultipleActiveItems;

    void IDynamicIslandItem.OnActivated()
    {
        IsActive = true;
    }

    void IDynamicIslandItem.OnDeactivated()
    {
        IsExtended = false;
        IsActive = false;
    }

    void IDynamicIslandItem.OnIslandStateChanged(DynamicIslandState state)
    {
        IsExtended = state == DynamicIslandState.Extended;
        OnPropertyChanged(nameof(HasMultipleActive));
        OnStateChanged(state);
    }

    /// <summary>
    /// 胶囊被灵动岛激活时触发。
    /// </summary>
    protected virtual void OnCapsuleActivated() { }

    /// <summary>
    /// 胶囊被灵动岛停用时触发。
    /// </summary>
    protected virtual void OnCapsuleDeactivated() { }

    /// <summary>
    /// 灵动岛状态切换（Hidden / Compact / Expanded / Extended）时触发。
    /// </summary>
    protected virtual void OnStateChanged(DynamicIslandState state) { }

    protected void ActivateSelf(DynamicIslandState? targetState = null)
    {
        if (_disposed)
        {
            return;
        }

        IslandService.Activate(Id, targetState);
    }

    protected void DeactivateSelf()
    {
        if (_disposed)
        {
            return;
        }

        IslandService.Deactivate(Id);
    }

    protected void ReleaseSelf()
    {
        if (_disposed)
        {
            return;
        }

        IslandService.Release(Id);
    }

    protected void SwitchToSelf(DynamicIslandState? targetState = null)
    {
        if (_disposed)
        {
            return;
        }

        IslandService.SwitchTo(Id, targetState);
    }

    protected void SetIslandState(DynamicIslandState state)
    {
        if (_disposed)
        {
            return;
        }

        IslandService.CurrentState = state;
    }

    protected void RunOnUIThread(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (_disposed)
        {
            return;
        }

        if (DispatcherQueue is null || DispatcherQueue.HasThreadAccess)
        {
            action();
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_disposed)
            {
                action();
            }
        });
    }

    [RelayCommand]
    protected virtual void Collapse()
    {
        SetIslandState(DynamicIslandState.Compact);
    }

    [RelayCommand]
    protected virtual void CycleCapsule()
    {
        if (!_disposed)
        {
            IslandService.CycleNext();
        }
    }

    [RelayCommand]
    protected virtual void ToggleExtend()
    {
        if (!CanExtend || _disposed)
        {
            return;
        }

        SetIslandState(
            IslandService.CurrentState == DynamicIslandState.Extended
                ? DynamicIslandState.Expanded
                : DynamicIslandState.Extended
        );
    }

    [RelayCommand]
    protected virtual void Close()
    {
        ReleaseSelf();
    }

    private void OnIslandServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IDynamicIslandService.HasMultipleActiveItems))
        {
            OnPropertyChanged(nameof(HasMultipleActive));
        }
    }

    protected virtual void OnDisposing() { }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        IslandService.PropertyChanged -= OnIslandServicePropertyChanged;

        try
        {
            OnDisposing();
        }
        finally
        {
            Messenger.UnregisterAll(this);
            WeakReferenceMessenger.Default.UnregisterAll(this);
            GC.SuppressFinalize(this);
        }
    }
}
