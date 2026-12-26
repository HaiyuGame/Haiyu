using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.ViewModels;

namespace Haiyu.DynamicIsland.Services;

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
