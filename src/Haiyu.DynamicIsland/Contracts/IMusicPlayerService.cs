using Haiyu.DynamicIsland.Models.Music;
using Windows.Media.Playback;

namespace Haiyu.DynamicIsland.Contracts;

/// <summary>
/// 音乐后台播放服务契约。
/// </summary>
public interface IMusicPlayerService : IAsyncDisposable, IDisposable
{
    MediaPlayer? MediaPlayer { get; }

    MusicSchema? CurrentSchema { get; }

    MusicTrack? CurrentTrack { get; }

    long CurrentPlayerId { get; }

    bool IsPlaying { get; }

    bool IsLoading { get; }

    bool IsShuffle { get; set; }

    MusicPlaybackMode PlaybackMode { get; set; }

    MusicVisualizerMode VisualizerMode { get; set; }

    IReadOnlyCollection<long> FavoriteTrackIds { get; }

    long LastTrackId { get; }

    int LastAlbumId { get; }

    bool IsMuted { get; set; }

    double Volume { get; set; }

    TimeSpan Position { get; }

    TimeSpan Duration { get; }

    event EventHandler<MusicTrack?>? CurrentTrackChanged;

    event EventHandler<bool>? PlaybackStateChanged;

    event EventHandler? PlaylistChanged;

    event EventHandler<string>? PlaybackError;

    event EventHandler<MusicPlaybackMode>? PlaybackModeChanged;

    event EventHandler<MusicVisualizerMode>? VisualizerModeChanged;

    event EventHandler? FavoritesChanged;

    event EventHandler? PreferencesChanged;

    Task InitClientAsync();

    Task<MusicSchema?> GetMusicSchema();

    ObservableCollection<MusicTrack> GetTracks();

    bool IsFavorite(long trackId);

    Task<bool> ToggleFavoriteAsync(long trackId);

    void AddMusicPlayerItem(MusicTrack musicTrack);

    void AddMusicPlayerItems(IEnumerable<MusicTrack> tracks, bool clearExisting = false);

    void RemoveMusicPlayerItem(string trackId);

    void ClearPlaylist();

    Task PlayTrackAsync(long trackId, CancellationToken cancellationToken = default);

    Task PlayTrackAsync(MusicTrack track, CancellationToken cancellationToken = default);

    Task NextAsync();

    Task PreviousAsync();

    Task PlayTask();

    Task PauseTask();

    void Seek(TimeSpan position);

    void SetSpectrumConsumerActive(bool active);

    bool TryCopySpectrumBands(Span<float> destination);
}
