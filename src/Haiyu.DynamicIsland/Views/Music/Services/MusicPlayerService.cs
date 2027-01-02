using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Models.Music;
using Waves.Core.Services;
using Waves.Settings;
using Windows.Media;
using Windows.Media.Audio;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.Render;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Haiyu.DynamicIsland.Views.Music.Services;

/// <summary>
/// 基于常驻 <see cref="AudioGraph"/> 的音乐后台播放服务。
/// 保留一个不加载音频源的休眠 <see cref="MediaPlayer"/> 仅用于系统 SMTC 媒体键与曲目信息联动；
/// 频谱帧捕获仅在“正在播放 + 可视化开启 + 展开视图存活”时启动，其余场景零开销。
/// </summary>
public sealed class MusicPlayerService : IMusicPlayerService
{
    private readonly LoggerService _loggerService;
    private readonly AppSettings _appSettings;
    private readonly SystemProxySettings _systemProxySettings;
    private readonly MusicPlayerSettings _musicPlayerSettings;
    private readonly AudioSpectrumAnalyzer _spectrumAnalyzer = new();
    private readonly SemaphoreSlim _graphLock = new(1, 1);
    private readonly SemaphoreSlim _coverDownloadSemaphore = new(4, 4);
    private readonly ConcurrentDictionary<string, Task<string?>> _inflightCoverDownloads = new(StringComparer.Ordinal);
    private readonly object _initLock = new();
    private readonly object _playlistLock = new();
    private readonly List<MusicTrack> _playlist = new();
    private readonly Dictionary<string, MusicTrack> _trackMap = new(StringComparer.Ordinal);
    private readonly Dictionary<MusicSourceId, MusicSchema> _schemas = new();
    private readonly Dictionary<MusicSourceId, Dictionary<int, Album>> _albumMaps = new();
    private readonly Stack<string> _playHistory = new();
    private readonly HashSet<string> _favoriteTrackKeys = new(StringComparer.Ordinal);
    private readonly List<string> _favoriteTrackKeyOrder = new();
    private volatile string _cacheDirectory = AppSettings.MusicCacheFolder;

    private HttpClient? _httpClient;
    private MediaPlayer? _smtcPlayer;
    private SystemMediaTransportControls? _smtc;
    private AudioGraph? _audioGraph;
    private AudioDeviceOutputNode? _deviceOutputNode;
    private AudioFrameOutputNode? _frameOutputNode;
    private MediaSourceAudioInputNode? _mediaInputNode;
    private MediaSource? _currentMediaSource;
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _volumeSaveCts;
    private readonly object _sleepLock = new();
    private CancellationTokenSource? _sleepTimerCts;
    private DateTime? _sleepTimerEndUtc;
    private bool _stopAfterCurrentTrack;

    private int _sampleRate = 48000;
    private int _channelCount = 2;
    private int _quantumCounter;
    private int _isProcessingQuantum;
    private int _trackSwitchCount;
    private long _playVersion;
    private MusicSourceId _lastSource = MusicSourceId.Wuwa;
    private MusicSourceId _currentSource = MusicSourceId.Wuwa;
    private string _currentTrackKey = string.Empty;
    private long _lastTrackId;
    private int _lastAlbumId;
    private bool _isPlaying;
    private bool _isLoading;
    private bool _isMuted;
    private bool _autoPauseOnGameLaunch = true;
    private bool _preferencesLoaded;
    private bool _hasPendingVolumeSave;
    private int _spectrumConsumerCount;
    private bool _spectrumConsumerActive;
    private bool _captureSpectrumActive;
    private volatile bool _stoppingGraph;
    private double _volume = 0.72;
    private double _pendingVolume = 0.72;
    private MusicPlaybackMode _playbackMode = MusicPlaybackMode.Sequence;
    private MusicVisualizerMode _visualizerMode = MusicVisualizerMode.MirrorBars;
    private bool _disposed;

    public MusicPlayerService(
        [FromKeyedServices("AppLog")] LoggerService loggerService,
        AppSettings appSettings,
        SystemProxySettings systemProxySettings,
        MusicPlayerSettings musicPlayerSettings
    )
    {
        _loggerService = loggerService ?? throw new ArgumentNullException(nameof(loggerService));
        _appSettings = appSettings ?? throw new ArgumentNullException(nameof(appSettings));
        _systemProxySettings = systemProxySettings ?? throw new ArgumentNullException(nameof(systemProxySettings));
        _musicPlayerSettings = musicPlayerSettings ?? throw new ArgumentNullException(nameof(musicPlayerSettings));
    }

    public string CacheDirectory => _cacheDirectory;

    public string MusicSechemaUrl => MusicSourceRegistry.GetCatalogUrl(_lastSource);

    public MediaPlayer? MediaPlayer => _smtcPlayer;

    public MusicSchema? CurrentSchema
    {
        get => GetCachedSchema(_lastSource);
        private set
        {
            if (value is not null)
            {
                lock (_playlistLock)
                {
                    _schemas[value.Source] = value;
                }
            }
        }
    }

    public MusicTrack? CurrentTrack { get; private set; }

    public long CurrentPlayerId { get; private set; }

    public MusicSourceId LastSource => _lastSource;

    public MusicSourceId CurrentSource => _currentSource;

    public string CurrentTrackKey => _currentTrackKey;

    public bool IsPlaying => _isPlaying;

    public bool IsLoading => _isLoading;

    public bool IsShuffle
    {
        get => _playbackMode == MusicPlaybackMode.Shuffle;
        set =>
            PlaybackMode = value
                ? MusicPlaybackMode.Shuffle
                : (
                    _playbackMode == MusicPlaybackMode.Shuffle
                        ? MusicPlaybackMode.Sequence
                        : _playbackMode
                );
    }

    public MusicPlaybackMode PlaybackMode
    {
        get => _playbackMode;
        set
        {
            if (_playbackMode == value)
            {
                return;
            }

            _playbackMode = value;
            PlaybackModeChanged?.Invoke(this, value);
            if (!_disposed)
            {
                _ = RunBackgroundAsync(
                    () => _musicPlayerSettings.SetPlaybackModeAsync(value.ToString())
                );
            }
        }
    }

    public MusicVisualizerMode VisualizerMode
    {
        get => _visualizerMode;
        set
        {
            if (_visualizerMode == value)
            {
                return;
            }

            _visualizerMode = value;
            UpdateFrameOutputState();
            VisualizerModeChanged?.Invoke(this, value);
            if (!_disposed)
            {
                _ = RunBackgroundAsync(
                    () => _musicPlayerSettings.SetVisualizerModeAsync(value.ToString())
                );
            }
        }
    }

    public IReadOnlyCollection<long> FavoriteTrackIds => GetFavoriteTrackIds(MusicSourceId.Wuwa);

    public IReadOnlyCollection<string> FavoriteTrackKeys
    {
        get
        {
            lock (_playlistLock)
            {
                return _favoriteTrackKeyOrder.ToArray();
            }
        }
    }

    public IReadOnlyList<long> GetFavoriteTrackIds(MusicSourceId source)
    {
        lock (_playlistLock)
        {
            var result = new List<long>();
            foreach (string key in _favoriteTrackKeyOrder)
            {
                if (MusicSourceRegistry.TryParseTrackKey(key, out var keySource, out long id)
                    && keySource == source)
                {
                    result.Add(id);
                }
            }

            return result;
        }
    }

    public long LastTrackId => _lastTrackId;

    public int LastAlbumId => _lastAlbumId;

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            bool changed = _isMuted != value;
            _isMuted = value;
            ApplyOutputGain();

            if (changed && !_disposed)
            {
                _ = RunBackgroundAsync(() => _musicPlayerSettings.SetIsMutedAsync(value));
            }
        }
    }

    public bool AutoPauseOnGameLaunch
    {
        get => _autoPauseOnGameLaunch;
        set
        {
            if (_autoPauseOnGameLaunch == value)
            {
                return;
            }

            _autoPauseOnGameLaunch = value;
            PreferencesChanged?.Invoke(this, EventArgs.Empty);
            if (!_disposed)
            {
                _ = RunBackgroundAsync(() => _musicPlayerSettings.SetAutoPauseOnGameLaunchAsync(value));
            }
        }
    }

    public DateTime? SleepTimerEndUtc
    {
        get
        {
            lock (_sleepLock)
            {
                return _sleepTimerEndUtc;
            }
        }
    }

    public bool StopAfterCurrentTrack
    {
        get
        {
            lock (_sleepLock)
            {
                return _stopAfterCurrentTrack;
            }
        }
    }

    public bool IsSleepTimerActive
    {
        get
        {
            lock (_sleepLock)
            {
                return _stopAfterCurrentTrack || _sleepTimerEndUtc is not null;
            }
        }
    }

    public void SetSleepTimer(TimeSpan? duration)
    {
        if (duration is null || duration.Value <= TimeSpan.Zero)
        {
            CancelSleepTimer();
            return;
        }

        CancellationTokenSource? oldCts;
        CancellationTokenSource newCts;
        lock (_sleepLock)
        {
            oldCts = _sleepTimerCts;
            newCts = new CancellationTokenSource();
            _sleepTimerCts = newCts;
            _sleepTimerEndUtc = DateTime.UtcNow + duration.Value;
            _stopAfterCurrentTrack = false;
        }

        DisposeSleepCts(oldCts);
        SleepTimerChanged?.Invoke(this, EventArgs.Empty);
        _ = RunSleepTimerCountdownAsync(duration.Value, newCts);
    }

    public void SetStopAfterCurrentTrack(bool enabled)
    {
        if (!enabled)
        {
            CancelSleepTimer();
            return;
        }

        CancellationTokenSource? oldCts;
        lock (_sleepLock)
        {
            oldCts = _sleepTimerCts;
            _sleepTimerCts = null;
            _sleepTimerEndUtc = null;
            _stopAfterCurrentTrack = true;
        }

        DisposeSleepCts(oldCts);
        SleepTimerChanged?.Invoke(this, EventArgs.Empty);
    }

    public void CancelSleepTimer()
    {
        CancellationTokenSource? oldCts;
        bool hadState;
        lock (_sleepLock)
        {
            hadState = _stopAfterCurrentTrack || _sleepTimerEndUtc is not null || _sleepTimerCts is not null;
            oldCts = _sleepTimerCts;
            _sleepTimerCts = null;
            _sleepTimerEndUtc = null;
            _stopAfterCurrentTrack = false;
        }

        DisposeSleepCts(oldCts);
        if (hadState)
        {
            SleepTimerChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task RunSleepTimerCountdownAsync(TimeSpan duration, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(duration, cts.Token);
            bool isCurrent;
            lock (_sleepLock)
            {
                isCurrent = ReferenceEquals(_sleepTimerCts, cts);
                if (isCurrent)
                {
                    _sleepTimerCts = null;
                    _sleepTimerEndUtc = null;
                    _stopAfterCurrentTrack = false;
                }
            }

            if (isCurrent && !_disposed)
            {
                SleepTimerChanged?.Invoke(this, EventArgs.Empty);
                await PauseTask();
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            cts.Dispose();
        }
    }

    private static void DisposeSleepCts(CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException) { }
    }

    public double Volume
    {
        get => _volume;
        set
        {
            double clamped = double.IsFinite(value) ? Math.Clamp(value, 0.0, 1.0) : _volume;
            bool changed = Math.Abs(_volume - clamped) > 0.0005;
            _volume = clamped;
            ApplyOutputGain();

            if (changed && !_disposed)
            {
                ScheduleVolumeSave(clamped);
            }
        }
    }

    public TimeSpan Position => _mediaInputNode?.Position ?? TimeSpan.Zero;

    public TimeSpan Duration
    {
        get
        {
            var nodeDuration = _mediaInputNode?.Duration ?? TimeSpan.Zero;
            if (nodeDuration > TimeSpan.Zero)
            {
                return nodeDuration;
            }

            return CurrentTrack is { DurationSeconds: > 0 }
                ? TimeSpan.FromSeconds(CurrentTrack.DurationSeconds)
                : TimeSpan.Zero;
        }
    }

    public event EventHandler<MusicTrack?>? CurrentTrackChanged;

    public event EventHandler<bool>? PlaybackStateChanged;

    public event EventHandler? PlaylistChanged;

    public event EventHandler<string>? PlaybackError;

    public event EventHandler<MusicPlaybackMode>? PlaybackModeChanged;

    public event EventHandler<MusicVisualizerMode>? VisualizerModeChanged;

    public event EventHandler? FavoritesChanged;

    public event EventHandler? PreferencesChanged;

    public event EventHandler? SleepTimerChanged;

    public async Task InitClientAsync()
    {
        if (_disposed)
        {
            return;
        }

        EnsureHttpClient();
        EnsureSmtcBridge();
        await LoadPreferencesAsync();
        CleanupStaleTempFiles();
    }

    public Task SetCacheDirectoryAsync(string? directory, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }

        cancellationToken.ThrowIfCancellationRequested();
        string target = string.IsNullOrWhiteSpace(directory)
            ? AppSettings.MusicCacheFolder
            : directory.Trim();
        _cacheDirectory = target;
        try
        {
            Directory.CreateDirectory(target);
        }
        catch (Exception ex)
        {
            _loggerService.WriteError($"音乐缓存目录创建失败 ({target}): {ex.Message}");
        }
        CleanupStaleTempFiles();
        return Task.CompletedTask;
    }

    public void SetSpectrumConsumerActive(bool active)
    {
        lock (_initLock)
        {
            _spectrumConsumerCount = active
                ? _spectrumConsumerCount + 1
                : Math.Max(0, _spectrumConsumerCount - 1);
            _spectrumConsumerActive = _spectrumConsumerCount > 0;
        }
        UpdateFrameOutputState();
    }

    public bool TryCopySpectrumBands(Span<float> destination)
    {
        if (!_captureSpectrumActive)
        {
            destination.Clear();
            return false;
        }

        return _spectrumAnalyzer.TryCopyBands(destination);
    }

    private void UpdateFrameOutputState()
    {
        bool shouldCapture = !_disposed
            && !_stoppingGraph
            && _isPlaying
            && _spectrumConsumerActive
            && _visualizerMode != MusicVisualizerMode.Off
            && _frameOutputNode is not null;

        if (_captureSpectrumActive == shouldCapture)
        {
            return;
        }

        _captureSpectrumActive = shouldCapture;
        var frameNode = _frameOutputNode;
        if (frameNode is null)
        {
            if (!shouldCapture)
            {
                _spectrumAnalyzer.Reset();
            }
            return;
        }

        try
        {
            if (shouldCapture)
            {
                frameNode.Start();
            }
            else
            {
                frameNode.Stop();
                _spectrumAnalyzer.Reset();
            }
        }
        catch { }
    }

    private void CleanupStaleTempFiles()
    {
        try
        {
            string cacheRoot = _cacheDirectory;
            if (!Directory.Exists(cacheRoot))
            {
                return;
            }

            var thresholdUtc = DateTime.UtcNow.AddMinutes(-10);
            var directories = new[]
            {
                cacheRoot,
                System.IO.Path.Combine(cacheRoot, MusicSourceRegistry.WuwaKey),
                System.IO.Path.Combine(cacheRoot, MusicSourceRegistry.PunishKey),
                System.IO.Path.Combine(cacheRoot, "covers", MusicSourceRegistry.WuwaKey),
                System.IO.Path.Combine(cacheRoot, "covers", MusicSourceRegistry.PunishKey),
            };
            foreach (string dir in directories)
            {
                if (!Directory.Exists(dir))
                {
                    continue;
                }

                foreach (string file in Directory.EnumerateFiles(dir, "*.tmp"))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < thresholdUtc)
                        {
                            File.Delete(file);
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
    }

    private async Task LoadPreferencesAsync()
    {
        if (_disposed || _preferencesLoaded)
        {
            return;
        }

        try
        {
            double volume = await _musicPlayerSettings.GetVolumeAsync();
            if (!double.IsFinite(volume))
            {
                volume = 0.72;
            }
            volume = Math.Clamp(volume, 0.0, 1.0);

            bool isMuted = await _musicPlayerSettings.GetIsMutedAsync();
            bool autoPauseOnGameLaunch = await _musicPlayerSettings.GetAutoPauseOnGameLaunchAsync();
            string modeRaw = await _musicPlayerSettings.GetPlaybackModeAsync();
            var playbackMode = Enum.TryParse<MusicPlaybackMode>(modeRaw, ignoreCase: true, out var parsedMode)
                ? parsedMode
                : MusicPlaybackMode.Sequence;

            string visualizerRaw = await _musicPlayerSettings.GetVisualizerModeAsync();
            var visualizerMode = Enum.TryParse<MusicVisualizerMode>(visualizerRaw, ignoreCase: true, out var parsedVisualizer)
                ? parsedVisualizer
                : MusicVisualizerMode.MirrorBars;

            var likedKeys = await _musicPlayerSettings.GetLikeTrackKeysAsync();
            var legacyLikedList = await _musicPlayerSettings.GetLikeSongListAsync();
            string lastSourceRaw = await _musicPlayerSettings.GetLastSourceAsync();
            long lastTrackId = await _musicPlayerSettings.GetLastTrackIdAsync();
            int lastAlbumId = await _musicPlayerSettings.GetLastAlbumIdAsync();
            string cacheDirectory = await _appSettings.GetEffectiveMusicCacheFolderAsync();

            if (_disposed)
            {
                return;
            }

            _cacheDirectory = cacheDirectory;
            _volume = volume;
            _isMuted = isMuted;
            _autoPauseOnGameLaunch = autoPauseOnGameLaunch;
            _playbackMode = playbackMode;
            _visualizerMode = visualizerMode;
            _lastSource = MusicSourceRegistry.ParseKey(lastSourceRaw);
            _lastTrackId = lastTrackId;
            _lastAlbumId = lastAlbumId;
            ApplyOutputGain();
            UpdateFrameOutputState();

            List<string>? migratedKeys = null;
            lock (_playlistLock)
            {
                _favoriteTrackKeys.Clear();
                _favoriteTrackKeyOrder.Clear();

                if (likedKeys is { Count: > 0 })
                {
                    foreach (string rawKey in likedKeys)
                    {
                        if (MusicSourceRegistry.TryParseTrackKey(rawKey, out var src, out long id))
                        {
                            string normalized = MusicSourceRegistry.BuildTrackKey(src, id);
                            if (_favoriteTrackKeys.Add(normalized))
                            {
                                _favoriteTrackKeyOrder.Add(normalized);
                            }
                        }
                    }
                }
                else if (legacyLikedList is { Count: > 0 })
                {
                    // 自动将旧版纯 ID 收藏迁移为鸣潮复合键，避免与战双曲目 ID 冲突。
                    foreach (long id in legacyLikedList)
                    {
                        if (id > 0)
                        {
                            string migrated = MusicSourceRegistry.BuildTrackKey(MusicSourceId.Wuwa, id);
                            if (_favoriteTrackKeys.Add(migrated))
                            {
                                _favoriteTrackKeyOrder.Add(migrated);
                            }
                        }
                    }

                    migratedKeys = new List<string>(_favoriteTrackKeyOrder);
                }
            }

            if (migratedKeys is { Count: > 0 })
            {
                _ = RunBackgroundAsync(() => _musicPlayerSettings.SetLikeTrackKeysAsync(migratedKeys));
            }

            _preferencesLoaded = true;
            PreferencesChanged?.Invoke(this, EventArgs.Empty);
            PlaybackModeChanged?.Invoke(this, playbackMode);
            VisualizerModeChanged?.Invoke(this, visualizerMode);
            FavoritesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _loggerService.WriteError($"音乐播放器偏好设置读取失败：{ex.Message}");
        }
    }

    public bool IsFavorite(long trackId) => IsFavorite(_currentSource, trackId);

    public bool IsFavorite(MusicSourceId source, long trackId)
    {
        if (trackId <= 0)
        {
            return false;
        }

        string key = MusicSourceRegistry.BuildTrackKey(source, trackId);
        lock (_playlistLock)
        {
            return _favoriteTrackKeys.Contains(key);
        }
    }

    public bool IsFavorite(MusicTrack track)
    {
        if (track is null || track.Id <= 0)
        {
            return false;
        }

        return IsFavorite(track.Source, track.Id);
    }

    public Task<bool> ToggleFavoriteAsync(long trackId) =>
        ToggleFavoriteAsync(_currentSource, trackId);

    public async Task<bool> ToggleFavoriteAsync(MusicSourceId source, long trackId)
    {
        if (_disposed || trackId <= 0)
        {
            return false;
        }

        string key = MusicSourceRegistry.BuildTrackKey(source, trackId);
        bool isLiked;
        List<string> snapshot;
        List<long> legacyWuwaSnapshot;
        lock (_playlistLock)
        {
            if (_favoriteTrackKeys.Contains(key))
            {
                _favoriteTrackKeys.Remove(key);
                _favoriteTrackKeyOrder.Remove(key);
                isLiked = false;
            }
            else
            {
                _favoriteTrackKeys.Add(key);
                _favoriteTrackKeyOrder.Add(key);
                isLiked = true;
            }

            snapshot = new List<string>(_favoriteTrackKeyOrder);
            legacyWuwaSnapshot = new List<long>();
            foreach (string itemKey in _favoriteTrackKeyOrder)
            {
                if (MusicSourceRegistry.TryParseTrackKey(itemKey, out var itemSource, out long itemId)
                    && itemSource == MusicSourceId.Wuwa)
                {
                    legacyWuwaSnapshot.Add(itemId);
                }
            }
        }

        FavoritesChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            await _musicPlayerSettings.SetLikeTrackKeysAsync(snapshot);
            if (source == MusicSourceId.Wuwa)
            {
                await _musicPlayerSettings.SetLikeSongListAsync(legacyWuwaSnapshot);
            }
        }
        catch (Exception ex)
        {
            _loggerService.WriteError($"音乐喜欢列表保存失败：{ex.Message}");
        }

        return isLiked;
    }

    public MusicSchema? GetCachedSchema(MusicSourceId source)
    {
        lock (_playlistLock)
        {
            return _schemas.TryGetValue(source, out var schema) ? schema : null;
        }
    }

    public Task<MusicSchema?> GetMusicSchema() =>
        GetMusicSchemaAsync(_lastSource, forceRefresh: false);

    public async Task<MusicSchema?> GetMusicSchemaAsync(
        MusicSourceId source,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default
    )
    {
        if (_disposed)
        {
            return null;
        }

        if (!forceRefresh)
        {
            var cached = GetCachedSchema(source);
            if (cached is not null)
            {
                return cached;
            }
        }

        try
        {
            var client = EnsureHttpClient();
            string url = MusicSourceRegistry.GetCatalogUrl(source);
            var schema = await client.GetFromJsonAsync(
                url,
                MusicSchemaJsonContext.Default.MusicSchema,
                cancellationToken
            );
            if (schema is not null && !_disposed)
            {
                TagSchemaSource(schema, source);
                lock (_playlistLock)
                {
                    _schemas[source] = schema;
                    var albumMap = new Dictionary<int, Album>(schema.Albums.Count);
                    foreach (var album in schema.Albums)
                    {
                        albumMap[album.Id] = album;
                    }
                    _albumMaps[source] = albumMap;
                }
            }
            return schema;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _loggerService.WriteError($"音乐播放器媒体清单获取失败 ({source}): {ex.Message}");
            RaiseError($"媒体清单获取失败：{ex.Message}");
            return null;
        }
    }

    private static void TagSchemaSource(MusicSchema schema, MusicSourceId source)
    {
        schema.Source = source;
        if (schema.Albums is not null)
        {
            foreach (var album in schema.Albums)
            {
                album.Source = source;
            }
        }
        if (schema.Tracks is not null)
        {
            foreach (var track in schema.Tracks)
            {
                track.Source = source;
            }
        }
    }

    public ObservableCollection<MusicTrack> GetTracks()
    {
        lock (_playlistLock)
        {
            var result = new ObservableCollection<MusicTrack>(_playlist);
            foreach (var item in result)
            {
                item.IsSelect = string.Equals(item.TrackKey, _currentTrackKey, StringComparison.Ordinal);
            }
            return result;
        }
    }

    public void AddMusicPlayerItem(MusicTrack musicTrack)
    {
        ArgumentNullException.ThrowIfNull(musicTrack);
        if (_disposed)
        {
            return;
        }

        bool changed;
        lock (_playlistLock)
        {
            changed = AddTrackLocked(musicTrack);
        }

        if (changed)
        {
            PlaylistChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void AddMusicPlayerItems(IEnumerable<MusicTrack> tracks, bool clearExisting = false)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        if (_disposed)
        {
            return;
        }

        bool changed = false;
        bool stopCurrent = false;

        lock (_playlistLock)
        {
            if (clearExisting && (_playlist.Count > 0 || CurrentTrack is not null))
            {
                _playlist.Clear();
                _trackMap.Clear();
                _playHistory.Clear();
                changed = true;
                stopCurrent = CurrentTrack is not null;
            }

            foreach (var track in tracks)
            {
                if (track is not null && AddTrackLocked(track))
                {
                    changed = true;
                }
            }
        }

        if (stopCurrent)
        {
            StopAndClearSource();
        }

        if (changed)
        {
            PlaylistChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void RemoveMusicPlayerItem(string trackId)
    {
        if (_disposed || string.IsNullOrWhiteSpace(trackId))
        {
            return;
        }

        bool removed = false;
        bool wasCurrent = false;

        lock (_playlistLock)
        {
            string lookupKey = trackId.Contains(':')
                ? trackId
                : MusicSourceRegistry.BuildTrackKey(_currentSource, long.TryParse(trackId, out long parsedId) ? parsedId : 0);
            if (_trackMap.Remove(lookupKey, out var existing))
            {
                _playlist.RemoveAll(t => string.Equals(t.TrackKey, existing.TrackKey, StringComparison.Ordinal));
                removed = true;
                wasCurrent = string.Equals(existing.TrackKey, _currentTrackKey, StringComparison.Ordinal);
            }
        }

        if (wasCurrent)
        {
            StopAndClearSource();
        }

        if (removed)
        {
            PlaylistChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ClearPlaylist()
    {
        if (_disposed)
        {
            return;
        }

        bool hadItems;
        lock (_playlistLock)
        {
            hadItems = _playlist.Count > 0 || CurrentTrack is not null;
            _playlist.Clear();
            _trackMap.Clear();
            _playHistory.Clear();
        }

        StopAndClearSource();

        if (hadItems)
        {
            PlaylistChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task PlayTrackAsync(long trackId, CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        MusicTrack? track;
        lock (_playlistLock)
        {
            string currentKey = MusicSourceRegistry.BuildTrackKey(_currentSource, trackId);
            if (!_trackMap.TryGetValue(currentKey, out track))
            {
                track = _playlist.FirstOrDefault(t => t.Id == trackId);
            }
        }

        if (track is null)
        {
            var schema = GetCachedSchema(_currentSource) ?? await GetMusicSchemaAsync(_currentSource, forceRefresh: false, cancellationToken);
            track = schema?.Tracks.FirstOrDefault(t => t.Id == trackId);
        }

        if (track is null)
        {
            RaiseError($"未找到曲目：{trackId}");
            return;
        }

        await PlayTrackAsync(track, cancellationToken);
    }

    public async Task PlayTrackAsync(MusicTrack track, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (_disposed)
        {
            return;
        }

        bool added;
        lock (_playlistLock)
        {
            if (!string.IsNullOrEmpty(_currentTrackKey)
                && !string.Equals(_currentTrackKey, track.TrackKey, StringComparison.Ordinal))
            {
                _playHistory.Push(_currentTrackKey);
            }
            added = AddTrackLocked(track);
        }

        if (added)
        {
            PlaylistChanged?.Invoke(this, EventArgs.Empty);
        }

        long version = Interlocked.Increment(ref _playVersion);
        var linkedCts = ResetLoadCts(cancellationToken);
        var token = linkedCts.Token;

        _isLoading = true;
        MediaSource? mediaSource = null;
        try
        {
            string localPath = await EnsureTrackCachedAsync(track, token);
            if (_disposed || token.IsCancellationRequested || Volatile.Read(ref _playVersion) != version)
            {
                return;
            }

            bool graphReady = await EnsureAudioGraphAsync(token);
            if (!graphReady || _disposed || token.IsCancellationRequested || Volatile.Read(ref _playVersion) != version)
            {
                return;
            }

            EnsureSmtcBridge();
            var graph = _audioGraph;
            var deviceOutput = _deviceOutputNode;
            var frameOutput = _frameOutputNode;
            if (graph is null || deviceOutput is null || frameOutput is null)
            {
                return;
            }

            mediaSource = MediaSource.CreateFromUri(new Uri(localPath));
            var inputResult = await graph.CreateMediaSourceAudioInputNodeAsync(mediaSource);
            if (inputResult.Status != MediaSourceAudioInputNodeCreationStatus.Success || inputResult.Node is null)
            {
                mediaSource.Reset();
                mediaSource.Dispose();
                mediaSource = null;
                _loggerService.WriteError($"AudioGraph 加载音频失败 ({track.Title}): {inputResult.Status}");
                RaiseError($"音频解码失败：{inputResult.Status}");
                return;
            }

            if (_disposed || token.IsCancellationRequested || Volatile.Read(ref _playVersion) != version)
            {
                inputResult.Node.Dispose();
                mediaSource.Reset();
                mediaSource.Dispose();
                mediaSource = null;
                return;
            }

            bool hadPrevious;
            await _graphLock.WaitAsync(token);
            try
            {
                if (_disposed || token.IsCancellationRequested || Volatile.Read(ref _playVersion) != version)
                {
                    inputResult.Node.Dispose();
                    mediaSource.Reset();
                    mediaSource.Dispose();
                    mediaSource = null;
                    return;
                }

                hadPrevious = TeardownInputNodeLocked();

                var newNode = inputResult.Node;
                newNode.MediaSourceCompleted += OnMediaInputCompleted;
                newNode.AddOutgoingConnection(deviceOutput);
                newNode.AddOutgoingConnection(frameOutput);

                _currentMediaSource = mediaSource;
                _mediaInputNode = newNode;
                mediaSource = null;

                ApplyOutputGain();
                _spectrumAnalyzer.Reset();
                graph.Start();
                newNode.Start();
            }
            finally
            {
                _graphLock.Release();
            }

            UpdateCurrentTrack(track);
            _lastSource = track.Source;
            _lastTrackId = track.Id;
            _lastAlbumId = track.AlbumId;
            _ = RunBackgroundAsync(async () =>
            {
                await _musicPlayerSettings.SetLastSourceAsync(MusicSourceRegistry.ToKey(track.Source));
                await _musicPlayerSettings.SetLastTrackIdAsync(track.Id);
                await _musicPlayerSettings.SetLastAlbumIdAsync(track.AlbumId);
            });

            SetIsPlaying(true);
            UpdateSmtcMetadata(track);
            UpdateSmtcPlaybackStatus(MediaPlaybackStatus.Playing);
            UpdateFrameOutputState();

            if (hadPrevious)
            {
                _trackSwitchCount++;
                if (_trackSwitchCount % 2 == 0)
                {
                    // 轻量非阻塞回收，及时释放已卸载 MediaSource 对应的原生缓冲。
                    GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (mediaSource is not null)
            {
                mediaSource.Reset();
                mediaSource.Dispose();
            }
        }
        catch (Exception ex)
        {
            if (mediaSource is not null)
            {
                mediaSource.Reset();
                mediaSource.Dispose();
            }

            if (!_disposed && Volatile.Read(ref _playVersion) == version)
            {
                _loggerService.WriteError($"音乐播放失败 ({track.Title}): {ex.Message}");
                RaiseError($"播放失败：{ex.Message}");
            }
        }
        finally
        {
            if (Volatile.Read(ref _playVersion) == version)
            {
                _isLoading = false;
            }
        }
    }

    public async Task PlayTask()
    {
        if (_disposed)
        {
            return;
        }

        if (_audioGraph is { } graph && _mediaInputNode is { } inputNode)
        {
            graph.Start();
            inputNode.Start();
            SetIsPlaying(true);
            UpdateSmtcPlaybackStatus(MediaPlaybackStatus.Playing);
            UpdateFrameOutputState();
            return;
        }

        if (CurrentTrack is { } current)
        {
            await PlayTrackAsync(current);
            return;
        }

        MusicTrack? firstTrack;
        lock (_playlistLock)
        {
            firstTrack = _lastTrackId > 0
                ? _playlist.FirstOrDefault(t => t.Source == _lastSource && t.Id == _lastTrackId)
                    ?? _playlist.FirstOrDefault()
                : _playlist.FirstOrDefault();
        }

        if (firstTrack is not null)
        {
            await PlayTrackAsync(firstTrack);
            return;
        }

        var schema = GetCachedSchema(_lastSource) ?? await GetMusicSchemaAsync(_lastSource, forceRefresh: false);
        if (schema is null || schema.Tracks.Count == 0)
        {
            RaiseError("暂无可播放曲目");
            return;
        }

        var defaultTracks = schema.Categories.Count > 0
            ? schema.Tracks.Where(t => t.AlbumId == schema.DefaultAlbumId).ToList()
            : schema.Tracks;
        var seed = defaultTracks.Count > 0 ? defaultTracks : schema.Tracks;
        AddMusicPlayerItems(seed, clearExisting: false);
        await PlayTrackAsync(seed[0]);
    }

    public Task PauseTask()
    {
        if (_disposed)
        {
            return Task.CompletedTask;
        }

        _mediaInputNode?.Stop();
        _audioGraph?.Stop();
        SetIsPlaying(false);
        UpdateSmtcPlaybackStatus(MediaPlaybackStatus.Paused);
        UpdateFrameOutputState();
        return Task.CompletedTask;
    }

    public async Task NextAsync()
    {
        if (_disposed)
        {
            return;
        }

        MusicTrack? nextTrack;
        lock (_playlistLock)
        {
            if (_playlist.Count == 0)
            {
                return;
            }

            int currentIndex = _playlist.FindIndex(t => string.Equals(t.TrackKey, _currentTrackKey, StringComparison.Ordinal));
            if (_playbackMode == MusicPlaybackMode.Shuffle && _playlist.Count > 1)
            {
                int offset = Random.Shared.Next(1, _playlist.Count);
                int nextIndex = currentIndex >= 0
                    ? (currentIndex + offset) % _playlist.Count
                    : Random.Shared.Next(0, _playlist.Count);
                nextTrack = _playlist[nextIndex];
            }
            else
            {
                int nextIndex = currentIndex >= 0 ? (currentIndex + 1) % _playlist.Count : 0;
                nextTrack = _playlist[nextIndex];
            }
        }

        await PlayTrackAsync(nextTrack);
    }

    public async Task PreviousAsync()
    {
        if (_disposed)
        {
            return;
        }

        if (Position.TotalSeconds > 4.0 && _mediaInputNode is { } inputNode && _audioGraph is { } graph)
        {
            inputNode.Seek(TimeSpan.Zero);
            graph.Start();
            inputNode.Start();
            SetIsPlaying(true);
            UpdateSmtcPlaybackStatus(MediaPlaybackStatus.Playing);
            UpdateFrameOutputState();
            return;
        }

        MusicTrack? previousTrack = null;
        lock (_playlistLock)
        {
            if (_playlist.Count == 0)
            {
                return;
            }

            if (_playbackMode == MusicPlaybackMode.Shuffle)
            {
                while (_playHistory.Count > 0)
                {
                    string prevKey = _playHistory.Pop();
                    var candidate = _playlist.FirstOrDefault(t => string.Equals(t.TrackKey, prevKey, StringComparison.Ordinal));
                    if (candidate is not null && !string.Equals(candidate.TrackKey, _currentTrackKey, StringComparison.Ordinal))
                    {
                        previousTrack = candidate;
                        break;
                    }
                }
            }

            if (previousTrack is null)
            {
                int currentIndex = _playlist.FindIndex(t => string.Equals(t.TrackKey, _currentTrackKey, StringComparison.Ordinal));
                int prevIndex = currentIndex >= 0
                    ? (currentIndex - 1 + _playlist.Count) % _playlist.Count
                    : 0;
                previousTrack = _playlist[prevIndex];
            }
        }

        await PlayTrackAsync(previousTrack);
    }

    public void Seek(TimeSpan position)
    {
        if (_disposed || _mediaInputNode is not { } inputNode)
        {
            return;
        }

        var max = inputNode.Duration;
        if (max <= TimeSpan.Zero)
        {
            return;
        }

        var target = position < TimeSpan.Zero ? TimeSpan.Zero : position;
        if (target > max)
        {
            target = max;
        }

        inputNode.Seek(target);
    }

    private async Task<bool> EnsureAudioGraphAsync(CancellationToken cancellationToken)
    {
        if (_audioGraph is not null && _deviceOutputNode is not null && _frameOutputNode is not null)
        {
            return true;
        }

        await _graphLock.WaitAsync(cancellationToken);
        try
        {
            if (_disposed)
            {
                return false;
            }

            if (_audioGraph is not null && _deviceOutputNode is not null && _frameOutputNode is not null)
            {
                return true;
            }

            var settings = new AudioGraphSettings(AudioRenderCategory.Media);
            var graphResult = await AudioGraph.CreateAsync(settings);
            if (graphResult.Status != AudioGraphCreationStatus.Success || graphResult.Graph is null)
            {
                _loggerService.WriteError($"AudioGraph 创建失败：{graphResult.Status}");
                RaiseError($"音频引擎初始化失败：{graphResult.Status}");
                return false;
            }

            var graph = graphResult.Graph;
            var outputResult = await graph.CreateDeviceOutputNodeAsync();
            if (outputResult.Status != AudioDeviceNodeCreationStatus.Success || outputResult.DeviceOutputNode is null)
            {
                graph.Dispose();
                _loggerService.WriteError($"AudioGraph 输出设备创建失败：{outputResult.Status}");
                RaiseError($"音频输出设备初始化失败：{outputResult.Status}");
                return false;
            }

            var frameOutput = graph.CreateFrameOutputNode();
            frameOutput.Stop();

            _stoppingGraph = false;
            _sampleRate = (int)graph.EncodingProperties.SampleRate;
            _channelCount = Math.Max(1, (int)graph.EncodingProperties.ChannelCount);
            _audioGraph = graph;
            _deviceOutputNode = outputResult.DeviceOutputNode;
            _frameOutputNode = frameOutput;
            _audioGraph.QuantumStarted += OnQuantumStarted;

            ApplyOutputGain();
            return true;
        }
        finally
        {
            _graphLock.Release();
        }
    }

    private bool TeardownInputNodeLocked()
    {
        bool hadPrevious = _mediaInputNode is not null || _currentMediaSource is not null;
        if (!hadPrevious)
        {
            return false;
        }

        var prevNode = _mediaInputNode;
        var prevSource = _currentMediaSource;
        _mediaInputNode = null;
        _currentMediaSource = null;

        if (prevNode is not null)
        {
            prevNode.MediaSourceCompleted -= OnMediaInputCompleted;
            try
            {
                prevNode.Stop();
            }
            catch { }

            if (_deviceOutputNode is not null)
            {
                try
                {
                    prevNode.RemoveOutgoingConnection(_deviceOutputNode);
                }
                catch { }
            }
            if (_frameOutputNode is not null)
            {
                try
                {
                    prevNode.RemoveOutgoingConnection(_frameOutputNode);
                }
                catch { }
            }
            prevNode.Dispose();
        }

        if (prevSource is not null)
        {
            prevSource.Reset();
            prevSource.Dispose();
        }

        return true;
    }

    private void ApplyOutputGain()
    {
        if (_deviceOutputNode is { } output)
        {
            output.OutgoingGain = _isMuted ? 0.0 : _volume;
        }
    }

    private void EnsureSmtcBridge()
    {
        if (_smtcPlayer is not null)
        {
            return;
        }

        lock (_initLock)
        {
            if (_smtcPlayer is not null)
            {
                return;
            }

            // 休眠 MediaPlayer 不加载任何媒体源，仅用于系统 SMTC 媒体键与卡片信息。
            var player = new MediaPlayer
            {
                AutoPlay = false,
            };
            player.CommandManager.IsEnabled = false;

            var smtc = player.SystemMediaTransportControls;
            smtc.IsEnabled = true;
            smtc.IsPlayEnabled = true;
            smtc.IsPauseEnabled = true;
            smtc.IsNextEnabled = true;
            smtc.IsPreviousEnabled = true;
            smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
            smtc.ButtonPressed += OnSmtcButtonPressed;

            _smtcPlayer = player;
            _smtc = smtc;
        }
    }

    private void UpdateSmtcMetadata(MusicTrack track)
    {
        var smtc = _smtc;
        if (smtc is null || _disposed)
        {
            return;
        }

        try
        {
            string albumName = string.Empty;
            string? coverPath = null;
            lock (_playlistLock)
            {
                if (_albumMaps.TryGetValue(track.Source, out var albumMap)
                    && albumMap.TryGetValue(track.AlbumId, out var album))
                {
                    albumName = album.Name;
                    coverPath = album.CoverPath;
                }
            }

            var updater = smtc.DisplayUpdater;
            updater.Type = MediaPlaybackType.Music;
            updater.MusicProperties.Title = track.Title;
            if (track.Source == MusicSourceId.Punish)
            {
                updater.MusicProperties.AlbumTitle = string.IsNullOrWhiteSpace(albumName) ? "战双帕弥什" : albumName;
                updater.MusicProperties.Artist = string.IsNullOrWhiteSpace(track.Description)
                    ? "战双帕弥什"
                    : track.Description;
            }
            else
            {
                updater.MusicProperties.AlbumTitle = albumName;
                updater.MusicProperties.Artist = string.IsNullOrWhiteSpace(track.LanguageLabel)
                    ? albumName
                    : $"{albumName} · {track.LanguageLabel}".Trim(' ', '·');
            }
            updater.Update();

            if (!string.IsNullOrWhiteSpace(coverPath))
            {
                _ = ApplySmtcThumbnailAsync(track.TrackKey, track.Source, coverPath);
            }
        }
        catch { }
    }

    private async Task ApplySmtcThumbnailAsync(string trackKey, MusicSourceId source, string coverPath)
    {
        try
        {
            string? localPath = TryGetCachedCoverPath(source, coverPath)
                ?? await EnsureCoverCachedAsync(source, coverPath).ConfigureAwait(false);
            if (_disposed
                || string.IsNullOrWhiteSpace(localPath)
                || !string.Equals(_currentTrackKey, trackKey, StringComparison.Ordinal))
            {
                return;
            }

            var smtc = _smtc;
            if (smtc is null)
            {
                return;
            }

            var storageFile = await StorageFile.GetFileFromPathAsync(localPath);
            if (_disposed || !string.Equals(_currentTrackKey, trackKey, StringComparison.Ordinal))
            {
                return;
            }

            var updater = smtc.DisplayUpdater;
            updater.Thumbnail = RandomAccessStreamReference.CreateFromFile(storageFile);
            updater.Update();
        }
        catch { }
    }

    private void UpdateSmtcPlaybackStatus(MediaPlaybackStatus status)
    {
        if (_smtc is { } smtc && !_disposed)
        {
            try
            {
                smtc.PlaybackStatus = status;
            }
            catch { }
        }
    }

    private void OnSmtcButtonPressed(
        SystemMediaTransportControls sender,
        SystemMediaTransportControlsButtonPressedEventArgs args
    )
    {
        if (_disposed)
        {
            return;
        }

        switch (args.Button)
        {
            case SystemMediaTransportControlsButton.Play:
                _ = RunBackgroundAsync(PlayTask);
                break;
            case SystemMediaTransportControlsButton.Pause:
                _ = RunBackgroundAsync(PauseTask);
                break;
            case SystemMediaTransportControlsButton.Next:
                _ = RunBackgroundAsync(NextAsync);
                break;
            case SystemMediaTransportControlsButton.Previous:
                _ = RunBackgroundAsync(PreviousAsync);
                break;
        }
    }

    private void OnQuantumStarted(AudioGraph sender, object args)
    {
        if (!_captureSpectrumActive || _disposed || _stoppingGraph)
        {
            return;
        }

        var frameNode = _frameOutputNode;
        if (frameNode is null)
        {
            return;
        }

        // 每 3 个 quantum 采样一次（约 30ms / ~33Hz），与 30 FPS 渲染定时器匹配。
        if (Interlocked.Increment(ref _quantumCounter) % 3 != 0)
        {
            return;
        }

        if (Interlocked.Exchange(ref _isProcessingQuantum, 1) == 1)
        {
            return;
        }

        try
        {
            if (_captureSpectrumActive && !_stoppingGraph && !_disposed)
            {
                using var frame = frameNode.GetFrame();
                _spectrumAnalyzer.ProcessFrame(frame, _channelCount, _sampleRate);
            }
        }
        catch { }
        finally
        {
            Interlocked.Exchange(ref _isProcessingQuantum, 0);
        }
    }

    private void OnMediaInputCompleted(MediaSourceAudioInputNode sender, object args)
    {
        if (_disposed || !ReferenceEquals(sender, _mediaInputNode))
        {
            return;
        }

        bool shouldStopAfterTrack;
        lock (_sleepLock)
        {
            shouldStopAfterTrack = _stopAfterCurrentTrack;
            if (shouldStopAfterTrack)
            {
                _stopAfterCurrentTrack = false;
                _sleepTimerEndUtc = null;
            }
        }

        if (shouldStopAfterTrack)
        {
            SleepTimerChanged?.Invoke(this, EventArgs.Empty);
            _ = RunBackgroundAsync(PauseTask);
            return;
        }

        if (_playbackMode == MusicPlaybackMode.SingleLoop)
        {
            if (_audioGraph is { } graph)
            {
                sender.Seek(TimeSpan.Zero);
                graph.Start();
                sender.Start();
                SetIsPlaying(true);
                UpdateSmtcPlaybackStatus(MediaPlaybackStatus.Playing);
                UpdateFrameOutputState();
            }
            return;
        }

        _ = RunBackgroundAsync(NextAsync);
    }

    private bool AddTrackLocked(MusicTrack track)
    {
        string key = track.TrackKey;
        if (_trackMap.ContainsKey(key))
        {
            return false;
        }

        _trackMap[key] = track;
        _playlist.Add(track);
        return true;
    }

    private HttpClient EnsureHttpClient()
    {
        if (_httpClient is not null)
        {
            return _httpClient;
        }

        lock (_initLock)
        {
            _httpClient ??= new HttpClient(
                new SettingsProxyHandler(_systemProxySettings, ProxyCategory.Default)
            )
            {
                Timeout = TimeSpan.FromSeconds(30),
            };
            return _httpClient;
        }
    }

    private void StopAndClearSource()
    {
        Interlocked.Increment(ref _playVersion);
        CancelLoadCts();

        _graphLock.Wait();
        try
        {
            _audioGraph?.Stop();
            TeardownInputNodeLocked();
        }
        finally
        {
            _graphLock.Release();
        }

        _spectrumAnalyzer.Reset();
        UpdateCurrentTrack(null);
        SetIsPlaying(false);
        UpdateSmtcPlaybackStatus(MediaPlaybackStatus.Stopped);
        UpdateFrameOutputState();
    }

    private void UpdateCurrentTrack(MusicTrack? track)
    {
        CurrentTrack = track;
        CurrentPlayerId = track?.Id ?? 0;
        _currentSource = track?.Source ?? _lastSource;
        _currentTrackKey = track?.TrackKey ?? string.Empty;

        lock (_playlistLock)
        {
            foreach (var item in _playlist)
            {
                item.IsSelect = string.Equals(item.TrackKey, _currentTrackKey, StringComparison.Ordinal);
            }
        }

        CurrentTrackChanged?.Invoke(this, track);
    }

    private void SetIsPlaying(bool playing)
    {
        if (_isPlaying == playing)
        {
            return;
        }

        _isPlaying = playing;
        PlaybackStateChanged?.Invoke(this, playing);
    }

    private async Task<string> EnsureTrackCachedAsync(MusicTrack track, CancellationToken cancellationToken)
    {
        string cacheRoot = _cacheDirectory;
        string sourceDir = System.IO.Path.Combine(cacheRoot, MusicSourceRegistry.ToKey(track.Source));
        Directory.CreateDirectory(sourceDir);

        string extension = string.IsNullOrWhiteSpace(track.Format)
            ? "opus"
            : track.Format.Trim().TrimStart('.').ToLowerInvariant();
        string cachePath = System.IO.Path.Combine(sourceDir, $"{track.Id}.{extension}");

        if (IsCacheFileValid(cachePath, track.SizeBytes))
        {
            return cachePath;
        }

        // 向下兼容旧版鸣潮缓存目录（若当前缓存根目录下存在平铺音频文件则直接复用）。
        if (track.Source == MusicSourceId.Wuwa)
        {
            string legacyPath = System.IO.Path.Combine(cacheRoot, $"{track.Id}.{extension}");
            if (IsCacheFileValid(legacyPath, track.SizeBytes))
            {
                return legacyPath;
            }
        }

        Uri sourceUri = ResolveTrackUri(track);
        string tempPath = $"{cachePath}.{Guid.NewGuid():N}.tmp";

        try
        {
            var client = EnsureHttpClient();
            using var response = await client.GetAsync(
                sourceUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken
            );
            response.EnsureSuccessStatusCode();

            await using (var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var localStream = new FileStream(
                tempPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true
            ))
            {
                await remoteStream.CopyToAsync(localStream, cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(track.Sha256) && track.Sha256.Length == 64)
            {
                await using var verifyStream = File.OpenRead(tempPath);
                byte[] hashBytes = await SHA256.HashDataAsync(verifyStream, cancellationToken);
                string actualHash = Convert.ToHexString(hashBytes);
                if (!string.Equals(actualHash, track.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"音频哈希校验失败：{track.Title}");
                }
            }

            File.Move(tempPath, cachePath, overwrite: true);
            return cachePath;
        }
        catch
        {
            TryDeleteFile(tempPath);
            throw;
        }
    }

    private static bool IsCacheFileValid(string path, long expectedSize)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        var info = new FileInfo(path);
        if (info.Length <= 0)
        {
            return false;
        }

        return expectedSize <= 0 || info.Length == expectedSize;
    }

    public Uri? ResolveCoverUri(MusicSourceId source, string? coverPath)
    {
        if (string.IsNullOrWhiteSpace(coverPath))
        {
            return null;
        }

        if (Uri.TryCreate(coverPath, UriKind.Absolute, out var absoluteUri))
        {
            return absoluteUri;
        }

        string baseUrl = MusicSourceRegistry.GetBaseUrl(source);
        string combined = $"{baseUrl.TrimEnd('/')}/{coverPath.TrimStart('/')}";
        return Uri.TryCreate(combined, UriKind.Absolute, out var uri) ? uri : null;
    }

    public string? TryGetCachedCoverPath(MusicSourceId source, string? coverPath)
    {
        string? localPath = GetCoverCacheFilePath(source, coverPath);
        if (localPath is null || !File.Exists(localPath))
        {
            return null;
        }

        try
        {
            return new FileInfo(localPath).Length > 0 ? localPath : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> EnsureCoverCachedAsync(
        MusicSourceId source,
        string? coverPath,
        CancellationToken cancellationToken = default
    )
    {
        if (_disposed || string.IsNullOrWhiteSpace(coverPath))
        {
            return null;
        }

        string? cached = TryGetCachedCoverPath(source, coverPath);
        if (cached is not null)
        {
            return cached;
        }

        string? localPath = GetCoverCacheFilePath(source, coverPath);
        var remoteUri = ResolveCoverUri(source, coverPath);
        if (localPath is null || remoteUri is null)
        {
            return null;
        }

        string dedupeKey = $"{MusicSourceRegistry.ToKey(source)}:{coverPath.Trim()}";
        var task = _inflightCoverDownloads.GetOrAdd(
            dedupeKey,
            _ => DownloadCoverCoreAsync(dedupeKey, remoteUri, localPath)
        );

        try
        {
            return await task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private string? GetCoverCacheFilePath(MusicSourceId source, string? coverPath)
    {
        if (string.IsNullOrWhiteSpace(coverPath))
        {
            return null;
        }

        string normalized = coverPath.Trim().Replace('\\', '/');
        string fileName = System.IO.Path.GetFileName(normalized);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        foreach (char invalid in System.IO.Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(invalid, '_');
        }

        return System.IO.Path.Combine(
            _cacheDirectory,
            "covers",
            MusicSourceRegistry.ToKey(source),
            fileName
        );
    }

    private async Task<string?> DownloadCoverCoreAsync(
        string dedupeKey,
        Uri remoteUri,
        string localPath
    )
    {
        bool acquired = false;
        string tempPath = $"{localPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (_disposed)
            {
                return null;
            }

            await _coverDownloadSemaphore.WaitAsync().ConfigureAwait(false);
            acquired = true;

            if (_disposed)
            {
                return null;
            }

            if (File.Exists(localPath) && new FileInfo(localPath).Length > 0)
            {
                return localPath;
            }

            string? dir = System.IO.Path.GetDirectoryName(localPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var client = EnsureHttpClient();
            using var response = await client.GetAsync(
                remoteUri,
                HttpCompletionOption.ResponseHeadersRead
            ).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using (var remoteStream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            await using (var localStream = new FileStream(
                tempPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 32768,
                useAsync: true
            ))
            {
                await remoteStream.CopyToAsync(localStream).ConfigureAwait(false);
            }

            File.Move(tempPath, localPath, overwrite: true);
            return localPath;
        }
        catch (Exception ex)
        {
            TryDeleteFile(tempPath);
            _loggerService.WriteError($"专辑封面下载失败 ({remoteUri}): {ex.Message}");
            return null;
        }
        finally
        {
            if (acquired)
            {
                try
                {
                    _coverDownloadSemaphore.Release();
                }
                catch (ObjectDisposedException) { }
            }
            _inflightCoverDownloads.TryRemove(dedupeKey, out _);
        }
    }

    private Uri ResolveTrackUri(MusicTrack track)
    {
        if (Uri.TryCreate(track.Path, UriKind.Absolute, out var absoluteUri))
        {
            return absoluteUri;
        }

        // 始终以注册表中的最新 R2 基地址为准，避免清单内旧 baseUrl 或空值导致 404。
        string baseUrl = MusicSourceRegistry.GetBaseUrl(track.Source);
        string combined = $"{baseUrl.TrimEnd('/')}/{track.Path.TrimStart('/')}";
        return new Uri(combined, UriKind.Absolute);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch { }
    }

    private CancellationTokenSource ResetLoadCts(CancellationToken externalToken)
    {
        CancelLoadCts();
        var next = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
        _loadCts = next;
        return next;
    }

    private void CancelLoadCts()
    {
        var cts = Interlocked.Exchange(ref _loadCts, null);
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException) { }
        cts.Dispose();
    }

    private async Task RunBackgroundAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _loggerService.WriteError($"音乐后台任务异常：{ex.Message}");
        }
    }

    private void RaiseError(string message)
    {
        PlaybackError?.Invoke(this, message);
    }

    private void ScheduleVolumeSave(double volume)
    {
        CancellationTokenSource nextCts;
        lock (_initLock)
        {
            if (_disposed)
            {
                return;
            }

            _pendingVolume = volume;
            _hasPendingVolumeSave = true;

            var old = _volumeSaveCts;
            nextCts = new CancellationTokenSource();
            _volumeSaveCts = nextCts;
            if (old is not null)
            {
                try
                {
                    old.Cancel();
                }
                catch (ObjectDisposedException) { }
                old.Dispose();
            }
        }

        _ = DebouncedSaveVolumeAsync(volume, nextCts);
    }

    private async Task DebouncedSaveVolumeAsync(double volume, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(300, cts.Token).ConfigureAwait(false);
            if (_disposed)
            {
                return;
            }

            lock (_initLock)
            {
                if (!ReferenceEquals(_volumeSaveCts, cts))
                {
                    return;
                }
                _hasPendingVolumeSave = false;
            }

            await _musicPlayerSettings.SetVolumeAsync(volume).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _loggerService.WriteError($"音乐音量设置保存失败：{ex.Message}");
        }
        finally
        {
            lock (_initLock)
            {
                if (ReferenceEquals(_volumeSaveCts, cts))
                {
                    _volumeSaveCts = null;
                }
            }
            cts.Dispose();
        }
    }

    private void CancelVolumeSaveCts(out bool shouldFlush, out double pendingVolume)
    {
        CancellationTokenSource? cts;
        lock (_initLock)
        {
            cts = _volumeSaveCts;
            _volumeSaveCts = null;
            shouldFlush = _hasPendingVolumeSave;
            pendingVolume = _pendingVolume;
            _hasPendingVolumeSave = false;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException) { }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stoppingGraph = true;
        _captureSpectrumActive = false;
        _spectrumConsumerCount = 0;
        _spectrumConsumerActive = false;
        Interlocked.Increment(ref _playVersion);
        CancelLoadCts();
        CancelVolumeSaveCts(out bool shouldFlushVolume, out double pendingVolume);

        if (shouldFlushVolume)
        {
            _ = _musicPlayerSettings.SetVolumeAsync(pendingVolume);
        }

        DisposeCore();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stoppingGraph = true;
        _captureSpectrumActive = false;
        _spectrumConsumerCount = 0;
        _spectrumConsumerActive = false;
        Interlocked.Increment(ref _playVersion);
        CancelLoadCts();
        CancelVolumeSaveCts(out bool shouldFlushVolume, out double pendingVolume);

        if (shouldFlushVolume)
        {
            try
            {
                await _musicPlayerSettings.SetVolumeAsync(pendingVolume).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _loggerService.WriteError($"释放时保存音乐音量失败：{ex.Message}");
            }
        }

        DisposeCore();
    }

    private void DisposeCore()
    {
        AudioGraph? graph;
        AudioFrameOutputNode? frameNode;
        AudioDeviceOutputNode? deviceNode;
        MediaSourceAudioInputNode? inputNode;
        MediaSource? source;
        MediaPlayer? smtcPlayer;
        SystemMediaTransportControls? smtc;
        HttpClient? client;

        lock (_initLock)
        {
            graph = _audioGraph;
            _audioGraph = null;
            frameNode = _frameOutputNode;
            _frameOutputNode = null;
            deviceNode = _deviceOutputNode;
            _deviceOutputNode = null;
            inputNode = _mediaInputNode;
            _mediaInputNode = null;
            source = _currentMediaSource;
            _currentMediaSource = null;
            smtcPlayer = _smtcPlayer;
            _smtcPlayer = null;
            smtc = _smtc;
            _smtc = null;
            client = _httpClient;
            _httpClient = null;
        }

        if (graph is not null)
        {
            graph.QuantumStarted -= OnQuantumStarted;
            try
            {
                graph.Stop();
            }
            catch { }
        }

        // 有界等待正在执行的 FFT quantum 结束（最多 ~50ms），避免 Dispose 并发踩踏。
        long deadline = Environment.TickCount64 + 50;
        var spinWait = new SpinWait();
        while (Interlocked.CompareExchange(ref _isProcessingQuantum, 0, 0) == 1 && Environment.TickCount64 < deadline)
        {
            spinWait.SpinOnce();
        }

        if (inputNode is not null)
        {
            inputNode.MediaSourceCompleted -= OnMediaInputCompleted;
            inputNode.Dispose();
        }

        source?.Reset();
        source?.Dispose();
        frameNode?.Dispose();
        deviceNode?.Dispose();
        graph?.Dispose();

        if (smtc is not null)
        {
            smtc.ButtonPressed -= OnSmtcButtonPressed;
            smtc.IsEnabled = false;
        }
        smtcPlayer?.Dispose();
        client?.Dispose();

        _spectrumAnalyzer.Reset();
        CancelSleepTimer();
        _graphLock.Dispose();
        _coverDownloadSemaphore.Dispose();
        _inflightCoverDownloads.Clear();

        lock (_playlistLock)
        {
            _playlist.Clear();
            _trackMap.Clear();
            _schemas.Clear();
            _albumMaps.Clear();
            _playHistory.Clear();
            _favoriteTrackKeys.Clear();
            _favoriteTrackKeyOrder.Clear();
        }

        CurrentTrack = null;
        CurrentPlayerId = 0;
        _currentTrackKey = string.Empty;
        _isPlaying = false;
        _isLoading = false;
    }
}
