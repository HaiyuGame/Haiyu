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
    /// 可选页面作用域白名单；为空或未指定时默认对全部页面可见（除非命中 <see cref="HiddenScopes"/>）。
    /// </summary>
    public IReadOnlyCollection<string>? VisibleScopes { get; init; }

    /// <summary>
    /// 可选页面作用域黑名单；命中时胶囊在该页面自动避让隐藏（优先级高于 <see cref="VisibleScopes"/>）。
    /// </summary>
    public IReadOnlyCollection<string>? HiddenScopes { get; init; }

    /// <summary>
    /// 胶囊超出允许页面作用域时的处理策略（默认暂隐保留后台状态）。
    /// </summary>
    public DynamicIslandOutsideScopePolicy OutsideScopePolicy { get; init; } =
        DynamicIslandOutsideScopePolicy.Suppress;

    /// <summary>
    /// 在独立子 <see cref="IServiceScope"/> 中按需实例化胶囊的工厂委托。
    /// </summary>
    public required Func<IServiceProvider, IDynamicIslandService, IDynamicIslandItem> Factory { get; init; }

    /// <summary>
    /// 判断该胶囊在指定页面作用域下是否允许展示。
    /// </summary>
    public bool IsAllowedInScope(string? scopeKey)
    {
        if (HiddenScopes is { Count: > 0 } && !string.IsNullOrEmpty(scopeKey))
        {
            foreach (var hidden in HiddenScopes)
            {
                if (string.Equals(hidden, scopeKey, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
        }

        if (VisibleScopes is { Count: > 0 })
        {
            if (string.IsNullOrEmpty(scopeKey))
            {
                return false;
            }

            foreach (var visible in VisibleScopes)
            {
                if (string.Equals(visible, scopeKey, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        return true;
    }
}
