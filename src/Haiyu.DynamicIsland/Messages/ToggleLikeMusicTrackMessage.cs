using Haiyu.DynamicIsland.Models.Music;

namespace Haiyu.DynamicIsland.Messages;

/// <summary>
/// 切换音乐曲目收藏状态消息（用于 <c>DataTemplate</c> 内解耦通知 <c>MusicIslandItemViewModel</c>）。
/// </summary>
public sealed record ToggleLikeMusicTrackMessage(MusicTrackItem TrackItem);
