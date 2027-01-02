using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;

namespace Haiyu.DynamicIsland.ViewModels;

/// <summary>
/// 连接 <see cref="IDynamicIslandService"/>（DI 容器）与 <c>ShellPage</c> 中
/// <see cref="DynamicIslandControl"/> 的轻量 ViewModel 桥梁。
/// 支持急加载胶囊与懒加载描述符共存，并托管窗口作用域的轻量协调器。
/// </summary>
public sealed partial class DynamicIslandHostViewModel : ObservableObject, IDisposable
{
    private readonly IDynamicIslandService _service;
    private readonly List<IDynamicIslandCoordinator> _coordinators;
    private IDynamicIslandItem? _subscribedItem;
    private bool _disposed;

    public DynamicIslandHostViewModel(
        IDynamicIslandService service,
        IEnumerable<IDynamicIslandItem> capsules,
        IEnumerable<IDynamicIslandCoordinator> coordinators
    )
    {
        _service = service;
        _coordinators = coordinators.ToList();
        _service.PropertyChanged += OnServicePropertyChanged;

        foreach (var capsule in capsules)
        {
            _service.Register(capsule);
        }

        SyncFromService();
    }

    public IDynamicIslandService Service => _service;

    public bool OpenNotificationHistory() =>
        _coordinators
            .OfType<Haiyu.DynamicIsland.Views.Notification.Services.SystemNotificationCapsuleCoordinator>()
            .FirstOrDefault()
            ?.OpenHistory()
        ?? false;

    /// <summary>
    /// 将当前页面作用域同步给灵动岛调度服务。
    /// </summary>
    public void SetCurrentScope(string? scopeKey) => _service.SetCurrentScope(scopeKey);

    public ReadOnlyObservableCollection<IDynamicIslandItem> ActiveItems => _service.ActiveItems;

    public IDynamicIslandItem? CurrentItem
    {
        get => _service.CurrentItem;
        set
        {
            if (value is not null && !ReferenceEquals(_service.CurrentItem, value))
            {
                _service.SwitchTo(value);
            }
        }
    }

    public DynamicIslandState CurrentState
    {
        get => _service.CurrentState;
        set
        {
            if (_service.CurrentState != value)
            {
                _service.CurrentState = value;
            }
        }
    }

    public Color? AccentColor => _service.CurrentItem?.AccentColor;

    public bool CanExtend => _service.CurrentItem?.CanExtend ?? false;

    public bool HasMultipleActiveItems => _service.HasMultipleActiveItems;

    public int ActiveItemCount => _service.ActiveItems.Count;

    public int SelectedItemIndex
    {
        get => _service.SelectedActiveIndex;
        set
        {
            if (_service.SelectedActiveIndex != value)
            {
                _service.SwitchToIndex(value);
            }
        }
    }

    public bool HasPreloadedItems => _service.HasPreloadedItems;

    public bool IsMusicActive => IsCapsuleActive("music");

    public bool ShowMusicIdleDot => !IsMusicActive;

    public bool IsAnyActive => _service.ActiveItems.Count > 0;

    private bool IsCapsuleActive(string id) =>
        _service.ActiveItems.Any(item => string.Equals(item.Id, id, StringComparison.Ordinal));

    [RelayCommand]
    private void ToggleCapsule(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        if (IsCapsuleActive(id))
        {
            _service.Release(id);
        }
        else
        {
            _service.Activate(id, DynamicIslandState.Compact);
        }

        NotifyFlags();
    }

    [RelayCommand]
    private void ToggleMusicDemo() => ToggleCapsule("music");

    [RelayCommand]
    private void OpenMusicCapsule()
    {
        // 用户主动点击待机圆点打开音乐胶囊时，直接切换焦点不受自动优先级抢占限制。
        _service.SwitchTo("music", DynamicIslandState.Expanded);
        NotifyFlags();
    }

    [RelayCommand]
    private void CycleCapsule()
    {
        _service.CycleNext();
    }

    [RelayCommand]
    private void Collapse()
    {
        if (CurrentState is DynamicIslandState.Expanded or DynamicIslandState.Extended)
        {
            CurrentState = DynamicIslandState.Compact;
        }
    }

    [RelayCommand]
    private void ActivatePreloaded()
    {
        _service.ActivatePreloaded(DynamicIslandState.Expanded);
        NotifyFlags();
    }

    [RelayCommand]
    private void DeactivateAll()
    {
        foreach (var item in _service.ActiveItems.ToList())
        {
            _service.Release(item.Id);
        }
        NotifyFlags();
    }

    [RelayCommand]
    private void Hide()
    {
        CurrentState = DynamicIslandState.Hidden;
    }

    private void OnServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        SyncFromService();
        switch (e.PropertyName)
        {
            case nameof(IDynamicIslandService.CurrentItem):
                OnPropertyChanged(nameof(CurrentItem));
                OnPropertyChanged(nameof(AccentColor));
                OnPropertyChanged(nameof(CanExtend));
                NotifyFlags();
                break;
            case nameof(IDynamicIslandService.CurrentState):
                OnPropertyChanged(nameof(CurrentState));
                break;
            case nameof(IDynamicIslandService.ActiveItems):
            case nameof(IDynamicIslandService.HasMultipleActiveItems):
                OnPropertyChanged(nameof(HasMultipleActiveItems));
                OnPropertyChanged(nameof(ActiveItemCount));
                OnPropertyChanged(nameof(SelectedItemIndex));
                NotifyFlags();
                break;
            case nameof(IDynamicIslandService.SelectedActiveIndex):
                OnPropertyChanged(nameof(SelectedItemIndex));
                break;
            case nameof(IDynamicIslandService.HasPreloadedItems):
                OnPropertyChanged(nameof(HasPreloadedItems));
                break;
        }
    }

    private void SyncFromService()
    {
        var current = _service.CurrentItem;
        if (!ReferenceEquals(_subscribedItem, current))
        {
            if (_subscribedItem is INotifyPropertyChanged oldNpc)
            {
                oldNpc.PropertyChanged -= OnCurrentItemPropertyChanged;
            }
            _subscribedItem = current;
            if (_subscribedItem is INotifyPropertyChanged newNpc)
            {
                newNpc.PropertyChanged += OnCurrentItemPropertyChanged;
            }
        }
    }

    private void OnCurrentItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IDynamicIslandItem.AccentColor))
        {
            OnPropertyChanged(nameof(AccentColor));
        }
        else if (e.PropertyName == nameof(IDynamicIslandItem.CanExtend))
        {
            OnPropertyChanged(nameof(CanExtend));
        }
    }

    private void NotifyFlags()
    {
        OnPropertyChanged(nameof(IsMusicActive));
        OnPropertyChanged(nameof(ShowMusicIdleDot));
        OnPropertyChanged(nameof(IsAnyActive));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _service.PropertyChanged -= OnServicePropertyChanged;

        foreach (var coordinator in _coordinators)
        {
            coordinator.Dispose();
        }
        _coordinators.Clear();

        if (_subscribedItem is INotifyPropertyChanged oldNpc)
        {
            oldNpc.PropertyChanged -= OnCurrentItemPropertyChanged;
        }
        _subscribedItem = null;
    }
}
