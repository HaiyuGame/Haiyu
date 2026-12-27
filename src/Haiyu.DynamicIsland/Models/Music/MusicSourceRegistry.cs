namespace Haiyu.DynamicIsland.Models.Music;

/// <summary>
/// 音乐曲库来源元数据与复合键工具类。
/// </summary>
public static class MusicSourceRegistry
{
    public const string WuwaKey = "wuwa";
    public const string PunishKey = "punish";

    public const string WuwaBaseUrl = "https://fast.haiyu.party/waves-music";
    public const string PunishBaseUrl = "https://fast.haiyu.party/punish-music";

    public const string WuwaIconUri = "ms-appx:///Assets/GameIcons/global.ico";
    public const string PunishIconUri = "ms-appx:///Assets/GameIcons/pgr.ico";

    public const string WuwaDefaultAccentHex = "#38BDF8";
    public const string PunishDefaultAccentHex = "#EF4444";

    public static readonly Color WuwaDefaultAccent = Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8);
    public static readonly Color PunishDefaultAccent = Color.FromArgb(0xFF, 0xEF, 0x44, 0x44);

    /// <summary>
    /// 将来源枚举转为稳定字符串键。
    /// </summary>
    public static string ToKey(MusicSourceId source) =>
        source == MusicSourceId.Punish ? PunishKey : WuwaKey;

    /// <summary>
    /// 解析字符串来源键，无法识别时回退为鸣潮。
    /// </summary>
    public static MusicSourceId ParseKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return MusicSourceId.Wuwa;
        }

        string trimmed = key.Trim();
        if (trimmed.Equals(PunishKey, StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("pgr", StringComparison.OrdinalIgnoreCase))
        {
            return MusicSourceId.Punish;
        }

        return MusicSourceId.Wuwa;
    }

    /// <summary>
    /// 获取对应来源的 R2 资源基地址。
    /// </summary>
    public static string GetBaseUrl(MusicSourceId source) =>
        source == MusicSourceId.Punish ? PunishBaseUrl : WuwaBaseUrl;

    /// <summary>
    /// 获取对应来源的曲库清单地址。
    /// </summary>
    public static string GetCatalogUrl(MusicSourceId source) =>
        $"{GetBaseUrl(source)}/catalog.json";

    /// <summary>
    /// 获取对应来源的游戏图标资源路径。
    /// </summary>
    public static string GetIconUri(MusicSourceId source) =>
        source == MusicSourceId.Punish ? PunishIconUri : WuwaIconUri;

    /// <summary>
    /// 获取对应来源的默认主题强调色。
    /// </summary>
    public static Color GetDefaultAccent(MusicSourceId source) =>
        source == MusicSourceId.Punish ? PunishDefaultAccent : WuwaDefaultAccent;

    /// <summary>
    /// 解析最终强调色十六进制值；战双默认使用专属红色系以区分鸣潮蓝。
    /// </summary>
    public static string ResolveAccentHex(MusicSourceId source, string? albumAccentHex)
    {
        if (source == MusicSourceId.Punish)
        {
            if (string.IsNullOrWhiteSpace(albumAccentHex)
                || albumAccentHex.Trim().Equals(WuwaDefaultAccentHex, StringComparison.OrdinalIgnoreCase))
            {
                return PunishDefaultAccentHex;
            }

            return albumAccentHex.Trim();
        }

        return string.IsNullOrWhiteSpace(albumAccentHex)
            ? WuwaDefaultAccentHex
            : albumAccentHex.Trim();
    }

    /// <summary>
    /// 生成全局唯一的曲目复合键（"{source}:{trackId}"），避免多曲库 ID 冲突。
    /// </summary>
    public static string BuildTrackKey(MusicSourceId source, long trackId) =>
        $"{ToKey(source)}:{trackId}";

    /// <summary>
    /// 尝试解析曲目复合键。
    /// </summary>
    public static bool TryParseTrackKey(string? key, out MusicSourceId source, out long trackId)
    {
        source = MusicSourceId.Wuwa;
        trackId = 0;

        if (string.IsNullOrWhiteSpace(key))
        {
            return false;
        }

        int sep = key.IndexOf(':');
        if (sep <= 0 || sep >= key.Length - 1)
        {
            return false;
        }

        string sourcePart = key[..sep].Trim();
        string idPart = key[(sep + 1)..].Trim();
        if (!long.TryParse(idPart, out trackId) || trackId <= 0)
        {
            trackId = 0;
            return false;
        }

        if (sourcePart.Equals(PunishKey, StringComparison.OrdinalIgnoreCase)
            || sourcePart.Equals("pgr", StringComparison.OrdinalIgnoreCase))
        {
            source = MusicSourceId.Punish;
            return true;
        }

        if (sourcePart.Equals(WuwaKey, StringComparison.OrdinalIgnoreCase))
        {
            source = MusicSourceId.Wuwa;
            return true;
        }

        trackId = 0;
        return false;
    }
}
