using Haiyu.Guide.Contracts;
using Haiyu.Guide.ViewModels;

namespace Haiyu.Guide.Services;

/// <summary>
/// 操作指引框架依赖注入扩展。
/// </summary>
public static class GuideServiceCollectionExtensions
{
    /// <summary>
    /// 将操作指引服务与宿主 ViewModel 以 <c>Scoped</c> 生命周期注册到容器，
    /// 与 <c>ShellWindowContext</c> 绑定并在窗口关闭时彻底释放。
    /// </summary>
    public static IServiceCollection AddGuide(
        this IServiceCollection services,
        Action<GuideBuilder>? configure = null
    )
    {
        services.AddSingleton<IGuideAnchorRegistry>(GuideAnchorRegistry.Shared);
        services.AddScoped<IGuideService, GuideService>();
        services.AddScoped<GuideHostViewModel>();
        configure?.Invoke(new GuideBuilder(services));
        return services;
    }
}
