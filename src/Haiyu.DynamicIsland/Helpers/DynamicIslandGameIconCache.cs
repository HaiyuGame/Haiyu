using Haiyu.DynamicIsland.Models.Music;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Haiyu.DynamicIsland.Helpers;

/// <summary>
/// 灵动岛游戏图标 <see cref="BitmapImage"/> 轻量缓存（仅限 UI 线程访问）。
/// 复用固定尺寸解码图标，避免切换歌曲或展开列表时重复解码图片。
/// </summary>
public static class DynamicIslandGameIconCache
{
    private static readonly Dictionary<string, BitmapImage> UriCache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource Get(MusicSourceId source) =>
        GetByUri(MusicSourceRegistry.GetIconUri(source));

    /// <summary>
    /// 按资源 URI 获取缓存的游戏图标（32px 逻辑解码，仅限 UI 线程访问）。
    /// </summary>
    public static ImageSource GetByUri(string iconUri)
    {
        string key = string.IsNullOrWhiteSpace(iconUri)
            ? "ms-appx:///Assets/applogo.png"
            : iconUri.Trim();

        if (UriCache.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var bitmap = new BitmapImage
        {
            DecodePixelType = DecodePixelType.Logical,
            DecodePixelWidth = 32,
            UriSource = new Uri(key),
        };

        UriCache[key] = bitmap;
        return bitmap;
    }
}
