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

    /// <summary>
    /// 通过 DI 容器注入的当前胶囊业务服务接口实例。
    /// </summary>
    protected TService Service { get; }
}
