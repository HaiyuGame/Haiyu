using Haiyu.DynamicIsland.Controls;

namespace Haiyu.DynamicIsland.Contracts;

/// <summary>
/// 可挂载到灵动岛中的纯业务/状态契约接口。
/// 有意不包含任何 UI 类型（如 <see cref="UIElement"/>、<see cref="DataTemplate"/>）及布局尺寸配置。
/// </summary>
public interface IDynamicIslandItem
{
    string Id { get; }

    /// <summary>
    /// 内容类型标识键，供内容层 AOT 安全的 <see cref="DataTemplateSelector"/> 分发模板。
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// 多个胶囊同时活跃时，数值越高优先级越高。
    /// </summary>
    int Priority { get; }

    bool IsActive { get; }

    bool CanExtend { get; }

    Color? AccentColor { get; }

    /// <summary>
    /// 是否作为预载胶囊注册，以便在待机状态下点击同心圆点时被自动激活。
    /// </summary>
    bool IsPreloaded => true;

    void OnIslandStateChanged(DynamicIslandState state);

    void OnActivated() { }

    void OnDeactivated() { }
}
