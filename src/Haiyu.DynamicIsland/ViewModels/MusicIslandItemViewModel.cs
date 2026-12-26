using Haiyu.Controls;
using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Models.Music;

namespace Haiyu.DynamicIsland.ViewModels;

/// <summary>
/// 灵动岛音乐胶囊 ViewModel
/// </summary>
public sealed partial class MusicIslandItemViewModel
    : DynamicIslandCapsuleViewModelBase<IMusicPlayerService>
{
    private static readonly Color DefaultAccent = Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8);

    private readonly Dictionary<int, Album> _albumLookup = new();
    private readonly Dictionary<string, Category> _categoryLookup = new(StringComparer.Ordinal);
    private CancellationTokenSource? _catalogCts;
    private DispatcherQueueTimer? _progressTimer;
    private MusicSchema? _schema;
    private int _activeAlbumId;
    private string _activeQueueKey = string.Empty;
    private long _displayedTrackId;
    private bool _catalogLoaded;
    private bool _isLoadingCatalog;
    private bool _suppressSeek;
    private bool _isUserSeeking;
    private bool _isSyncingCatalog;
    private bool _isSyncingFromService;

    public MusicIslandItemViewModel(
        IDynamicIslandService islandService,
        IMusicPlayerService service
    )
        : base(islandService, service)
    {
        AccentColor = DefaultAccent;
        SyncPreferencesFromService();
        IsPlaying = service.IsPlaying;

        Service.CurrentTrackChanged += OnServiceCurrentTrackChanged;
        Service.PlaybackStateChanged += OnServicePlaybackStateChanged;
        Service.PlaylistChanged += OnServicePlaylistChanged;
        Service.PlaybackError += OnServicePlaybackError;
        Service.PlaybackModeChanged += OnServicePlaybackModeChanged;
        Service.VisualizerModeChanged += OnServiceVisualizerModeChanged;
        Service.FavoritesChanged += OnServiceFavoritesChanged;
        Service.PreferencesChanged += OnServicePreferencesChanged;
    }

    public IMusicPlayerService PlayerService => Service;

    public override string Id => "music";

    public override string Kind => "music";

    public override int Priority => 10;

    public override bool CanExtend => true;

    public override bool IsPreloaded => false;

    public ObservableCollection<Category> Categories { get; } = new();

    public ObservableCollection<Album> FilteredAlbums { get; } = new();

    public ObservableCollection<MusicTrackItem> PlaylistTracks { get; } = new();

    [ObservableProperty]
    public partial string Title { get; set; } = "Wuwa Music";

    [ObservableProperty]
    public partial string Artist { get; set; } = "点击播放加载在线曲库";

    [ObservableProperty]
    public partial string Album { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrentGlyph { get; set; } = "\uE8D6";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayPauseGlyph))]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoadingVisibility))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsShuffle { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(PlaybackModeGlyph),
        nameof(PlaybackModeToolTip),
        nameof(IsPlaybackModeHighlighted)
    )]
    public partial MusicPlaybackMode PlaybackMode { get; set; } = MusicPlaybackMode.Sequence;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisualizerEnabled), nameof(VisualizerModeToolTip))]
    public partial MusicVisualizerMode VisualizerMode { get; set; } = MusicVisualizerMode.MirrorBars;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentTrackLikeGlyph), nameof(CurrentTrackLikeToolTip))]
    public partial bool IsCurrentTrackLiked { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(AlbumPickerVisibility),
        nameof(EmptyFavoritesVisibility)
    )]
    public partial bool IsFavoritesViewActive { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(EmptyFavoritesVisibility)
    )]
    public partial int FavoriteCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuteGlyph))]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial double Volume { get; set; } = 72.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PositionText))]
    public partial double PositionSeconds { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationText))]
    public partial double DurationSeconds { get; set; }

    [ObservableProperty]
    public partial double ProgressPercent { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusMessage), nameof(StatusVisibility))]
    public partial string StatusMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Category? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial Album? SelectedAlbum { get; set; }

    [ObservableProperty]
    public partial MusicTrackItem? SelectedTrack { get; set; }

    public string PositionText => FormatSeconds(PositionSeconds);

    public string DurationText => FormatSeconds(DurationSeconds);

    public string PlayPauseGlyph => IsPlaying ? "\uE769" : "\uE768";

    public string MuteGlyph => IsMuted || Volume <= 0.01 ? "\uE74F" : "\uE767";

    public string PlaybackModeGlyph =>
        PlaybackMode switch
        {
            MusicPlaybackMode.Shuffle => "\uE8B1",
            MusicPlaybackMode.SingleLoop => "\uE8ED",
            _ => "\uE8EE",
        };

    public string PlaybackModeToolTip =>
        PlaybackMode switch
        {
            MusicPlaybackMode.Shuffle => LanguageService.GetString("MusicCapsules_RandomPlayer"),
            MusicPlaybackMode.SingleLoop => LanguageService.GetString("MusicCapsules_RepeatSinglePlayer"),
            _ => LanguageService.GetString("MusicCapsules_SequentialLoopPlayer"),
        };

    public bool IsPlaybackModeHighlighted => PlaybackMode != MusicPlaybackMode.Sequence;

    public bool IsVisualizerEnabled => VisualizerMode != MusicVisualizerMode.Off;

    public string VisualizerModeToolTip =>
        VisualizerMode switch
        {
            MusicVisualizerMode.MirrorBars => LanguageService.GetString("MusicCapsules_MirroredColumnar"),
            MusicVisualizerMode.Fan => LanguageService.GetString("MusicCapsules_SectorPie "),
            MusicVisualizerMode.Wave => LanguageService.GetString("MusicCapsules_SymmetricalWave"),
            MusicVisualizerMode.RingWave => LanguageService.GetString("MusicCapsules_CentralHalo"),
            _ => LanguageService.GetString("MusicCapsules_Closed"),
        };

    public string CurrentTrackLikeGlyph => IsCurrentTrackLiked ? "\uEB52" : "\uEB51";

    public string CurrentTrackLikeToolTip => IsCurrentTrackLiked ? LanguageService.GetString("MusicCapsules_CancelLikeSong") : LanguageService.GetString("MusicCapsules_LikeSong");


    public Visibility AlbumPickerVisibility => IsFavoritesViewActive ? Visibility.Collapsed : Visibility.Visible;

    public Visibility EmptyFavoritesVisibility =>
        IsFavoritesViewActive && PlaylistTracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;


    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

    public Visibility StatusVisibility => HasStatusMessage ? Visibility.Visible : Visibility.Collapsed;

    public Visibility LoadingVisibility => IsLoading ? Visibility.Visible : Visibility.Collapsed;

    protected override void OnCapsuleActivated()
    {
        if (!_catalogLoaded && !_isLoadingCatalog)
        {
            _ = LoadCatalogAsync(forceRefresh: false);
        }
        else if (Service.CurrentTrack is not null)
        {
            ApplyTrackMetadata(Service.CurrentTrack);
            SyncTimelineFromService();
        }
    }

    protected override void OnStateChanged(DynamicIslandState state)
    {
        if (state is DynamicIslandState.Expanded or DynamicIslandState.Extended
            && !_catalogLoaded
            && !_isLoadingCatalog)
        {
            _ = LoadCatalogAsync(forceRefresh: false);
        }

        if (state == DynamicIslandState.Extended)
        {
            UpdateProgressTimer();
        }
    }

    partial void OnIsPlayingChanged(bool value)
    {
        UpdateProgressTimer();
    }

    partial void OnIsShuffleChanged(bool value)
    {
        if (_isSyncingFromService)
        {
            return;
        }

        Service.IsShuffle = value;
    }

    partial void OnPlaybackModeChanged(MusicPlaybackMode value)
    {
        if (_isSyncingFromService)
        {
            return;
        }

        _isSyncingFromService = true;
        try
        {
            IsShuffle = value == MusicPlaybackMode.Shuffle;
        }
        finally
        {
            _isSyncingFromService = false;
        }

        Service.PlaybackMode = value;
    }

    partial void OnVisualizerModeChanged(MusicVisualizerMode value)
    {
        if (_isSyncingFromService)
        {
            return;
        }

        Service.VisualizerMode = value;
    }

    partial void OnIsMutedChanged(bool value)
    {
        if (_isSyncingFromService)
        {
            return;
        }

        Service.IsMuted = value;
    }

    partial void OnVolumeChanged(double value)
    {
        OnPropertyChanged(nameof(MuteGlyph));
        if (_isSyncingFromService)
        {
            return;
        }

        double clamped = Math.Clamp(value, 0.0, 100.0);
        Service.Volume = clamped / 100.0;
        if (clamped > 0.01 && IsMuted)
        {
            IsMuted = false;
        }
    }

    partial void OnProgressPercentChanged(double value)
    {
        double clamped = double.IsFinite(value) ? Math.Clamp(value, 0.0, 100.0) : 0.0;
        if (!_suppressSeek && !_isUserSeeking && DurationSeconds > 0.0)
        {
            var targetSeconds = DurationSeconds * clamped / 100.0;
            PositionSeconds = targetSeconds;
            Service.Seek(TimeSpan.FromSeconds(targetSeconds));
        }
    }

    partial void OnSelectedCategoryChanged(Category? value)
    {
        if (_isSyncingCatalog)
        {
            return;
        }

        PopulateAlbumsForCategory(value);
    }

    partial void OnSelectedAlbumChanged(Album? value)
    {
        if (_isSyncingCatalog)
        {
            return;
        }

        if (IsFavoritesViewActive)
        {
            IsFavoritesViewActive = false;
        }

        PopulateTracksForAlbum(value);
    }

    public void BeginSeek()
    {
        _isUserSeeking = true;
    }

    public void PreviewSeek(double percent)
    {
        if (!_isUserSeeking || DurationSeconds <= 0.0)
        {
            return;
        }

        double clamped = double.IsFinite(percent) ? Math.Clamp(percent, 0.0, 100.0) : 0.0;
        PositionSeconds = DurationSeconds * clamped / 100.0;
    }

    public void CommitSeek(double percent)
    {
        double clamped = double.IsFinite(percent) ? Math.Clamp(percent, 0.0, 100.0) : 0.0;
        bool wasSeeking = _isUserSeeking;
        _isUserSeeking = false;

        if (!wasSeeking || DurationSeconds <= 0.0)
        {
            return;
        }

        double targetSeconds = DurationSeconds * clamped / 100.0;
        _suppressSeek = true;
        ProgressPercent = clamped;
        PositionSeconds = targetSeconds;
        _suppressSeek = false;
        Service.Seek(TimeSpan.FromSeconds(targetSeconds));
    }

    [RelayCommand]
    private async Task TogglePlayPauseAsync()
    {
        if (IsPlaying)
        {
            await Service.PauseTask();
            return;
        }

        StatusMessage = string.Empty;
        if (!_catalogLoaded && !_isLoadingCatalog)
        {
            await LoadCatalogAsync(forceRefresh: false);
        }

        IsLoading = true;
        try
        {
            await Service.PlayTask();
        }
        finally
        {
            if (!IsDisposed)
            {
                IsLoading = false;
            }
        }
    }

    [RelayCommand]
    private async Task PreviousTrackAsync()
    {
        StatusMessage = string.Empty;
        IsLoading = true;
        try
        {
            await Service.PreviousAsync();
        }
        finally
        {
            if (!IsDisposed)
            {
                IsLoading = false;
            }
        }
    }

    [RelayCommand]
    private async Task NextTrackAsync()
    {
        StatusMessage = string.Empty;
        IsLoading = true;
        try
        {
            await Service.NextAsync();
        }
        finally
        {
            if (!IsDisposed)
            {
                IsLoading = false;
            }
        }
    }

    [RelayCommand]
    private void ToggleShuffle()
    {
        IsShuffle = !IsShuffle;
    }

    [RelayCommand]
    private void CyclePlaybackMode()
    {
        PlaybackMode = PlaybackMode switch
        {
            MusicPlaybackMode.Sequence => MusicPlaybackMode.Shuffle,
            MusicPlaybackMode.Shuffle => MusicPlaybackMode.SingleLoop,
            _ => MusicPlaybackMode.Sequence,
        };
    }

    [RelayCommand]
    private void CycleVisualizerMode()
    {
        VisualizerMode = VisualizerMode switch
        {
            MusicVisualizerMode.MirrorBars => MusicVisualizerMode.Fan,
            MusicVisualizerMode.Fan => MusicVisualizerMode.Wave,
            MusicVisualizerMode.Wave => MusicVisualizerMode.RingWave,
            MusicVisualizerMode.RingWave => MusicVisualizerMode.Off,
            _ => MusicVisualizerMode.MirrorBars,
        };
    }

    [RelayCommand]
    private async Task ToggleLikeCurrentTrackAsync()
    {
        long targetId = Service.CurrentPlayerId > 0 ? Service.CurrentPlayerId : _displayedTrackId;
        if (targetId <= 0)
        {
            return;
        }

        await Service.ToggleFavoriteAsync(targetId);
    }

    [RelayCommand]
    private async Task ToggleLikeTrackAsync(MusicTrackItem? item)
    {
        if (item is null)
        {
            return;
        }

        await Service.ToggleFavoriteAsync(item.Track.Id);
    }

    [RelayCommand]
    private void ToggleFavoritesView()
    {
        IsFavoritesViewActive = true;
        PopulateFavoriteTracks();
    }

    [RelayCommand]
    private void ToggleMute()
    {
        IsMuted = !IsMuted;
    }

    [RelayCommand]
    private void SelectCategory(Category? category)
    {
        if (category is null)
        {
            return;
        }

        bool wasFavorites = IsFavoritesViewActive;
        if (wasFavorites)
        {
            IsFavoritesViewActive = false;
        }

        if (ReferenceEquals(SelectedCategory, category))
        {
            if (wasFavorites)
            {
                PopulateAlbumsForCategory(category, SelectedAlbum);
            }
            return;
        }

        SelectedCategory = category;
    }

    [RelayCommand]
    private async Task SelectTrackAsync(MusicTrackItem? item)
    {
        if (item is null)
        {
            return;
        }

        StatusMessage = string.Empty;

        // 若点选了正在浏览的新列表（专辑或我喜欢）中的曲目，将服务播放队列切换到该列表。
        string desiredQueueKey = IsFavoritesViewActive
            ? "__favorites__"
            : $"album:{SelectedAlbum?.Id ?? 0}";
        if (!string.Equals(desiredQueueKey, _activeQueueKey, StringComparison.Ordinal))
        {
            var tracks = PlaylistTracks.Select(x => x.Track).ToList();
            Service.AddMusicPlayerItems(tracks, clearExisting: true);
            _activeQueueKey = desiredQueueKey;
            _activeAlbumId = IsFavoritesViewActive ? 0 : (SelectedAlbum?.Id ?? 0);
        }

        SelectedTrack = item;
        ApplyTrackMetadata(item.Track);

        IsLoading = true;
        try
        {
            await Service.PlayTrackAsync(item.Track);
        }
        finally
        {
            if (!IsDisposed)
            {
                IsLoading = false;
            }
        }
    }

    [RelayCommand]
    private async Task RefreshCatalogAsync()
    {
        await LoadCatalogAsync(forceRefresh: true);
    }

    private async Task LoadCatalogAsync(bool forceRefresh)
    {
        if (IsDisposed || (_isLoadingCatalog && !forceRefresh))
        {
            return;
        }

        CancelCatalogLoad();
        var cts = new CancellationTokenSource();
        _catalogCts = cts;
        var token = cts.Token;

        _isLoadingCatalog = true;
        IsLoading = true;
        StatusMessage = string.Empty;

        try
        {
            await Service.InitClientAsync();
            SyncPreferencesFromService();
            var schema = await Service.GetMusicSchema();
            if (IsDisposed || token.IsCancellationRequested)
            {
                return;
            }

            if (schema is null || schema.Tracks.Count == 0)
            {
                StatusMessage = "曲库清单加载失败，点击刷新重试";
                return;
            }

            _schema = schema;
            _catalogLoaded = true;

            _albumLookup.Clear();
            foreach (var album in schema.Albums)
            {
                _albumLookup[album.Id] = album;
            }

            _categoryLookup.Clear();
            foreach (var category in schema.Categories)
            {
                _categoryLookup[category.Id] = category;
            }

            _isSyncingCatalog = true;
            try
            {
                Categories.Clear();
                foreach (var category in schema.Categories)
                {
                    Categories.Add(category);
                }

                var preferredAlbum = Service.LastAlbumId > 0
                    ? schema.Albums.FirstOrDefault(a => a.Id == Service.LastAlbumId)
                    : null;
                var defaultAlbum = preferredAlbum
                    ?? schema.Albums.FirstOrDefault(a => a.Id == schema.DefaultAlbumId)
                    ?? schema.Albums.FirstOrDefault();
                var defaultCategory = defaultAlbum is not null
                    ? Categories.FirstOrDefault(c => string.Equals(c.Id, defaultAlbum.CategoryId, StringComparison.Ordinal))
                    : Categories.FirstOrDefault();

                SelectedCategory = defaultCategory;
                PopulateAlbumsForCategory(defaultCategory, defaultAlbum);

                if (SelectedAlbum is not null && !IsFavoritesViewActive)
                {
                    PopulateTracksForAlbum(SelectedAlbum);
                    var seedTracks = PlaylistTracks.Select(x => x.Track).ToList();
                    if (!Service.IsPlaying && Service.CurrentTrack is null && seedTracks.Count > 0)
                    {
                        Service.AddMusicPlayerItems(seedTracks, clearExisting: true);
                        _activeAlbumId = SelectedAlbum.Id;
                        _activeQueueKey = $"album:{SelectedAlbum.Id}";
                        var initialTrack = Service.LastTrackId > 0
                            ? seedTracks.FirstOrDefault(t => t.Id == Service.LastTrackId) ?? seedTracks[0]
                            : seedTracks[0];
                        ApplyTrackMetadata(initialTrack);
                    }
                }
                else if (IsFavoritesViewActive)
                {
                    PopulateFavoriteTracks();
                }
            }
            finally
            {
                _isSyncingCatalog = false;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                StatusMessage = $"曲库加载异常：{ex.Message}";
            }
        }
        finally
        {
            _isLoadingCatalog = false;
            if (!IsDisposed)
            {
                IsLoading = false;
            }
        }
    }

    private void PopulateAlbumsForCategory(Category? category, Album? preferredAlbum = null)
    {
        FilteredAlbums.Clear();
        if (_schema is null)
        {
            SelectedAlbum = null;
            return;
        }

        IEnumerable<Album> albums = category is null
            ? _schema.Albums
            : _schema.Albums.Where(a => string.Equals(a.CategoryId, category.Id, StringComparison.Ordinal));

        foreach (var album in albums)
        {
            FilteredAlbums.Add(album);
        }

        var next = preferredAlbum is not null && FilteredAlbums.Contains(preferredAlbum)
            ? preferredAlbum
            : FilteredAlbums.FirstOrDefault();

        bool prevSync = _isSyncingCatalog;
        _isSyncingCatalog = true;
        try
        {
            SelectedAlbum = next;
        }
        finally
        {
            _isSyncingCatalog = prevSync;
        }

        PopulateTracksForAlbum(next);
    }

    private void PopulateTracksForAlbum(Album? album)
    {
        PlaylistTracks.Clear();
        if (_schema is null || album is null)
        {
            OnPropertyChanged(nameof(EmptyFavoritesVisibility));
            return;
        }

        var tracks = _schema.Tracks.Where(t => t.AlbumId == album.Id);
        var accent = ParseHexColor(album.AccentColor, DefaultAccent);
        var glyph = ResolveCategoryGlyph(album.CategoryId);

        foreach (var track in tracks)
        {
            string subtitle = string.IsNullOrWhiteSpace(track.LanguageLabel)
                ? album.Name
                : $"{album.Name} · {track.LanguageLabel}";
            var item = new MusicTrackItem(track, subtitle, accent, glyph)
            {
                IsCurrent = track.Id == Service.CurrentPlayerId,
                IsLiked = Service.IsFavorite(track.Id),
            };
            PlaylistTracks.Add(item);
        }

        OnPropertyChanged(nameof(EmptyFavoritesVisibility));
    }

    private void PopulateFavoriteTracks()
    {
        PlaylistTracks.Clear();
        if (_schema is null)
        {
            OnPropertyChanged(nameof(EmptyFavoritesVisibility));
            return;
        }

        var trackLookup = _schema.Tracks.ToDictionary(t => t.Id);
        foreach (long trackId in Service.FavoriteTrackIds)
        {
            if (!trackLookup.TryGetValue(trackId, out var track))
            {
                continue;
            }

            Color accent = DefaultAccent;
            string glyph = ResolveCategoryGlyph(track.CategoryId);
            string subtitle = track.LanguageLabel ?? track.CategoryId;
            if (_albumLookup.TryGetValue(track.AlbumId, out var album))
            {
                accent = ParseHexColor(album.AccentColor, DefaultAccent);
                glyph = ResolveCategoryGlyph(album.CategoryId);
                subtitle = string.IsNullOrWhiteSpace(track.LanguageLabel)
                    ? album.Name
                    : $"{album.Name} · {track.LanguageLabel}";
            }

            var item = new MusicTrackItem(track, subtitle, accent, glyph)
            {
                IsCurrent = track.Id == Service.CurrentPlayerId,
                IsLiked = true,
            };
            PlaylistTracks.Add(item);
        }

        OnPropertyChanged(nameof(EmptyFavoritesVisibility));
    }

    private void SyncPreferencesFromService()
    {
        _isSyncingFromService = true;
        try
        {
            Volume = Math.Clamp(Service.Volume * 100.0, 0.0, 100.0);
            IsMuted = Service.IsMuted;
            PlaybackMode = Service.PlaybackMode;
            VisualizerMode = Service.VisualizerMode;
            IsShuffle = Service.IsShuffle;
            FavoriteCount = Service.FavoriteTrackIds.Count;
            long targetId = Service.CurrentPlayerId > 0 ? Service.CurrentPlayerId : _displayedTrackId;
            IsCurrentTrackLiked = targetId > 0 && Service.IsFavorite(targetId);
        }
        finally
        {
            _isSyncingFromService = false;
        }
    }

    private void ApplyTrackMetadata(MusicTrack? track)
    {
        if (track is null)
        {
            return;
        }

        _displayedTrackId = track.Id;
        IsCurrentTrackLiked = Service.IsFavorite(track.Id);
        Title = track.Title;
        if (_albumLookup.TryGetValue(track.AlbumId, out var album))
        {
            Album = album.Name;
            Artist = string.IsNullOrWhiteSpace(track.LanguageLabel)
                ? album.Name
                : $"{album.Name} · {track.LanguageLabel}";
            AccentColor = ParseHexColor(album.AccentColor, DefaultAccent);
            CurrentGlyph = ResolveCategoryGlyph(album.CategoryId);
        }
        else
        {
            Album = string.Empty;
            Artist = track.LanguageLabel ?? track.CategoryId;
            AccentColor = DefaultAccent;
            CurrentGlyph = ResolveCategoryGlyph(track.CategoryId);
        }

        DurationSeconds = track.DurationSeconds > 0
            ? track.DurationSeconds
            : Service.Duration.TotalSeconds;

        foreach (var item in PlaylistTracks)
        {
            item.IsCurrent = item.Track.Id == track.Id;
        }
    }

    private void SyncTimelineFromService()
    {
        if (_isUserSeeking)
        {
            return;
        }

        double duration = Service.Duration.TotalSeconds;
        if (duration <= 0.0 && Service.CurrentTrack is { DurationSeconds: > 0 } current)
        {
            duration = current.DurationSeconds;
        }

        double position = Service.Position.TotalSeconds;
        if (duration > 0.0 && position > duration)
        {
            position = duration;
        }

        _suppressSeek = true;
        DurationSeconds = duration;
        PositionSeconds = position;
        ProgressPercent = duration > 0.0 ? Math.Clamp(position * 100.0 / duration, 0.0, 100.0) : 0.0;
        _suppressSeek = false;
    }

    private void UpdateProgressTimer()
    {
        if (IsPlaying && !IsDisposed)
        {
            if (_progressTimer is null)
            {
                _progressTimer = DispatcherQueue.CreateTimer();
                _progressTimer.Interval = TimeSpan.FromMilliseconds(250);
                _progressTimer.Tick += OnProgressTimerTick;
            }

            if (!_progressTimer.IsRunning)
            {
                _progressTimer.Start();
            }
        }
        else
        {
            _progressTimer?.Stop();
        }
    }

    private void OnProgressTimerTick(DispatcherQueueTimer sender, object args)
    {
        SyncTimelineFromService();
    }

    private void OnServiceCurrentTrackChanged(object? sender, MusicTrack? track)
    {
        RunOnUIThread(() =>
        {
            ApplyTrackMetadata(track);
            SyncTimelineFromService();
        });
    }

    private void OnServicePlaybackStateChanged(object? sender, bool playing)
    {
        RunOnUIThread(() =>
        {
            IsPlaying = playing;
            if (!playing)
            {
                SyncTimelineFromService();
            }
        });
    }

    private void OnServicePlaylistChanged(object? sender, EventArgs e)
    {
        RunOnUIThread(() =>
        {
            long currentId = Service.CurrentPlayerId;
            foreach (var item in PlaylistTracks)
            {
                item.IsCurrent = item.Track.Id == currentId;
            }
        });
    }

    private void OnServicePlaybackError(object? sender, string message)
    {
        RunOnUIThread(() =>
        {
            StatusMessage = message;
            IsLoading = false;
        });
    }

    private void OnServicePlaybackModeChanged(object? sender, MusicPlaybackMode mode)
    {
        RunOnUIThread(() =>
        {
            _isSyncingFromService = true;
            try
            {
                PlaybackMode = mode;
                IsShuffle = mode == MusicPlaybackMode.Shuffle;
            }
            finally
            {
                _isSyncingFromService = false;
            }
        });
    }

    private void OnServiceVisualizerModeChanged(object? sender, MusicVisualizerMode mode)
    {
        RunOnUIThread(() =>
        {
            _isSyncingFromService = true;
            try
            {
                VisualizerMode = mode;
            }
            finally
            {
                _isSyncingFromService = false;
            }
        });
    }

    private void OnServiceFavoritesChanged(object? sender, EventArgs e)
    {
        RunOnUIThread(() =>
        {
            FavoriteCount = Service.FavoriteTrackIds.Count;
            long targetId = Service.CurrentPlayerId > 0 ? Service.CurrentPlayerId : _displayedTrackId;
            IsCurrentTrackLiked = targetId > 0 && Service.IsFavorite(targetId);

            if (IsFavoritesViewActive)
            {
                PopulateFavoriteTracks();
            }
            else
            {
                foreach (var item in PlaylistTracks)
                {
                    item.IsLiked = Service.IsFavorite(item.Track.Id);
                }
            }
        });
    }

    private void OnServicePreferencesChanged(object? sender, EventArgs e)
    {
        RunOnUIThread(SyncPreferencesFromService);
    }

    private static string ResolveCategoryGlyph(string? categoryId) =>
        categoryId switch
        {
            "ost" => "\uE8D6",
            "remix" => "\uE7F6",
            "single" => "\uEC4F",
            "collab" => "\uE90B",
            _ => "\uE8D6",
        };

    private static Color ParseHexColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return fallback;
        }

        string cleaned = hex.Trim().TrimStart('#');
        if (cleaned.Length == 6
            && byte.TryParse(cleaned.AsSpan(0, 2), System.Globalization.NumberStyles.HexNumber, null, out byte r)
            && byte.TryParse(cleaned.AsSpan(2, 2), System.Globalization.NumberStyles.HexNumber, null, out byte g)
            && byte.TryParse(cleaned.AsSpan(4, 2), System.Globalization.NumberStyles.HexNumber, null, out byte b))
        {
            return Color.FromArgb(0xFF, r, g, b);
        }

        if (cleaned.Length == 8
            && byte.TryParse(cleaned.AsSpan(0, 2), System.Globalization.NumberStyles.HexNumber, null, out byte a)
            && byte.TryParse(cleaned.AsSpan(2, 2), System.Globalization.NumberStyles.HexNumber, null, out r)
            && byte.TryParse(cleaned.AsSpan(4, 2), System.Globalization.NumberStyles.HexNumber, null, out g)
            && byte.TryParse(cleaned.AsSpan(6, 2), System.Globalization.NumberStyles.HexNumber, null, out b))
        {
            return Color.FromArgb(a, r, g, b);
        }

        return fallback;
    }

    private static string FormatSeconds(double totalSeconds)
    {
        int seconds = Math.Max(0, (int)Math.Floor(totalSeconds));
        int mins = seconds / 60;
        int secs = seconds % 60;
        return $"{mins:D2}:{secs:D2}";
    }

    private void CancelCatalogLoad()
    {
        var cts = Interlocked.Exchange(ref _catalogCts, null);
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

    protected override void OnDisposing()
    {
        CancelCatalogLoad();

        Service.CurrentTrackChanged -= OnServiceCurrentTrackChanged;
        Service.PlaybackStateChanged -= OnServicePlaybackStateChanged;
        Service.PlaylistChanged -= OnServicePlaylistChanged;
        Service.PlaybackError -= OnServicePlaybackError;
        Service.PlaybackModeChanged -= OnServicePlaybackModeChanged;
        Service.VisualizerModeChanged -= OnServiceVisualizerModeChanged;
        Service.FavoritesChanged -= OnServiceFavoritesChanged;
        Service.PreferencesChanged -= OnServicePreferencesChanged;

        if (_progressTimer is not null)
        {
            _progressTimer.Stop();
            _progressTimer.Tick -= OnProgressTimerTick;
            _progressTimer = null;
        }

        Categories.Clear();
        FilteredAlbums.Clear();
        PlaylistTracks.Clear();
        _albumLookup.Clear();
        _categoryLookup.Clear();
        _schema = null;
    }
}
