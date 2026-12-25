using System.ComponentModel;

using Haiyu.DynamicIsland.Controls;

namespace Haiyu.DynamicIsland.Contracts;

/// <summary>
/// 负责 <see cref="IDynamicIslandItem"/> 的注册、优先级排序、切换与临时弹窗调度，
/// 不持有任何 UI 对象。
/// </summary>
public interface IDynamicIslandService : INotifyPropertyChanged
{
    ReadOnlyObservableCollection<IDynamicIslandItem> ActiveItems { get; }

    IDynamicIslandItem? CurrentItem { get; }

    DynamicIslandState CurrentState { get; set; }

    bool HasMultipleActiveItems { get; }

    int SelectedActiveIndex { get; }

    bool HasPreloadedItems { get; }

    void Register(IDynamicIslandItem item);

    void Unregister(string id);

    void Activate(string id, DynamicIslandState? targetState = null);

    void Deactivate(string id);

    void SwitchTo(string id, DynamicIslandState? targetState = null);

    void SwitchTo(IDynamicIslandItem item, DynamicIslandState? targetState = null);

    void SwitchToIndex(int index);

    void ActivatePreloaded(DynamicIslandState targetState = DynamicIslandState.Expanded);

    void CycleNext();

    Task ShowTransientAsync(
        string id,
        DynamicIslandState state,
        TimeSpan duration,
        CancellationToken cancellationToken = default
    );
}
