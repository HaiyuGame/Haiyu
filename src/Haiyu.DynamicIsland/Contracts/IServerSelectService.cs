using Waves.Core.Models;
using Waves.Core.Models.Enums;

namespace Haiyu.DynamicIsland.Contracts;

/// <summary>
/// 灵动岛区服选择胶囊的业务服务契约。
/// </summary>
public interface IServerSelectService
{
    /// <summary>
    /// 获取指定游戏类型对应的区服列表。
    /// </summary>
    IReadOnlyList<ServerDisplay> GetServers(GameType gameType);

    /// <summary>
    /// 获取指定游戏类型的本地化显示名称。
    /// </summary>
    string GetGameDisplayName(GameType gameType);

    /// <summary>
    /// 获取区服对应的本地化副标题描述。
    /// </summary>
    string GetRegionSubtitle(ServerDisplay server);

    /// <summary>
    /// 获取当前游戏与区服对应的本地图标资源 URI。
    /// </summary>
    string GetGameIconUri(GameType gameType, ServerDisplay? server);

    /// <summary>
    /// 按需异步获取区服卡片背景缩略图 URL（带缓存）。
    /// </summary>
    Task<string?> GetPreviewImageUrlAsync(ServerDisplay server, CancellationToken cancellationToken = default);
}
