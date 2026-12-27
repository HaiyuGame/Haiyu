using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Models;

namespace Haiyu.DynamicIsland.Services;

/// <summary>
/// 灵动岛默认业务调度服务实现。
/// 支持急加载实例注册与基于 <see cref="DynamicIslandCapsuleDescriptor"/> 的懒加载（独立子作用域创建、退出时彻底释放内存）。
/// 启动时默认无活跃胶囊，因此 <see cref="CurrentState"/> 初始为 <see cref="DynamicIslandState.Hidden"/>。
/// </summary>
public sealed partial class DynamicIslandService : ObservableObject, IDynamicIslandService, IDisposable
{
    private sealed record RegisteredEntry(IDynamicIslandItem Item, int Order, IServiceScope? OwnedScope);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Dictionary<string, DynamicIslandCapsuleDescriptor> _descriptors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RegisteredEntry> _registered = new(StringComparer.Ordinal);
    private readonly ObservableCollection<IDynamicIslandItem> _activeItems = new();
    private readonly ReadOnlyObservableCollection<IDynamicIslandItem> _readOnlyActiveItems;
    private int _nextOrder;
    private IDynamicIslandItem? _currentItem;
    private DynamicIslandState _currentState = DynamicIslandState.Hidden;
    private long _transientVersion;
    private bool _disposed;

    public DynamicIslandService(
        IServiceScopeFactory scopeFactory,
        IEnumerable<DynamicIslandCapsuleDescriptor> descriptors
    )
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _readOnlyActiveItems = new ReadOnlyObservableCollection<IDynamicIslandItem>(_activeItems);

        foreach (var descriptor in descriptors)
        {
            RegisterDescriptor(descriptor);
        }
    }

    public ReadOnlyObservableCollection<IDynamicIslandItem> ActiveItems => _readOnlyActiveItems;

    public IDynamicIslandItem? CurrentItem
    {
        get => _currentItem;
        private set
        {
            if (ReferenceEquals(_currentItem, value))
            {
                return;
            }

            _currentItem = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedActiveIndex));
            NotifyActiveItemState();
        }
    }

    public DynamicIslandState CurrentState
    {
        get => _currentState;
        set
        {
            if (value != DynamicIslandState.Hidden && _currentItem is null)
            {
                value = DynamicIslandState.Hidden;
            }

            if (value == DynamicIslandState.Extended && _currentItem is { CanExtend: false })
            {
                value = DynamicIslandState.Expanded;
            }

            if (_currentState == value)
            {
                return;
            }

            _currentState = value;
            OnPropertyChanged();
            NotifyActiveItemState();
        }
    }

    public bool HasMultipleActiveItems => _activeItems.Count > 1;

    public int SelectedActiveIndex => _currentItem is null ? -1 : _activeItems.IndexOf(_currentItem);

    public bool HasPreloadedItems =>
        _registered.Values.Any(e => e.Item.IsPreloaded)
        || _descriptors.Values.Any(d => d.IsPreloaded);

    public void Register(IDynamicIslandItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (_registered.ContainsKey(item.Id))
        {
            Unregister(item.Id);
        }

        _registered[item.Id] = new RegisteredEntry(item, _nextOrder++, OwnedScope: null);
        OnPropertyChanged(nameof(HasPreloadedItems));

        if (item.IsActive)
        {
            InsertActiveOrdered(item);
            if (_currentItem is null
                || _currentState == DynamicIslandState.Hidden
                || (int)item.Priority <= (int)_currentItem.Priority)
            {
                CurrentItem = item;
                if (_currentState == DynamicIslandState.Hidden)
                {
                    CurrentState = DynamicIslandState.Compact;
                }
            }
        }
    }

    public void RegisterDescriptor(DynamicIslandCapsuleDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        _descriptors[descriptor.Id] = descriptor;
        OnPropertyChanged(nameof(HasPreloadedItems));
    }

    public void Unregister(string id)
    {
        ReleaseInternal(id, removeDescriptor: true);
    }

    public TCapsule? Acquire<TCapsule>(string id)
        where TCapsule : class, IDynamicIslandItem
    {
        if (_disposed || string.IsNullOrEmpty(id))
        {
            return null;
        }

        return EnsureLoaded(id) as TCapsule;
    }

    public TCapsule? GetLoaded<TCapsule>(string id)
        where TCapsule : class, IDynamicIslandItem
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        return _registered.TryGetValue(id, out var entry) ? entry.Item as TCapsule : null;
    }

    public void Activate(string id, DynamicIslandState? targetState = null)
    {
        if (_disposed || string.IsNullOrEmpty(id))
        {
            return;
        }

        var item = EnsureLoaded(id);
        if (item is null)
        {
            return;
        }

        if (!_activeItems.Contains(item))
        {
            InsertActiveOrdered(item);
            item.OnActivated();
        }

        bool wasHidden = _currentItem is null || _currentState == DynamicIslandState.Hidden;
        bool shouldTakeFocus = wasHidden
            || ReferenceEquals(_currentItem, item)
            || (int)item.Priority <= (int)_currentItem!.Priority;

        if (!shouldTakeFocus)
        {
            // 低优先级胶囊在更高优先级胶囊展示期间仅静默入列，待高优先级释放后按 1→2→3→4 自动显示。
            NotifyActiveItemState();
            return;
        }

        CurrentItem = item;

        if (targetState.HasValue)
        {
            CurrentState = targetState.Value;
        }
        else if (wasHidden)
        {
            CurrentState = DynamicIslandState.Compact;
        }
        else
        {
            NotifyActiveItemState();
        }
    }

    public void Deactivate(string id)
    {
        if (!_registered.TryGetValue(id, out var entry))
        {
            return;
        }

        // 懒加载胶囊（拥有独立子作用域）在停用时直接彻底移除并释放内存。
        if (entry.OwnedScope is not null)
        {
            Release(id);
            return;
        }

        var item = entry.Item;
        item.OnIslandStateChanged(DynamicIslandState.Hidden);

        bool removed = _activeItems.Remove(item);
        if (removed)
        {
            item.OnDeactivated();
            NotifyActiveListChanged();
        }

        if (ReferenceEquals(_currentItem, item))
        {
            SelectFallbackOrHide();
        }
    }

    public void Release(string id)
    {
        ReleaseInternal(id, removeDescriptor: false);
    }

    public void SwitchTo(string id, DynamicIslandState? targetState = null)
    {
        if (_disposed || string.IsNullOrEmpty(id))
        {
            return;
        }

        var item = EnsureLoaded(id);
        if (item is null)
        {
            return;
        }

        if (!_activeItems.Contains(item))
        {
            InsertActiveOrdered(item);
            item.OnActivated();
        }

        CurrentItem = item;
        if (targetState.HasValue)
        {
            CurrentState = targetState.Value;
        }
        else if (_currentState == DynamicIslandState.Hidden)
        {
            CurrentState = DynamicIslandState.Compact;
        }
        else if (_currentState == DynamicIslandState.Extended && !item.CanExtend)
        {
            CurrentState = DynamicIslandState.Expanded;
        }
    }

    public void SwitchTo(IDynamicIslandItem item, DynamicIslandState? targetState = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        SwitchTo(item.Id, targetState);
    }

    public void SwitchToIndex(int index)
    {
        if (index < 0 || index >= _activeItems.Count)
        {
            return;
        }

        var target = _activeItems[index];
        CurrentItem = target;

        if (_currentState == DynamicIslandState.Extended && !target.CanExtend)
        {
            CurrentState = DynamicIslandState.Expanded;
        }
        else if (_currentState == DynamicIslandState.Hidden)
        {
            CurrentState = DynamicIslandState.Compact;
        }
    }

    public void ActivatePreloaded(DynamicIslandState targetState = DynamicIslandState.Expanded)
    {
        if (_disposed)
        {
            return;
        }

        foreach (var descriptor in _descriptors.Values.Where(d => d.IsPreloaded).ToList())
        {
            EnsureLoaded(descriptor.Id);
        }

        var preloaded = _registered.Values
            .Where(e => e.Item.IsPreloaded)
            .OrderBy(e => (int)e.Item.Priority)
            .ThenBy(e => e.Order)
            .Select(e => e.Item)
            .ToList();

        if (preloaded.Count == 0)
        {
            return;
        }

        bool addedAny = false;
        foreach (var item in preloaded)
        {
            if (!_activeItems.Contains(item))
            {
                _activeItems.Add(item);
                item.OnActivated();
                addedAny = true;
            }
        }

        if (addedAny)
        {
            SortActiveItems();
            NotifyActiveListChanged();
        }

        CurrentItem = _activeItems[0];
        CurrentState = targetState == DynamicIslandState.Hidden ? DynamicIslandState.Compact : targetState;
    }

    public void CycleNext()
    {
        if (_activeItems.Count <= 1)
        {
            return;
        }

        int currentIndex = _currentItem is null ? -1 : _activeItems.IndexOf(_currentItem);
        int nextIndex = (currentIndex + 1) % _activeItems.Count;
        var nextItem = _activeItems[nextIndex];
        CurrentItem = nextItem;

        if (_currentState == DynamicIslandState.Extended && !nextItem.CanExtend)
        {
            CurrentState = DynamicIslandState.Expanded;
        }
        else if (_currentState == DynamicIslandState.Hidden)
        {
            CurrentState = DynamicIslandState.Compact;
        }
    }

    public async Task ShowTransientAsync(
        string id,
        DynamicIslandState state,
        TimeSpan duration,
        CancellationToken cancellationToken = default
    )
    {
        if (_disposed || string.IsNullOrEmpty(id))
        {
            return;
        }

        bool wasAlreadyLoaded = _registered.ContainsKey(id);
        var item = EnsureLoaded(id);
        if (item is null)
        {
            return;
        }

        long version = ++_transientVersion;
        var previousItem = _currentItem;
        var previousState = _currentState;
        bool wasAlreadyActive = _activeItems.Contains(item);

        Activate(id, state == DynamicIslandState.Hidden ? DynamicIslandState.Compact : state);

        try
        {
            await Task.Delay(duration, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_transientVersion != version)
        {
            return;
        }

        if (!ReferenceEquals(_currentItem, item))
        {
            return;
        }

        if (!wasAlreadyActive)
        {
            if (!wasAlreadyLoaded && _registered.TryGetValue(id, out var tempEntry) && tempEntry.OwnedScope is not null)
            {
                Release(id);
            }
            else
            {
                _activeItems.Remove(item);
                item.OnIslandStateChanged(DynamicIslandState.Hidden);
                item.OnDeactivated();
                NotifyActiveListChanged();
            }
        }

        if (previousItem is not null && _activeItems.Contains(previousItem))
        {
            CurrentItem = previousItem;
            CurrentState = previousState;
        }
        else
        {
            SelectFallbackOrHide();
        }
    }

    private IDynamicIslandItem? EnsureLoaded(string id)
    {
        if (_registered.TryGetValue(id, out var existing))
        {
            return existing.Item;
        }

        if (!_descriptors.TryGetValue(id, out var descriptor))
        {
            return null;
        }

        var childScope = _scopeFactory.CreateScope();
        try
        {
            var item = descriptor.Factory(childScope.ServiceProvider, this);
            _registered[id] = new RegisteredEntry(item, _nextOrder++, childScope);
            OnPropertyChanged(nameof(HasPreloadedItems));
            return item;
        }
        catch
        {
            childScope.Dispose();
            throw;
        }
    }

    private void ReleaseInternal(string id, bool removeDescriptor)
    {
        if (removeDescriptor)
        {
            _descriptors.Remove(id);
        }

        if (!_registered.Remove(id, out var entry))
        {
            if (removeDescriptor)
            {
                OnPropertyChanged(nameof(HasPreloadedItems));
            }
            return;
        }

        OnPropertyChanged(nameof(HasPreloadedItems));

        var item = entry.Item;
        item.OnIslandStateChanged(DynamicIslandState.Hidden);

        bool wasActive = _activeItems.Remove(item);
        if (wasActive)
        {
            item.OnDeactivated();
            NotifyActiveListChanged();
        }

        if (ReferenceEquals(_currentItem, item))
        {
            SelectFallbackOrHide();
        }

        if (entry.OwnedScope is not null)
        {
            try
            {
                (item as IDisposable)?.Dispose();
            }
            finally
            {
                entry.OwnedScope.Dispose();
            }

            // 懒加载胶囊卸载后提示 GC 非阻塞回收已断开的视图、位图与服务资源。
            GC.Collect(1, GCCollectionMode.Optimized, blocking: false);
        }
    }

    private void InsertActiveOrdered(IDynamicIslandItem item)
    {
        _activeItems.Add(item);
        SortActiveItems();
        NotifyActiveListChanged();
    }

    private void SortActiveItems()
    {
        var sorted = _activeItems
            .OrderBy(item => (int)item.Priority)
            .ThenBy(item => _registered.TryGetValue(item.Id, out var entry) ? entry.Order : int.MaxValue)
            .ToList();

        for (int targetIndex = 0; targetIndex < sorted.Count; targetIndex++)
        {
            int currentIndex = _activeItems.IndexOf(sorted[targetIndex]);
            if (currentIndex >= 0 && currentIndex != targetIndex)
            {
                _activeItems.Move(currentIndex, targetIndex);
            }
        }
    }

    private void NotifyActiveListChanged()
    {
        OnPropertyChanged(nameof(ActiveItems));
        OnPropertyChanged(nameof(HasMultipleActiveItems));
        OnPropertyChanged(nameof(SelectedActiveIndex));
    }

    private void SelectFallbackOrHide()
    {
        if (_activeItems.Count > 0)
        {
            var next = _activeItems[0];
            CurrentItem = next;
            if (_currentState == DynamicIslandState.Extended && !next.CanExtend)
            {
                CurrentState = DynamicIslandState.Expanded;
            }
            else if (_currentState == DynamicIslandState.Hidden)
            {
                CurrentState = DynamicIslandState.Compact;
            }
            return;
        }

        CurrentItem = null;
        CurrentState = DynamicIslandState.Hidden;
    }

    private void NotifyActiveItemState()
    {
        foreach (var item in _activeItems)
        {
            if (ReferenceEquals(item, _currentItem))
            {
                item.OnIslandStateChanged(_currentState);
            }
            else
            {
                item.OnIslandStateChanged(DynamicIslandState.Hidden);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _transientVersion++;

        var entries = _registered.Values.ToList();
        _activeItems.Clear();
        _registered.Clear();
        _descriptors.Clear();
        _currentItem = null;
        _currentState = DynamicIslandState.Hidden;

        foreach (var entry in entries)
        {
            try
            {
                entry.Item.OnIslandStateChanged(DynamicIslandState.Hidden);
                entry.Item.OnDeactivated();
                if (entry.OwnedScope is not null)
                {
                    (entry.Item as IDisposable)?.Dispose();
                }
            }
            finally
            {
                entry.OwnedScope?.Dispose();
            }
        }
    }
}
