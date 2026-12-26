namespace Haiyu.DynamicIsland.Helpers;

/// <summary>
/// 灵动岛专用的有界 UI 线程 <see cref="SolidColorBrush"/> 缓存，
/// 避免在 x:Bind 转换函数与主题刷新中反复分配托管与 WinRT 画刷对象。
/// </summary>
internal static class DynamicIslandBrushCache
{
    private const int MaxEntries = 64;

    [ThreadStatic]
    private static Dictionary<uint, SolidColorBrush>? _cache;

    public static SolidColorBrush Get(Color color)
    {
        var cache = _cache ??= new Dictionary<uint, SolidColorBrush>();
        uint key = ((uint)color.A << 24)
            | ((uint)color.R << 16)
            | ((uint)color.G << 8)
            | color.B;

        if (cache.TryGetValue(key, out var existing))
        {
            return existing;
        }

        if (cache.Count >= MaxEntries)
        {
            cache.Clear();
        }

        var brush = new SolidColorBrush(color);
        cache[key] = brush;
        return brush;
    }
}
