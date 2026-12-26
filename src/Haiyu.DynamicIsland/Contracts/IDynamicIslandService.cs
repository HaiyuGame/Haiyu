using System.ComponentModel;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Models;

namespace Haiyu.DynamicIsland.Contracts;

/// <summary>
/// 负责 <see cref="IDynamicIslandItem"/> 的注册、懒加载描述符管理、优先级排序、切换与释放调度，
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

    void RegisterDescriptor(DynamicIslandCapsuleDescriptor descriptor);

    void Unregister(string id);

    /// <summary>
    /// 按需获取胶囊实例；若尚未实例化且存在对应懒加载描述符，则在独立子作用域中创建。
    /// </summary>
    TCapsule? Acquire<TCapsule>(string id)
        where TCapsule : class, IDynamicIslandItem;

    /// <summary>
    /// 仅获取当前已实例化的胶囊，不会触发懒加载创建。
    /// </summary>
    TCapsule? GetLoaded<TCapsule>(string id)
        where TCapsule : class, IDynamicIslandItem;

    void Activate(string id, DynamicIslandState? targetState = null);

    void Deactivate(string id);

    /// <summary>
    /// 彻底移除活跃胶囊并释放其 ViewModel 与独立子作用域（保留元数据描述符供下次懒加载重建）。
    /// </summary>
    void Release(string id);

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
