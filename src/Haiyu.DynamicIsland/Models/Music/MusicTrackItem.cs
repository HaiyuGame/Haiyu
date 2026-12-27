using Haiyu.Controls;
using Haiyu.DynamicIsland.Messages;

namespace Haiyu.DynamicIsland.Models.Music;

/// <summary>
/// 灵动岛音乐播放队列中的单个曲目显示项。
/// 通过 <see cref="WeakReferenceMessenger"/> 派发收藏切换事件，避免持有外部 <c>ViewModel</c> 强引用。
/// </summary>
public sealed partial class MusicTrackItem : ObservableObject
{
    public MusicTrackItem(
        MusicTrack track,
        string subtitle,
        Color accentColor,
        string glyph,
        string? coverPath = null
    )
    {
        Track = track;
        Subtitle = subtitle;
        AccentColor = accentColor;
        Glyph = glyph;
        CoverPath = coverPath;
    }

    public MusicTrack Track { get; }

    public MusicSourceId Source => Track.Source;

    public string TrackKey => Track.TrackKey;

    public string Title => Track.Title;

    public string Subtitle { get; }

    public string DurationLabel => Track.DurationLabel;

    public Color AccentColor { get; }

    public string Glyph { get; }

    public string? CoverPath { get; }

    [ObservableProperty]
    public partial ImageSource? CoverImage { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentVisibility))]
    public partial bool IsCurrent { get; set; }

    public Visibility CurrentVisibility => IsCurrent ? Visibility.Visible : Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LikeGlyph), nameof(LikeToolTip))]
    public partial bool IsLiked { get; set; }

    public string LikeGlyph => IsLiked ? "\uEB52" : "\uEB51";

    public string LikeToolTip => IsLiked
        ? LanguageService.GetString("MusicCapsules_CancelLikeSong")
        : LanguageService.GetString("MusicCapsules_LikeSong");

    [RelayCommand]
    private void ToggleLike() =>
        WeakReferenceMessenger.Default.Send(new ToggleLikeMusicTrackMessage(this));
}
