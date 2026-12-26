namespace Haiyu.DynamicIsland.Models.Music;

/// <summary>
/// 音乐展开胶囊背景音频可视化模式。
/// </summary>
public enum MusicVisualizerMode
{
    /// <summary>
    /// 关闭背景可视化。
    /// </summary>
    Off = 0,

    /// <summary>
    /// 对称镜像柱状图。
    /// </summary>
    MirrorBars = 1,

    /// <summary>
    /// 居中扇形饼图。
    /// </summary>
    Fan = 2,

    /// <summary>
    /// 对称流光波浪。
    /// </summary>
    Wave = 3,

    /// <summary>
    /// 中心呼吸光环。
    /// </summary>
    RingWave = 4,
}
