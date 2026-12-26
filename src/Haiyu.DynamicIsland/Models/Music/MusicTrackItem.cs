namespace Haiyu.DynamicIsland.Models.Music;

/// <summary>
/// 灵动岛音乐播放队列中的单个曲目显示项。
/// </summary>
public sealed partial class MusicTrackItem : ObservableObject
{
    public MusicTrackItem(MusicTrack track, string subtitle, Color accentColor, string glyph)
    {
        Track = track;
        Subtitle = subtitle;
        AccentColor = accentColor;
        Glyph = glyph;
    }

    public MusicTrack Track { get; }

    public string Title => Track.Title;

    public string Subtitle { get; }

    public string DurationLabel => Track.DurationLabel;

    public Color AccentColor { get; }

    public string Glyph { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentVisibility))]
    public partial bool IsCurrent { get; set; }

    public Visibility CurrentVisibility => IsCurrent ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LikeGlyph), nameof(LikeToolTip))]
    public partial bool IsLiked { get; set; }

    public string LikeGlyph => IsLiked ? "\uEB52" : "\uEB51";

    public string LikeToolTip => IsLiked ? "取消喜欢" : "喜欢";
}
