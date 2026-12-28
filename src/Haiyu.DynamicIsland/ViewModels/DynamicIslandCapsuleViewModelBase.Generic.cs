using Haiyu.DynamicIsland.Contracts;

namespace Haiyu.DynamicIsland.ViewModels;

/// <summary>
/// 带业务服务接口自动注入的灵动岛胶囊 ViewModel 泛型基类。
/// 子类同时获得 <see cref="DynamicIslandCapsuleViewModelBase.IslandService"/> 与业务接口 <typeparamref name="TService"/>。
/// </summary>
public abstract partial class DynamicIslandCapsuleViewModelBase<TService> : DynamicIslandCapsuleViewModelBase
    where TService : class
{
    protected DynamicIslandCapsuleViewModelBase(
        IDynamicIslandService islandService,
        TService service
    )
        : base(islandService)
    {
        Service = service ?? throw new ArgumentNullException(nameof(service));
    }

    protected TService Service { get; }
}
