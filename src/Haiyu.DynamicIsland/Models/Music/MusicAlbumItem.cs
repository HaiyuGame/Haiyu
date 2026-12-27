namespace Haiyu.DynamicIsland.Models.Music;

/// <summary>
/// 灵动岛音乐拓展视图专辑下拉框显示项（包含封面缩略图与曲目数）。
/// </summary>
public sealed partial class MusicAlbumItem : ObservableObject
{
    public MusicAlbumItem(Album album, Color accentColor, string glyph, bool isAllAlbums = false)
    {
        Album = album;
        AccentColor = accentColor;
        Glyph = glyph;
        IsAllAlbums = isAllAlbums;
    }

    public Album Album { get; }

    /// <summary>
    /// 是否为表示当前分类全部曲目的合成选项。
    /// </summary>
    public bool IsAllAlbums { get; }

    public MusicSourceId Source => Album.Source;

    public int Id => Album.Id;

    public string Name => Album.Name;

    public string? CoverPath => Album.CoverPath;

    public string TrackCountLabel => $"{Album.TrackCount} 首";

    public Color AccentColor { get; }

    public string Glyph { get; }

    [ObservableProperty]
    public partial ImageSource? CoverImage { get; set; }

    /// <summary>
    /// 创建位于专辑下拉框顶部的「全部曲目」合成选项。
    /// </summary>
    public static MusicAlbumItem CreateAllTracksItem(
        MusicSourceId source,
        int totalTrackCount,
        Color accentColor
    )
    {
        var album = new Album
        {
            Source = source,
            Id = 0,
            Name = "全部曲目",
            TrackCount = totalTrackCount,
            CoverPath = null,
        };
        return new MusicAlbumItem(album, accentColor, "\uE8FD", isAllAlbums: true);
    }
}
