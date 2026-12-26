namespace Waves.Core.Models;

/// <summary>
/// 游戏区服显示模型。
/// </summary>
public class ServerDisplay
{
    public string Display { get; set; } = string.Empty;

    public string Tag { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// 是否显示公告面板。
    /// </summary>
    public bool ShowCard { get; set; }
}
