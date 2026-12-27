using Haiyu.DynamicIsland.Models.Music;

namespace Haiyu.DynamicIsland.Messages;

/// <summary>
/// 按需懒加载专辑封面的弱引用消息（由列表容器可见性变化行为发出）。
/// </summary>
public sealed record RequestMusicCoverMessage(MusicSourceId Source, string CoverPath);
