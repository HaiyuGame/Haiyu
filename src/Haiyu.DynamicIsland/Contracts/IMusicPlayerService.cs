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

    MusicSourceId LastSource { get; }

    MusicSourceId CurrentSource { get; }

    string CurrentTrackKey { get; }

    IReadOnlyCollection<long> FavoriteTrackIds { get; }

    IReadOnlyCollection<string> FavoriteTrackKeys { get; }

    long LastTrackId { get; }

    int LastAlbumId { get; }

    bool IsMuted { get; set; }

    bool AutoPauseOnGameLaunch { get; set; }

    DateTime? SleepTimerEndUtc { get; }

    bool StopAfterCurrentTrack { get; }

    bool IsSleepTimerActive { get; }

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

    event EventHandler? SleepTimerChanged;

    void SetSleepTimer(TimeSpan? duration);

    void SetStopAfterCurrentTrack(bool enabled);

    void CancelSleepTimer();

    Task InitClientAsync();

    MusicSchema? GetCachedSchema(MusicSourceId source);

    Task<MusicSchema?> GetMusicSchema();

    Task<MusicSchema?> GetMusicSchemaAsync(
        MusicSourceId source,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    );

    ObservableCollection<MusicTrack> GetTracks();

    IReadOnlyList<long> GetFavoriteTrackIds(MusicSourceId source);

    bool IsFavorite(long trackId);

    bool IsFavorite(MusicSourceId source, long trackId);

    bool IsFavorite(MusicTrack track);

    Task<bool> ToggleFavoriteAsync(long trackId);

    Task<bool> ToggleFavoriteAsync(MusicSourceId source, long trackId);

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

    string CacheDirectory { get; }

    Task SetCacheDirectoryAsync(string? directory, CancellationToken cancellationToken = default);

    void Seek(TimeSpan position);

    Uri? ResolveCoverUri(MusicSourceId source, string? coverPath);

    string? TryGetCachedCoverPath(MusicSourceId source, string? coverPath);

    Task<string?> EnsureCoverCachedAsync(
        MusicSourceId source,
        string? coverPath,
        CancellationToken cancellationToken = default
    );

    void SetSpectrumConsumerActive(bool active);

    bool TryCopySpectrumBands(Span<float> destination);
}
