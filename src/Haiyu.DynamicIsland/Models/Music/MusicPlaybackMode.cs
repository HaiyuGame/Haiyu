namespace Haiyu.DynamicIsland.Models.Music;

/// <summary>
/// 音乐播放器播放顺序模式。
/// </summary>
public enum MusicPlaybackMode
{
    /// <summary>
    /// 列表顺序循环播放。
    /// </summary>
    Sequence = 0,

    /// <summary>
    /// 列表随机播放。
    /// </summary>
    Shuffle = 1,

    /// <summary>
    /// 单曲循环播放。
    /// </summary>
    SingleLoop = 2,
}
