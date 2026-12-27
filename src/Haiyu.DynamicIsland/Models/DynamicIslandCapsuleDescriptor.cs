using Haiyu.DynamicIsland.Contracts;

namespace Haiyu.DynamicIsland.Models;

/// <summary>
/// 灵动岛胶囊懒加载元数据描述符。
/// 应用启动时仅保存轻量的元数据与工厂委托，不提前实例化胶囊 ViewModel 或其业务服务。
/// </summary>
public sealed class DynamicIslandCapsuleDescriptor
{
    public required string Id { get; init; }

    public required string Kind { get; init; }

    public DynamicIslandPriority Priority { get; init; } = DynamicIslandPriority.Media;

    /// <summary>
    /// 是否挂载到待机同心圆点预载列表中。
    /// </summary>
    public bool IsPreloaded { get; init; }

    /// <summary>
    /// 在独立子 <see cref="IServiceScope"/> 中按需实例化胶囊的工厂委托。
    /// </summary>
    public required Func<IServiceProvider, IDynamicIslandService, IDynamicIslandItem> Factory { get; init; }
}
