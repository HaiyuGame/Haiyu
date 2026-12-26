namespace Haiyu.DynamicIsland.Contracts;

/// <summary>
/// 灵动岛轻量协调器契约。
/// 随窗口作用域存活，仅负责监听外部消息并按需 <c>Acquire</c> / <c>Release</c> 懒加载胶囊，
/// 本身不持有胶囊 ViewModel 或业务服务实例。
/// </summary>
public interface IDynamicIslandCoordinator : IDisposable
{
}
