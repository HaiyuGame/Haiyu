using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Microsoft.UI.Dispatching;

namespace Haiyu.DynamicIsland.ViewModels;

public sealed class MusicTrackSample
{
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string Album { get; init; }
    public required int DurationSeconds { get; init; }
    public required Color AccentColor { get; init; }
    public required string Glyph { get; init; }
    public required string DurationLabel { get; init; }
}

/// <summary>
/// 音乐胶囊示例 ViewModel（仅用于 UI 演示，未接入真实音频或 SMTC 服务）。
/// 后续就绪时直接将定时器与命令替换为真实播放器服务即可。
/// </summary>
public sealed partial class MusicIslandItemViewModel : ObservableObject, IDynamicIslandItem, IDisposable
{
    private readonly IDynamicIslandService _service;
    private readonly DispatcherQueue _dispatcherQueue;
    private DispatcherQueueTimer? _timer;
    private int _trackIndex;
    private bool _isActive;
    private bool _disposed;

    public string Id => "music";
    public string Kind => "music";
    public int Priority => 10;
    public bool CanExtend => true;
    public bool IsActive => _isActive;

    public ObservableCollection<MusicTrackSample> Tracks { get; }

    public MusicIslandItemViewModel(IDynamicIslandService service)
    {
        _service = service;
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        Tracks =
        [
            new MusicTrackSample
            {
                Title = "旧梦凋零的百合",
                Artist = "鸣潮 · Resonance of Withered Lilies",
                Album = "Solaris-3 Echoes",
                DurationSeconds = 222,
                AccentColor = Color.FromArgb(0xFF, 0x8B, 0x5C, 0xF6),
                Glyph = "\uE8D6",
                DurationLabel = "03:42",
            },
            new MusicTrackSample
            {
                Title = "Saving Light",
                Artist = "Wuthering Waves OST",
                Album = "Tide & Memory",
                DurationSeconds = 228,
                AccentColor = Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8),
                Glyph = "\uEC4F",
                DurationLabel = "03:48",
            },
            new MusicTrackSample
            {
                Title = "Narwhal (Remix)",
                Artist = "Vanguard Sound",
                Album = "Punishing: Gray Raven",
                DurationSeconds = 196,
                AccentColor = Color.FromArgb(0xFF, 0xF4, 0x3F, 0x5E),
                Glyph = "\uE7F6",
                DurationLabel = "03:16",
            },
            new MusicTrackSample
            {
                Title = "彼岸潮声",
                Artist = "Black Shores Ensemble",
                Album = "Moonlit Courtyard",
                DurationSeconds = 212,
                AccentColor = Color.FromArgb(0xFF, 0x10, 0xB9, 0x81),
                Glyph = "\uE90B",
                DurationLabel = "03:32",
            },
        ];

        _service.PropertyChanged += OnServicePropertyChanged;

        ApplyTrack(0);
    }

    private void OnServicePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IDynamicIslandService.HasMultipleActiveItems))
        {
            OnPropertyChanged(nameof(HasMultipleActive));
        }
    }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Artist { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Album { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrentGlyph { get; set; } = "\uE8D6";

    [ObservableProperty]
    public partial Color? AccentColor { get; set; }

    [ObservableProperty]
    public partial int PositionSeconds { get; set; }

    [ObservableProperty]
    public partial int DurationSeconds { get; set; } = 228;

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial bool IsLiked { get; set; }

    [ObservableProperty]
    public partial bool IsShuffle { get; set; }

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool IsExtended { get; set; }

    [ObservableProperty]
    public partial double Volume { get; set; } = 72;

    [ObservableProperty]
    public partial MusicTrackSample? SelectedTrack { get; set; }

    public bool HasMultipleActive => _service.HasMultipleActiveItems;

    public string PositionText => FormatSeconds(PositionSeconds);

    public string DurationText => FormatSeconds(DurationSeconds);

    public double ProgressPercent =>
        DurationSeconds > 0 ? Math.Clamp(PositionSeconds * 100.0 / DurationSeconds, 0.0, 100.0) : 0.0;

    public string PlayPauseGlyph => IsPlaying ? "\uE769" : "\uE768";

    public string LikeGlyph => IsLiked ? "\uEB52" : "\uEB51";

    public string MuteGlyph => IsMuted ? "\uE74F" : "\uE767";

    partial void OnPositionSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(PositionText));
        OnPropertyChanged(nameof(ProgressPercent));
    }

    partial void OnDurationSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(ProgressPercent));
    }

    partial void OnIsPlayingChanged(bool value)
    {
        OnPropertyChanged(nameof(PlayPauseGlyph));
        UpdateTimer();
    }

    partial void OnIsLikedChanged(bool value) => OnPropertyChanged(nameof(LikeGlyph));

    partial void OnIsMutedChanged(bool value) => OnPropertyChanged(nameof(MuteGlyph));

    internal void SetActiveFlag(bool active)
    {
        if (_isActive == active)
        {
            return;
        }

        _isActive = active;
        OnPropertyChanged(nameof(IsActive));
        if (active)
        {
            IsPlaying = true;
        }
        else
        {
            IsPlaying = false;
            IsExtended = false;
        }
    }

    public bool IsPreloaded => true;

    public void OnActivated() => SetActiveFlag(true);

    public void OnDeactivated() => SetActiveFlag(false);

    public void OnIslandStateChanged(DynamicIslandState state)
    {
        IsExtended = state == DynamicIslandState.Extended;
        OnPropertyChanged(nameof(HasMultipleActive));
    }

    [RelayCommand]
    private void TogglePlayPause()
    {
        IsPlaying = !IsPlaying;
    }

    [RelayCommand]
    private void PreviousTrack()
    {
        if (PositionSeconds > 4)
        {
            PositionSeconds = 0;
            return;
        }

        int prev = (_trackIndex - 1 + Tracks.Count) % Tracks.Count;
        ApplyTrack(prev);
    }

    [RelayCommand]
    private void NextTrack()
    {
        int next = IsShuffle && Tracks.Count > 1
            ? (_trackIndex + 1 + Random.Shared.Next(Tracks.Count - 1)) % Tracks.Count
            : (_trackIndex + 1) % Tracks.Count;
        ApplyTrack(next);
    }

    [RelayCommand]
    private void ToggleLike()
    {
        IsLiked = !IsLiked;
    }

    [RelayCommand]
    private void ToggleShuffle()
    {
        IsShuffle = !IsShuffle;
    }

    [RelayCommand]
    private void ToggleMute()
    {
        IsMuted = !IsMuted;
    }

    [RelayCommand]
    private void ToggleExtend()
    {
        _service.CurrentState = _service.CurrentState == DynamicIslandState.Extended
            ? DynamicIslandState.Expanded
            : DynamicIslandState.Extended;
    }

    [RelayCommand]
    private void SelectTrack(MusicTrackSample? track)
    {
        if (track is null)
        {
            return;
        }

        int idx = Tracks.IndexOf(track);
        if (idx >= 0)
        {
            ApplyTrack(idx);
            IsPlaying = true;
        }
    }

    [RelayCommand]
    private void SeekRelative(double percent)
    {
        if (DurationSeconds <= 0)
        {
            return;
        }

        PositionSeconds = (int)Math.Clamp(Math.Round(DurationSeconds * percent / 100.0), 0, DurationSeconds);
    }

    [RelayCommand]
    private void Collapse()
    {
        _service.CurrentState = DynamicIslandState.Compact;
    }

    [RelayCommand]
    private void CycleCapsule()
    {
        _service.CycleNext();
    }

    [RelayCommand]
    private void Close()
    {
        SetActiveFlag(false);
        _service.Deactivate(Id);
    }

    private void ApplyTrack(int index)
    {
        _trackIndex = index;
        var track = Tracks[index];
        SelectedTrack = track;
        Title = track.Title;
        Artist = track.Artist;
        Album = track.Album;
        DurationSeconds = track.DurationSeconds;
        PositionSeconds = 0;
        AccentColor = track.AccentColor;
        CurrentGlyph = track.Glyph;
    }

    private void UpdateTimer()
    {
        if (IsPlaying)
        {
            if (_timer is null)
            {
                _timer = _dispatcherQueue.CreateTimer();
                _timer.Interval = TimeSpan.FromSeconds(1);
                _timer.Tick += OnTimerTick;
            }
            if (!_timer.IsRunning)
            {
                _timer.Start();
            }
        }
        else
        {
            _timer?.Stop();
        }
    }

    private void OnTimerTick(DispatcherQueueTimer sender, object args)
    {
        if (PositionSeconds + 1 >= DurationSeconds)
        {
            NextTrack();
        }
        else
        {
            PositionSeconds += 1;
        }
    }

    private static string FormatSeconds(int totalSeconds)
    {
        totalSeconds = Math.Max(0, totalSeconds);
        int mins = totalSeconds / 60;
        int secs = totalSeconds % 60;
        return $"{mins:D2}:{secs:D2}";
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _service.PropertyChanged -= OnServicePropertyChanged;
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
            _timer = null;
        }
    }
}
