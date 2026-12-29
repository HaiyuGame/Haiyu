using Haiyu.Guide.Contracts;
using Haiyu.Guide.Models;

namespace Haiyu.Guide.Services;

/// <summary>
/// 向 DI 容器注册操作指引流程与持久化适配器的流式构建器。
/// </summary>
public sealed class GuideBuilder
{
    public IServiceCollection Services { get; }

    public GuideBuilder(IServiceCollection services)
    {
        Services = services;
    }

    /// <summary>
    /// 直接注册一个静态指引流程。
    /// </summary>
    public GuideBuilder AddFlow(GuideFlowDescriptor flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        Services.AddSingleton<IGuideFlowProvider>(new StaticGuideFlowProvider(flow));
        return this;
    }

    /// <summary>
    /// 注册自定义指引流程提供者。
    /// </summary>
    public GuideBuilder AddFlowProvider<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TProvider
    >()
        where TProvider : class, IGuideFlowProvider
    {
        Services.AddSingleton<IGuideFlowProvider, TProvider>();
        return this;
    }

    /// <summary>
    /// 注册已读状态持久化实现。
    /// </summary>
    public GuideBuilder UsePersistence<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TPersistence
    >()
        where TPersistence : class, IGuidePersistence
    {
        Services.AddSingleton<IGuidePersistence, TPersistence>();
        return this;
    }

    private sealed class StaticGuideFlowProvider(GuideFlowDescriptor flow) : IGuideFlowProvider
    {
        public IEnumerable<GuideFlowDescriptor> GetFlows() => [flow];
    }
}
