using Haiyu.DynamicIsland.Models.Music;

namespace Haiyu.DynamicIsland.Messages;

/// <summary>
/// 选中音乐分类芯片消息（用于 <c>DataTemplate</c> 内解耦通知 <c>MusicIslandItemViewModel</c>）。
/// </summary>
public sealed record SelectMusicCategoryMessage(MusicCategoryItem CategoryItem);
