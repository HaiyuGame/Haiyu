using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Services;

/// <summary>
/// 用于向应用 DI 容器注册灵动岛胶囊的流式构建器。
/// 所有胶囊以 <c>Scoped</c> 生命周期注册，与 <c>ShellWindowContext</c> 的 <see cref="IServiceScope"/> 保持一致，
/// 并在 <c>ShellPage</c> 关闭时自动释放。
/// </summary>
public sealed class DynamicIslandBuilder
{
    public IServiceCollection Services { get; }

    public DynamicIslandBuilder(IServiceCollection services)
    {
        Services = services;
    }

    /// <summary>
    /// 将胶囊 ViewModel 注册为作用域服务，同时以 <see cref="IDynamicIslandItem"/> 接口暴露，
    /// 使 <see cref="DynamicIslandHostViewModel"/> 能在每个窗口作用域内自动发现并注册该胶囊。
    /// </summary>
    public DynamicIslandBuilder AddCapsule<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TCapsule>()
        where TCapsule : class, IDynamicIslandItem
    {
        Services.AddScoped<TCapsule>();
        Services.AddScoped<IDynamicIslandItem>(sp => sp.GetRequiredService<TCapsule>());
        return this;
    }
}

public static class DynamicIslandServiceCollectionExtensions
{
    /// <summary>
    /// 将灵动岛调度服务、宿主 ViewModel 及预载胶囊统一以 <c>Scoped</c> 注册到 <paramref name="services"/>，
    /// 与 <c>ShellWindowContext</c> 生命周期绑定，确保 <c>ShellPage</c> 关闭时完整释放无内存泄漏。
    /// </summary>
    public static IServiceCollection AddDynamicIsland(
        this IServiceCollection services,
        Action<DynamicIslandBuilder>? configure = null
    )
    {
        services.AddScoped<IDynamicIslandService, DynamicIslandService>();
        services.AddScoped<DynamicIslandHostViewModel>();
        configure?.Invoke(new DynamicIslandBuilder(services));
        return services;
    }
}
