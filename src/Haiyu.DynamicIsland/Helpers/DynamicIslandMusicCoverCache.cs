using Microsoft.UI.Xaml.Media.Imaging;

namespace Haiyu.DynamicIsland.Helpers;

/// <summary>
/// 灵动岛音乐专辑封面有界 LRU <see cref="BitmapImage"/> 缓存（仅限 UI 线程访问）。
/// 区分缩略图档（64px，上限 40 张）与展开大图档（128px，上限 16 张），严格控制内存与显存占用。
/// </summary>
public static class DynamicIslandMusicCoverCache
{
    private const int ThumbnailDecodeWidth = 64;
    private const int HeroDecodeWidth = 128;
    private const int MaxThumbnailEntries = 40;
    private const int MaxHeroEntries = 16;

    private static readonly LruImageCache ThumbnailCache = new(ThumbnailDecodeWidth, MaxThumbnailEntries);
    private static readonly LruImageCache HeroCache = new(HeroDecodeWidth, MaxHeroEntries);

    /// <summary>
    /// 从本地磁盘缓存文件获取或解码对应档位的封面图片。
    /// </summary>
    public static ImageSource? GetOrCreate(string cacheKey, string localFilePath, bool isHero)
    {
        if (string.IsNullOrWhiteSpace(cacheKey)
            || string.IsNullOrWhiteSpace(localFilePath)
            || !File.Exists(localFilePath))
        {
            return null;
        }

        var bucket = isHero ? HeroCache : ThumbnailCache;
        return bucket.GetOrCreate(cacheKey, localFilePath);
    }

    /// <summary>
    /// 尝试从内存缓存直接读取已解码的封面图片（不触发磁盘解码）。
    /// </summary>
    public static ImageSource? TryGet(string cacheKey, bool isHero)
    {
        if (string.IsNullOrWhiteSpace(cacheKey))
        {
            return null;
        }

        var bucket = isHero ? HeroCache : ThumbnailCache;
        return bucket.TryGet(cacheKey);
    }

    /// <summary>
    /// 清空全部内存封面缓存。
    /// </summary>
    public static void Clear()
    {
        ThumbnailCache.Clear();
        HeroCache.Clear();
    }

    private sealed class LruImageCache
    {
        private readonly int _decodeWidth;
        private readonly int _capacity;
        private readonly Dictionary<string, LinkedListNode<CacheEntry>> _map = new(StringComparer.Ordinal);
        private readonly LinkedList<CacheEntry> _lru = new();

        public LruImageCache(int decodeWidth, int capacity)
        {
            _decodeWidth = decodeWidth;
            _capacity = capacity;
        }

        public ImageSource? TryGet(string key)
        {
            if (!_map.TryGetValue(key, out var node))
            {
                return null;
            }

            _lru.Remove(node);
            _lru.AddFirst(node);
            return node.Value.Image;
        }

        public ImageSource GetOrCreate(string key, string localFilePath)
        {
            if (TryGet(key) is { } existing)
            {
                return existing;
            }

            var bitmap = new BitmapImage
            {
                DecodePixelType = DecodePixelType.Logical,
                DecodePixelWidth = _decodeWidth,
                CreateOptions = BitmapCreateOptions.IgnoreImageCache,
                UriSource = new Uri(localFilePath, UriKind.Absolute),
            };

            var entry = new CacheEntry(key, bitmap);
            var node = _lru.AddFirst(entry);
            _map[key] = node;

            while (_map.Count > _capacity && _lru.Last is { } tail)
            {
                _lru.RemoveLast();
                _map.Remove(tail.Value.Key);
            }

            return bitmap;
        }

        public void Clear()
        {
            _map.Clear();
            _lru.Clear();
        }
    }

    private readonly record struct CacheEntry(string Key, BitmapImage Image);
}
