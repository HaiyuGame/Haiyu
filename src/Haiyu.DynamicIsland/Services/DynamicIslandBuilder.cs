using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Models;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Services;

/// <summary>
/// 用于向应用 DI 容器注册灵动岛胶囊的流式构建器。
/// 支持急加载注册（<c>AddCapsule</c>）与懒加载元数据注册（<c>AddLazyCapsule</c>），
/// 懒加载胶囊仅在需要显示时于独立子 <see cref="IServiceScope"/> 中实例化，离开时彻底销毁释放内存。
/// </summary>
public sealed class DynamicIslandBuilder
{
    public IServiceCollection Services { get; }

    public DynamicIslandBuilder(IServiceCollection services)
    {
        Services = services;
    }

    /// <summary>
    /// 急加载注册胶囊 ViewModel（随窗口作用域立即创建）。
    /// </summary>
    public DynamicIslandBuilder AddCapsule<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TCapsule>()
        where TCapsule : class, IDynamicIslandItem
    {
        Services.AddScoped<TCapsule>();
        Services.AddScoped<IDynamicIslandItem>(sp => sp.GetRequiredService<TCapsule>());
        return this;
    }

    /// <summary>
    /// 急加载注册胶囊业务服务接口与胶囊 ViewModel（随窗口作用域立即创建）。
    /// </summary>
    public DynamicIslandBuilder AddCapsule<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TCapsule,
        TService,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TServiceImpl>()
        where TCapsule : class, IDynamicIslandItem
        where TService : class
        where TServiceImpl : class, TService
    {
        Services.AddScoped<TService, TServiceImpl>();
        return AddCapsule<TCapsule>();
    }

    /// <summary>
    /// 懒加载注册胶囊元数据描述符：启动时不实例化胶囊 ViewModel，
    /// 仅在 <see cref="IDynamicIslandService.Acquire{TCapsule}"/> 或 <see cref="IDynamicIslandService.Activate"/> 时按需创建，
    /// 停用/释放时彻底移除并回收内存。
    /// </summary>
    public DynamicIslandBuilder AddLazyCapsule<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TCapsule>(
        string id,
        string kind,
        DynamicIslandPriority priority = DynamicIslandPriority.Media,
        bool isPreloaded = false,
        IReadOnlyCollection<string>? visibleScopes = null,
        IReadOnlyCollection<string>? hiddenScopes = null,
        DynamicIslandOutsideScopePolicy outsideScopePolicy = DynamicIslandOutsideScopePolicy.Suppress
    )
        where TCapsule : class, IDynamicIslandItem
    {
        Services.AddSingleton(
            new DynamicIslandCapsuleDescriptor
            {
                Id = id,
                Kind = kind,
                Priority = priority,
                IsPreloaded = isPreloaded,
                VisibleScopes = visibleScopes,
                HiddenScopes = hiddenScopes,
                OutsideScopePolicy = outsideScopePolicy,
                Factory = static (sp, islandService) =>
                    ActivatorUtilities.CreateInstance<TCapsule>(sp, islandService),
            }
        );
        return this;
    }

    /// <summary>
    /// 注册胶囊
    /// </summary>
    /// <typeparam name="TCapsule"></typeparam>
    /// <typeparam name="TService"></typeparam>
    /// <typeparam name="TServiceImpl"></typeparam>
    /// <param name="id"></param>
    /// <param name="kind"></param>
    /// <param name="priority"></param>
    /// <param name="isPreloaded"></param>
    /// <returns></returns>
    public DynamicIslandBuilder AddLazyCapsule<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TCapsule,
        TService,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TServiceImpl>(
        string id,
        string kind,
        DynamicIslandPriority priority = DynamicIslandPriority.Media,
        bool isPreloaded = false,
        IReadOnlyCollection<string>? visibleScopes = null,
        IReadOnlyCollection<string>? hiddenScopes = null,
        DynamicIslandOutsideScopePolicy outsideScopePolicy = DynamicIslandOutsideScopePolicy.Suppress
    )
        where TCapsule : class, IDynamicIslandItem
        where TService : class
        where TServiceImpl : class, TService
    {
        Services.AddScoped<TService, TServiceImpl>();
        return AddLazyCapsule<TCapsule>(
            id,
            kind,
            priority,
            isPreloaded,
            visibleScopes,
            hiddenScopes,
            outsideScopePolicy
        );
    }

    /// <summary>
    /// 注册轻量级窗口作用域协调器，用于监听外部消息并触发懒加载胶囊的创建与释放。
    /// </summary>
    public DynamicIslandBuilder AddCoordinator<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TCoordinator>()
        where TCoordinator : class, IDynamicIslandCoordinator
    {
        Services.AddScoped<IDynamicIslandCoordinator, TCoordinator>();
        return this;
    }
}
