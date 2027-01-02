using Haiyu.Controls;
using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.Controls;
using Haiyu.DynamicIsland.Helpers;
using Haiyu.DynamicIsland.Messages;
using Haiyu.DynamicIsland.Models;
using Haiyu.DynamicIsland.Models.Music;
using Waves.Core.Helpers;
using Windows.ApplicationModel.DataTransfer;

namespace Haiyu.DynamicIsland.ViewModels;

/// <summary>
/// 灵动岛音乐胶囊 ViewModel（支持鸣潮 / 战双双曲库分离、按源收藏与全库实时搜索）。
/// </summary>
public sealed partial class MusicIslandItemViewModel
    : DynamicIslandCapsuleViewModelBase<IMusicPlayerService>
{
    private const double WheelDeltaPerNotch = 120.0;
    private const double VolumePercentPerNotch = 5.0;
    private const double WheelDeltaPerPercentPoint = WheelDeltaPerNotch / VolumePercentPerNotch;

    private readonly Dictionary<MusicSourceId, MusicSchema> _schemas = new();
    private readonly Dictionary<MusicSourceId, Dictionary<int, Album>> _albumLookups = new();
    private readonly Dictionary<MusicSourceId, Dictionary<long, MusicTrack>> _trackLookups = new();
    private readonly HashSet<string> _pendingCoverLoads = new(StringComparer.Ordinal);
    private CancellationTokenSource? _catalogCts;
    private DispatcherQueueTimer? _progressTimer;
    private MusicSchema? _browsingSchema;
    private string _activeQueueKey = string.Empty;
    private string _displayedTrackKey = string.Empty;
    private MusicSourceId _displayedSource = MusicSourceId.Wuwa;
    private long _displayedTrackId;
    private bool _initialLoadStarted;
    private bool _isLoadingCatalog;
    private bool _suppressSeek;
    private bool _isUserSeeking;
    private bool _isSyncingCatalog;
    private bool _isSyncingFromService;
    private double _volumeWheelDeltaRemainder;

    public MusicIslandItemViewModel(
        IDynamicIslandService islandService,
        IMusicPlayerService service
    )
        : base(islandService, service)
    {
        AccentColor = MusicSourceRegistry.WuwaDefaultAccent;
        SyncPreferencesFromService();
        IsPlaying = service.IsPlaying;
        PlayingSource = service.CurrentTrack?.Source ?? service.LastSource;
        BrowsingSource = PlayingSource;

        Service.CurrentTrackChanged += OnServiceCurrentTrackChanged;
        Service.PlaybackStateChanged += OnServicePlaybackStateChanged;
        Service.PlaylistChanged += OnServicePlaylistChanged;
        Service.PlaybackError += OnServicePlaybackError;
        Service.PlaybackModeChanged += OnServicePlaybackModeChanged;
        Service.VisualizerModeChanged += OnServiceVisualizerModeChanged;
        Service.FavoritesChanged += OnServiceFavoritesChanged;
        Service.PreferencesChanged += OnServicePreferencesChanged;
        Service.SleepTimerChanged += OnServiceSleepTimerChanged;
        SyncSleepTimerState();

        Messenger.Register<MusicIslandItemViewModel, SelectMusicCategoryMessage>(
            this,
            static (recipient, message) => recipient.SelectCategory(message.CategoryItem)
        );
        Messenger.Register<MusicIslandItemViewModel, ToggleLikeMusicTrackMessage>(
            this,
            static (recipient, message) => _ = recipient.ToggleLikeTrackAsync(message.TrackItem)
        );
        Messenger.Register<MusicIslandItemViewModel, RequestMusicCoverMessage>(
            this,
            static (recipient, message) => recipient.RequestCoverThumbnail(message.Source, message.CoverPath)
        );
    }

    public IMusicPlayerService PlayerService => Service;

    public override string Id => "music";

    public override string Kind => "music";

    public override DynamicIslandPriority Priority => DynamicIslandPriority.Media;

    public override bool CanExtend => true;

    public override bool IsPreloaded => false;

    public ObservableCollection<MusicCategoryItem> Categories { get; } = new();

    public ObservableCollection<MusicAlbumItem> FilteredAlbums { get; } = new();

    public ObservableCollection<MusicTrackItem> PlaylistTracks { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayingSourceName))]
    public partial MusicSourceId PlayingSource { get; set; } = MusicSourceId.Wuwa;

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(IsWuwaSelected),
        nameof(IsPunishSelected),
        nameof(IsFlatCatalogMode),
        nameof(CategoriesVisibility),
        nameof(FlatAllChipVisibility),
        nameof(IsAllTracksChipActive),
        nameof(AllTracksChipLabel),
        nameof(AlbumPickerVisibility),
        nameof(EmptyListVisibility),
        nameof(EmptyListMessage)
    )]
    public partial MusicSourceId BrowsingSource { get; set; } = MusicSourceId.Wuwa;

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(HasSearchQuery),
        nameof(ClearSearchVisibility),
        nameof(AlbumPickerVisibility),
        nameof(EmptyListVisibility),
        nameof(EmptyListMessage)
    )]
    public partial string SearchQuery { get; set; } = string.Empty;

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
    [NotifyPropertyChangedFor(nameof(LoadingVisibility), nameof(EmptyListVisibility))]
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
        nameof(IsAllTracksChipActive),
        nameof(EmptyListVisibility),
        nameof(EmptyListMessage)
    )]
    public partial bool IsFavoritesViewActive { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoritesCountText), nameof(FavoritesCountVisibility))]
    public partial int FavoriteCount { get; set; }

    public string FavoritesCountText => FavoriteCount > 0 ? FavoriteCount.ToString() : string.Empty;

    public Visibility FavoritesCountVisibility =>
        FavoriteCount > 0 ? Visibility.Visible : Visibility.Collapsed;

    [RelayCommand]
    private void CopyCurrentTrack()
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            return;
        }

        string text = string.IsNullOrWhiteSpace(Artist)
            ? $"{Title} [{PlayingSourceName}]"
            : $"{Title} - {Artist} [{PlayingSourceName}]";

        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuteGlyph))]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool AutoPauseOnGameLaunch { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SleepTimerBadgeVisibility), nameof(SleepTimerToolTip))]
    public partial bool IsSleepTimerActive { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SleepTimerBadgeVisibility), nameof(SleepTimerToolTip))]
    public partial string SleepTimerBadgeText { get; set; } = string.Empty;

    public Visibility SleepTimerBadgeVisibility =>
        IsSleepTimerActive && !string.IsNullOrEmpty(SleepTimerBadgeText)
            ? Visibility.Visible
            : Visibility.Collapsed;

    public string SleepTimerToolTip =>
        IsSleepTimerActive
            ? $"睡眠定时：{SleepTimerBadgeText}"
            : "睡眠定时与自动暂停";

    partial void OnAutoPauseOnGameLaunchChanged(bool value)
    {
        if (!_isSyncingFromService)
        {
            Service.AutoPauseOnGameLaunch = value;
        }
    }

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
    public partial MusicCategoryItem? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial MusicAlbumItem? SelectedAlbum { get; set; }

    [ObservableProperty]
    public partial MusicTrackItem? SelectedTrack { get; set; }

    [ObservableProperty]
    public partial ImageSource? CurrentCoverImage { get; set; }

    [ObservableProperty]
    public partial ImageSource? CurrentCoverThumbnail { get; set; }

    public bool IsWuwaSelected => BrowsingSource == MusicSourceId.Wuwa;

    public bool IsPunishSelected => BrowsingSource == MusicSourceId.Punish;

    public string PlayingSourceName =>
        PlayingSource == MusicSourceId.Punish ? "战双" : "鸣潮";

    public bool HasSearchQuery => !string.IsNullOrWhiteSpace(SearchQuery);

    public Visibility ClearSearchVisibility =>
        HasSearchQuery ? Visibility.Visible : Visibility.Collapsed;

    public bool IsFlatCatalogMode =>
        _browsingSchema is not null && ShouldUseFlatMode(_browsingSchema);

    private static bool ShouldUseFlatMode(MusicSchema schema) =>
        schema.Categories.Count == 0;

    private static bool ShouldIncludeAllTracksAlbumOption(MusicSchema schema, int albumCount) =>
        albumCount > 1 && (schema.Source == MusicSourceId.Punish || schema.Categories.Count <= 1);

    public Visibility CategoriesVisibility =>
        IsFlatCatalogMode ? Visibility.Collapsed : Visibility.Visible;

    public Visibility FlatAllChipVisibility =>
        IsFlatCatalogMode ? Visibility.Visible : Visibility.Collapsed;

    public bool IsAllTracksChipActive => IsFlatCatalogMode && !IsFavoritesViewActive;

    public string AllTracksChipLabel
    {
        get
        {
            string label = "全部曲目";
            int count = _browsingSchema?.Tracks.Count ?? 0;
            return count > 0 ? $"{label} ({count})" : label;
        }
    }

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

    public string CurrentTrackLikeToolTip =>
        IsCurrentTrackLiked
            ? LanguageService.GetString("MusicCapsules_CancelLikeSong")
            : LanguageService.GetString("MusicCapsules_LikeSong");

    public Visibility AlbumPickerVisibility =>
        !IsFavoritesViewActive && !IsFlatCatalogMode && !HasSearchQuery
            ? Visibility.Visible
            : Visibility.Collapsed;

    public Visibility EmptyListVisibility =>
        !IsLoading && _browsingSchema is not null && PlaylistTracks.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;

    public string EmptyListMessage =>
        HasSearchQuery
            ? "没有找到匹配的曲目"
            : LanguageService.GetString("MusicCapsules_NoFavorites");

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

    public Visibility StatusVisibility => HasStatusMessage ? Visibility.Visible : Visibility.Collapsed;

    public Visibility LoadingVisibility => IsLoading ? Visibility.Visible : Visibility.Collapsed;

    protected override void OnCapsuleActivated()
    {
        if (!_initialLoadStarted && !_isLoadingCatalog)
        {
            _ = InitializeAndLoadAsync();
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
            && !_initialLoadStarted
            && !_isLoadingCatalog)
        {
            _ = InitializeAndLoadAsync();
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

    partial void OnSearchQueryChanged(string value)
    {
        if (_isSyncingCatalog)
        {
            return;
        }

        RefreshDisplayedTracks();
    }

    partial void OnSelectedCategoryChanged(MusicCategoryItem? value)
    {
        UpdateCategorySelectionState(IsFavoritesViewActive ? null : value);
        if (_isSyncingCatalog)
        {
            return;
        }

        PopulateAlbumsForCategory(value);
    }

    partial void OnSelectedAlbumChanged(MusicAlbumItem? value)
    {
        if (_isSyncingCatalog)
        {
            return;
        }

        if (IsFavoritesViewActive)
        {
            IsFavoritesViewActive = false;
            UpdateCategorySelectionState(SelectedCategory);
        }

        RefreshDisplayedTracks();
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
        if (!_initialLoadStarted && !_isLoadingCatalog)
        {
            await InitializeAndLoadAsync();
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
        var current = Service.CurrentTrack;
        MusicSourceId source = current?.Source ?? _displayedSource;
        long targetId = current?.Id ?? _displayedTrackId;
        if (targetId <= 0)
        {
            return;
        }

        await Service.ToggleFavoriteAsync(source, targetId);
    }

    [RelayCommand]
    private async Task ToggleLikeTrackAsync(MusicTrackItem? item)
    {
        if (item is null)
        {
            return;
        }

        await Service.ToggleFavoriteAsync(item.Track.Source, item.Track.Id);
    }

    [RelayCommand]
    private void ToggleFavoritesView()
    {
        IsFavoritesViewActive = true;
        UpdateCategorySelectionState(null);
        RefreshDisplayedTracks();
    }

    [RelayCommand]
    private void SelectAllTracks()
    {
        IsFavoritesViewActive = false;
        RefreshDisplayedTracks();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchQuery = string.Empty;
    }

    [RelayCommand]
    private void ToggleMute()
    {
        IsMuted = !IsMuted;
    }

    public void AdjustVolumeByWheel(int wheelDelta)
    {
        if (wheelDelta == 0)
        {
            return;
        }

        if (IsMuted && wheelDelta < 0)
        {
            _volumeWheelDeltaRemainder = 0.0;
            return;
        }

        if (_volumeWheelDeltaRemainder != 0.0
            && Math.Sign(wheelDelta) != Math.Sign(_volumeWheelDeltaRemainder))
        {
            _volumeWheelDeltaRemainder = 0.0;
        }

        double totalDelta = _volumeWheelDeltaRemainder + wheelDelta;
        int volumeDelta = (int)Math.Truncate(totalDelta / WheelDeltaPerPercentPoint);
        _volumeWheelDeltaRemainder = totalDelta - (volumeDelta * WheelDeltaPerPercentPoint);

        if (volumeDelta == 0)
        {
            return;
        }

        double next = Math.Clamp(Volume + volumeDelta, 0.0, 100.0);
        if (next <= 0.0 || next >= 100.0)
        {
            _volumeWheelDeltaRemainder = 0.0;
        }

        if (Math.Abs(next - Volume) <= 0.0001)
        {
            if (IsMuted && wheelDelta > 0 && next > 0.01)
            {
                IsMuted = false;
            }
            return;
        }

        Volume = next;
    }

    [RelayCommand]
    private async Task SelectSourceAsync(string? sourceKey)
    {
        var target = MusicSourceRegistry.ParseKey(sourceKey);
        if (BrowsingSource == target && _browsingSchema is not null)
        {
            return;
        }

        BrowsingSource = target;
        _isSyncingCatalog = true;
        try
        {
            SearchQuery = string.Empty;
            IsFavoritesViewActive = false;
        }
        finally
        {
            _isSyncingCatalog = false;
        }

        OnPropertyChanged(nameof(EmptyListVisibility));
        OnPropertyChanged(nameof(EmptyListMessage));
        OnPropertyChanged(nameof(AlbumPickerVisibility));
        UpdateFavoriteCountForBrowsingSource();

        // 切换曲库仅更新浏览区视图，不打断当前正在播放的音乐。
        await LoadSourceCatalogAsync(target, forceRefresh: false, isInitialLoad: false);
    }

    [RelayCommand]
    private void SelectCategory(MusicCategoryItem? category)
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
            UpdateCategorySelectionState(category);
            if (wasFavorites)
            {
                PopulateAlbumsForCategory(category, SelectedAlbum?.Album);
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

        string sourceKey = MusicSourceRegistry.ToKey(BrowsingSource);
        string desiredQueueKey;
        if (IsFavoritesViewActive)
        {
            desiredQueueKey = HasSearchQuery
                ? $"{sourceKey}:fav:search:{SearchQuery.Trim()}"
                : $"{sourceKey}:fav";
        }
        else if (HasSearchQuery)
        {
            desiredQueueKey = $"{sourceKey}:search:{SearchQuery.Trim()}";
        }
        else if (IsFlatCatalogMode)
        {
            desiredQueueKey = $"{sourceKey}:all";
        }
        else if (SelectedAlbum is { IsAllAlbums: true })
        {
            desiredQueueKey = $"{sourceKey}:cat:{SelectedCategory?.Id ?? "all"}";
        }
        else
        {
            desiredQueueKey = $"{sourceKey}:album:{SelectedAlbum?.Id ?? 0}";
        }

        if (!string.Equals(desiredQueueKey, _activeQueueKey, StringComparison.Ordinal))
        {
            var tracks = PlaylistTracks.Select(x => x.Track).ToList();
            Service.AddMusicPlayerItems(tracks, clearExisting: true);
            _activeQueueKey = desiredQueueKey;
        }

        SelectedTrack = item;
        PlayingSource = item.Track.Source;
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
        await LoadSourceCatalogAsync(BrowsingSource, forceRefresh: true, isInitialLoad: false);
    }

    private async Task InitializeAndLoadAsync()
    {
        _initialLoadStarted = true;
        await Service.InitClientAsync();
        if (IsDisposed)
        {
            return;
        }

        SyncPreferencesFromService();
        var initialSource = Service.CurrentTrack?.Source ?? Service.LastSource;
        PlayingSource = initialSource;
        BrowsingSource = initialSource;
        await LoadSourceCatalogAsync(initialSource, forceRefresh: false, isInitialLoad: true);
    }

    private async Task LoadSourceCatalogAsync(
        MusicSourceId source,
        bool forceRefresh,
        bool isInitialLoad
    )
    {
        if (IsDisposed)
        {
            return;
        }

        CancelCatalogLoad();

        if (!forceRefresh && _schemas.TryGetValue(source, out var localSchema))
        {
            ApplyBrowsingSchema(localSchema, isInitialLoad: false);
            return;
        }

        var cts = new CancellationTokenSource();
        _catalogCts = cts;
        var token = cts.Token;

        _isLoadingCatalog = true;
        IsLoading = true;
        StatusMessage = string.Empty;
        _browsingSchema = null;
        Categories.Clear();
        FilteredAlbums.Clear();
        PlaylistTracks.Clear();
        NotifyCatalogLayoutProperties();

        try
        {
            var schema = await Service.GetMusicSchemaAsync(source, forceRefresh, token);
            if (IsDisposed || token.IsCancellationRequested || BrowsingSource != source)
            {
                return;
            }

            if (schema is null || schema.Tracks.Count == 0)
            {
                StatusMessage = "曲库清单加载失败，点击刷新重试";
                return;
            }

            CacheSchemaLookups(source, schema);
            ApplyBrowsingSchema(schema, isInitialLoad);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed && BrowsingSource == source)
            {
                StatusMessage = $"曲库加载异常：{ex.Message}";
            }
        }
        finally
        {
            if (ReferenceEquals(_catalogCts, cts))
            {
                _isLoadingCatalog = false;
                if (!IsDisposed)
                {
                    IsLoading = false;
                }
                OnPropertyChanged(nameof(EmptyListVisibility));
            }
        }
    }

    private void CacheSchemaLookups(MusicSourceId source, MusicSchema schema)
    {
        _schemas[source] = schema;

        var albumMap = new Dictionary<int, Album>(schema.Albums.Count);
        foreach (var album in schema.Albums)
        {
            albumMap[album.Id] = album;
        }
        _albumLookups[source] = albumMap;

        var trackMap = new Dictionary<long, MusicTrack>(schema.Tracks.Count);
        foreach (var track in schema.Tracks)
        {
            trackMap[track.Id] = track;
        }
        _trackLookups[source] = trackMap;
    }

    private void ApplyBrowsingSchema(MusicSchema schema, bool isInitialLoad)
    {
        _browsingSchema = schema;
        _isSyncingCatalog = true;
        try
        {
            Categories.Clear();
            bool isFlat = ShouldUseFlatMode(schema);
            if (!isFlat)
            {
                foreach (var category in schema.Categories)
                {
                    var accent = ParseHexColor(
                        MusicSourceRegistry.ResolveAccentHex(schema.Source, category.AccentColor),
                        MusicSourceRegistry.GetDefaultAccent(schema.Source)
                    );
                    Categories.Add(new MusicCategoryItem(category, accent));
                }

                var preferredAlbum = isInitialLoad && Service.LastSource == schema.Source && Service.LastAlbumId > 0
                    ? schema.Albums.FirstOrDefault(a => a.Id == Service.LastAlbumId)
                    : null;
                var defaultAlbum = preferredAlbum
                    ?? schema.Albums.FirstOrDefault(a => a.Id == schema.DefaultAlbumId)
                    ?? schema.Albums.FirstOrDefault();
                var defaultCategory = defaultAlbum is not null
                    ? Categories.FirstOrDefault(c => string.Equals(c.Id, defaultAlbum.CategoryId, StringComparison.Ordinal))
                    : Categories.FirstOrDefault();

                int categoryAlbumCount = defaultCategory is null
                    ? schema.Albums.Count
                    : schema.Albums.Count(a => string.Equals(a.CategoryId, defaultCategory.Id, StringComparison.Ordinal));
                var effectivePreferredAlbum = preferredAlbum
                    ?? (ShouldIncludeAllTracksAlbumOption(schema, categoryAlbumCount) ? null : defaultAlbum);

                SelectedCategory = defaultCategory;
                UpdateCategorySelectionState(IsFavoritesViewActive ? null : defaultCategory);
                PopulateAlbumsForCategory(defaultCategory, effectivePreferredAlbum);
            }
            else
            {
                SelectedCategory = null;
                SelectedAlbum = null;
                FilteredAlbums.Clear();
            }

            RefreshDisplayedTracks();
            UpdateFavoriteCountForBrowsingSource();

            if (isInitialLoad && !Service.IsPlaying && Service.CurrentTrack is null && PlaylistTracks.Count > 0)
            {
                var seedTracks = PlaylistTracks.Select(x => x.Track).ToList();
                Service.AddMusicPlayerItems(seedTracks, clearExisting: true);
                string sourceKey = MusicSourceRegistry.ToKey(schema.Source);
                _activeQueueKey = isFlat
                    ? $"{sourceKey}:all"
                    : SelectedAlbum is { IsAllAlbums: true }
                        ? $"{sourceKey}:cat:{SelectedCategory?.Id ?? "all"}"
                        : $"{sourceKey}:album:{SelectedAlbum?.Id ?? 0}";
                var initialTrack = Service.LastSource == schema.Source && Service.LastTrackId > 0
                    ? seedTracks.FirstOrDefault(t => t.Id == Service.LastTrackId) ?? seedTracks[0]
                    : seedTracks[0];
                PlayingSource = initialTrack.Source;
                ApplyTrackMetadata(initialTrack);
            }
            else if (Service.CurrentTrack is not null)
            {
                ApplyTrackMetadata(Service.CurrentTrack);
            }
        }
        finally
        {
            _isSyncingCatalog = false;
        }

        NotifyCatalogLayoutProperties();
    }

    private void NotifyCatalogLayoutProperties()
    {
        OnPropertyChanged(nameof(IsFlatCatalogMode));
        OnPropertyChanged(nameof(CategoriesVisibility));
        OnPropertyChanged(nameof(FlatAllChipVisibility));
        OnPropertyChanged(nameof(IsAllTracksChipActive));
        OnPropertyChanged(nameof(AllTracksChipLabel));
        OnPropertyChanged(nameof(AlbumPickerVisibility));
        OnPropertyChanged(nameof(EmptyListVisibility));
        OnPropertyChanged(nameof(EmptyListMessage));
    }

    private void UpdateCategorySelectionState(MusicCategoryItem? active)
    {
        foreach (var item in Categories)
        {
            item.IsSelected = active is not null && ReferenceEquals(item, active);
        }
    }

    private void PopulateAlbumsForCategory(MusicCategoryItem? category, Album? preferredAlbum = null)
    {
        FilteredAlbums.Clear();
        if (_browsingSchema is null || ShouldUseFlatMode(_browsingSchema))
        {
            SelectedAlbum = null;
            RefreshDisplayedTracks();
            return;
        }

        var categoryAlbums = (category is null
            ? _browsingSchema.Albums
            : _browsingSchema.Albums.Where(a => string.Equals(a.CategoryId, category.Id, StringComparison.Ordinal)))
            .ToList();

        if (ShouldIncludeAllTracksAlbumOption(_browsingSchema, categoryAlbums.Count))
        {
            int totalTracks = category is null
                ? _browsingSchema.Tracks.Count
                : _browsingSchema.Tracks.Count(t => string.Equals(t.CategoryId, category.Id, StringComparison.Ordinal));
            var allAccent = category?.AccentColor ?? MusicSourceRegistry.GetDefaultAccent(_browsingSchema.Source);
            FilteredAlbums.Add(MusicAlbumItem.CreateAllTracksItem(_browsingSchema.Source, totalTracks, allAccent));
        }

        MusicAlbumItem? preferredItem = null;
        foreach (var album in categoryAlbums)
        {
            var accent = ResolveTrackAccent(album.Source, album);
            var glyph = ResolveCategoryGlyph(album.Source, album.CategoryId);
            var albumItem = new MusicAlbumItem(album, accent, glyph);
            if (TryGetCachedThumbnail(album.Source, album.CoverPath) is { } thumb)
            {
                albumItem.CoverImage = thumb;
            }
            FilteredAlbums.Add(albumItem);

            if (preferredAlbum is not null && album.Id == preferredAlbum.Id)
            {
                preferredItem = albumItem;
            }
        }

        var next = preferredItem ?? FilteredAlbums.FirstOrDefault();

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

        RefreshDisplayedTracks();

        // 仅优先加载当前选中专辑封面，其余专辑封面在展开下拉框时由 AlbumCoverLazyLoadBehavior 按需懒加载。
        if (next is { IsAllAlbums: false, CoverImage: null, CoverPath: { Length: > 0 } selectedCover })
        {
            RequestCoverThumbnail(next.Source, selectedCover);
        }
    }

    private void RefreshDisplayedTracks()
    {
        PlaylistTracks.Clear();
        if (_browsingSchema is null)
        {
            OnPropertyChanged(nameof(EmptyListVisibility));
            OnPropertyChanged(nameof(EmptyListMessage));
            return;
        }

        var source = _browsingSchema.Source;
        _albumLookups.TryGetValue(source, out var albumMap);
        string query = SearchQuery.Trim();
        bool hasQuery = !string.IsNullOrEmpty(query);

        IEnumerable<MusicTrack> candidateTracks;
        if (IsFavoritesViewActive)
        {
            if (_trackLookups.TryGetValue(source, out var trackMap))
            {
                var favTracks = new List<MusicTrack>();
                foreach (long id in Service.GetFavoriteTrackIds(source))
                {
                    if (trackMap.TryGetValue(id, out var favTrack))
                    {
                        favTracks.Add(favTrack);
                    }
                }
                candidateTracks = favTracks;
            }
            else
            {
                candidateTracks = Array.Empty<MusicTrack>();
            }
        }
        else if (hasQuery || IsFlatCatalogMode)
        {
            candidateTracks = _browsingSchema.Tracks;
        }
        else if (SelectedAlbum is { IsAllAlbums: true })
        {
            candidateTracks = SelectedCategory is not null
                ? _browsingSchema.Tracks.Where(t => string.Equals(t.CategoryId, SelectedCategory.Id, StringComparison.Ordinal))
                : _browsingSchema.Tracks;
        }
        else if (SelectedAlbum is not null)
        {
            int targetAlbumId = SelectedAlbum.Id;
            candidateTracks = _browsingSchema.Tracks.Where(t => t.AlbumId == targetAlbumId);
        }
        else
        {
            candidateTracks = Array.Empty<MusicTrack>();
        }

        string currentKey = Service.CurrentTrackKey;
        foreach (var track in candidateTracks)
        {
            Album? album = null;
            albumMap?.TryGetValue(track.AlbumId, out album);

            if (hasQuery && !MatchesSearch(track, album, query))
            {
                continue;
            }

            var accent = ResolveTrackAccent(track.Source, album);
            var glyph = ResolveCategoryGlyph(track.Source, album?.CategoryId ?? track.CategoryId);
            string subtitle = FormatTrackSubtitle(track, album);

            var item = new MusicTrackItem(track, subtitle, accent, glyph, album?.CoverPath)
            {
                IsCurrent = string.Equals(track.TrackKey, currentKey, StringComparison.Ordinal),
                IsLiked = IsFavoritesViewActive || Service.IsFavorite(track.Source, track.Id),
                CoverImage = TryGetCachedThumbnail(track.Source, album?.CoverPath),
            };
            PlaylistTracks.Add(item);
        }

        if (!IsFavoritesViewActive
            && !IsFlatCatalogMode
            && SelectedAlbum is { IsAllAlbums: false, CoverPath: { Length: > 0 } albumCover })
        {
            RequestCoverThumbnail(SelectedAlbum.Source, albumCover);
        }

        OnPropertyChanged(nameof(EmptyListVisibility));
        OnPropertyChanged(nameof(EmptyListMessage));
    }

    private static bool MatchesSearch(MusicTrack track, Album? album, string query)
    {
        if (track.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (!string.IsNullOrEmpty(track.BaseTitle)
            && track.BaseTitle.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (!string.IsNullOrEmpty(track.Description)
            && track.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (!string.IsNullOrEmpty(track.LanguageLabel)
            && track.LanguageLabel.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (album is not null && album.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private void UpdateFavoriteCountForBrowsingSource()
    {
        FavoriteCount = Service.GetFavoriteTrackIds(BrowsingSource).Count;
    }

    private void SyncPreferencesFromService()
    {
        _isSyncingFromService = true;
        try
        {
            Volume = Math.Clamp(Service.Volume * 100.0, 0.0, 100.0);
            IsMuted = Service.IsMuted;
            AutoPauseOnGameLaunch = Service.AutoPauseOnGameLaunch;
            PlaybackMode = Service.PlaybackMode;
            VisualizerMode = Service.VisualizerMode;
            IsShuffle = Service.IsShuffle;
            UpdateFavoriteCountForBrowsingSource();

            var current = Service.CurrentTrack;
            if (current is not null)
            {
                IsCurrentTrackLiked = Service.IsFavorite(current.Source, current.Id);
            }
            else if (_displayedTrackId > 0)
            {
                IsCurrentTrackLiked = Service.IsFavorite(_displayedSource, _displayedTrackId);
            }
            else
            {
                IsCurrentTrackLiked = false;
            }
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

        _displayedSource = track.Source;
        _displayedTrackId = track.Id;
        _displayedTrackKey = track.TrackKey;
        PlayingSource = track.Source;
        IsCurrentTrackLiked = Service.IsFavorite(track.Source, track.Id);
        Title = track.Title;

        Album? album = null;
        if (_albumLookups.TryGetValue(track.Source, out var albumMap))
        {
            albumMap.TryGetValue(track.AlbumId, out album);
        }

        Album = track.Source == MusicSourceId.Punish
            ? (album is { TrackCount: > 1 } ? album.Name : "战双")
            : (album?.Name ?? string.Empty);
        Artist = FormatTrackSubtitle(track, album);
        AccentColor = ResolveTrackAccent(track.Source, album);
        CurrentGlyph = ResolveCategoryGlyph(track.Source, album?.CategoryId ?? track.CategoryId);
        ApplyCurrentTrackCover(track.TrackKey, track.Source, album?.CoverPath);

        DurationSeconds = track.DurationSeconds > 0
            ? track.DurationSeconds
            : Service.Duration.TotalSeconds;

        foreach (var item in PlaylistTracks)
        {
            item.IsCurrent = string.Equals(item.TrackKey, _displayedTrackKey, StringComparison.Ordinal);
        }
    }

    private void ApplyCurrentTrackCover(string trackKey, MusicSourceId source, string? coverPath)
    {
        if (string.IsNullOrWhiteSpace(coverPath))
        {
            CurrentCoverImage = null;
            CurrentCoverThumbnail = null;
            return;
        }

        string cacheKey = BuildCoverCacheKey(source, coverPath);
        string? localPath = Service.TryGetCachedCoverPath(source, coverPath);
        if (localPath is not null)
        {
            CurrentCoverImage = DynamicIslandMusicCoverCache.GetOrCreate(cacheKey, localPath, isHero: true);
            CurrentCoverThumbnail = DynamicIslandMusicCoverCache.GetOrCreate(cacheKey, localPath, isHero: false);
            return;
        }

        // 先清空旧封面防止切歌时短暂显示上一张封面。
        CurrentCoverImage = null;
        CurrentCoverThumbnail = null;
        _ = LoadCurrentTrackCoverAsync(trackKey, source, coverPath, cacheKey);
    }

    private async Task LoadCurrentTrackCoverAsync(
        string trackKey,
        MusicSourceId source,
        string coverPath,
        string cacheKey
    )
    {
        string? localPath = await Service.EnsureCoverCachedAsync(source, coverPath);
        if (IsDisposed || string.IsNullOrWhiteSpace(localPath))
        {
            return;
        }

        RunOnUIThread(() =>
        {
            if (IsDisposed)
            {
                return;
            }

            var thumb = DynamicIslandMusicCoverCache.GetOrCreate(cacheKey, localPath, isHero: false);
            ApplyCoverToMatchingItems(source, coverPath, thumb);

            if (string.Equals(_displayedTrackKey, trackKey, StringComparison.Ordinal))
            {
                CurrentCoverImage = DynamicIslandMusicCoverCache.GetOrCreate(cacheKey, localPath, isHero: true);
                CurrentCoverThumbnail = thumb;
            }
        });
    }

    private void RequestCoverThumbnail(MusicSourceId source, string coverPath)
    {
        if (IsDisposed || string.IsNullOrWhiteSpace(coverPath))
        {
            return;
        }

        string cacheKey = BuildCoverCacheKey(source, coverPath);
        if (TryGetCachedThumbnail(source, coverPath) is { } ready)
        {
            ApplyCoverToMatchingItems(source, coverPath, ready);
            return;
        }

        if (!_pendingCoverLoads.Add(cacheKey))
        {
            return;
        }

        _ = LoadCoverThumbnailAsync(source, coverPath, cacheKey);
    }

    private async Task LoadCoverThumbnailAsync(
        MusicSourceId source,
        string coverPath,
        string cacheKey
    )
    {
        try
        {
            string? localPath = await Service.EnsureCoverCachedAsync(source, coverPath);
            if (IsDisposed || string.IsNullOrWhiteSpace(localPath))
            {
                return;
            }

            RunOnUIThread(() =>
            {
                if (IsDisposed)
                {
                    return;
                }

                var thumb = DynamicIslandMusicCoverCache.GetOrCreate(cacheKey, localPath, isHero: false);
                ApplyCoverToMatchingItems(source, coverPath, thumb);
            });
        }
        finally
        {
            _pendingCoverLoads.Remove(cacheKey);
        }
    }

    private ImageSource? TryGetCachedThumbnail(MusicSourceId source, string? coverPath)
    {
        if (string.IsNullOrWhiteSpace(coverPath))
        {
            return null;
        }

        string cacheKey = BuildCoverCacheKey(source, coverPath);
        if (DynamicIslandMusicCoverCache.TryGet(cacheKey, isHero: false) is { } inMemory)
        {
            return inMemory;
        }

        string? localPath = Service.TryGetCachedCoverPath(source, coverPath);
        return localPath is not null
            ? DynamicIslandMusicCoverCache.GetOrCreate(cacheKey, localPath, isHero: false)
            : null;
    }

    private void ApplyCoverToMatchingItems(MusicSourceId source, string coverPath, ImageSource? image)
    {
        if (image is null)
        {
            return;
        }

        foreach (var trackItem in PlaylistTracks)
        {
            if (trackItem.Source == source
                && string.Equals(trackItem.CoverPath, coverPath, StringComparison.Ordinal))
            {
                trackItem.CoverImage = image;
            }
        }

        foreach (var albumItem in FilteredAlbums)
        {
            if (albumItem.Source == source
                && string.Equals(albumItem.CoverPath, coverPath, StringComparison.Ordinal))
            {
                albumItem.CoverImage = image;
            }
        }
    }

    private static string BuildCoverCacheKey(MusicSourceId source, string coverPath) =>
        $"{MusicSourceRegistry.ToKey(source)}:{coverPath.Trim()}";

    private static string FormatTrackSubtitle(MusicTrack track, Album? album)
    {
        if (track.Source == MusicSourceId.Punish)
        {
            string composer = string.IsNullOrWhiteSpace(track.Description)
                ? string.Empty
                : track.Description.Trim();
            if (album is { TrackCount: > 1 } && !string.IsNullOrWhiteSpace(album.Name))
            {
                return string.IsNullOrWhiteSpace(composer)
                    ? album.Name
                    : $"{album.Name} · {composer}";
            }

            return string.IsNullOrWhiteSpace(composer) ? "战双" : composer;
        }

        if (album is not null)
        {
            return string.IsNullOrWhiteSpace(track.LanguageLabel)
                ? album.Name
                : $"{album.Name} · {track.LanguageLabel}";
        }

        return track.LanguageLabel ?? track.Description ?? track.CategoryId;
    }

    private static Color ResolveTrackAccent(MusicSourceId source, Album? album)
    {
        string hex = MusicSourceRegistry.ResolveAccentHex(source, album?.AccentColor);
        return ParseHexColor(hex, MusicSourceRegistry.GetDefaultAccent(source));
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
        if (Service.SleepTimerEndUtc is not null)
        {
            SyncSleepTimerState();
        }
    }

    private void SyncSleepTimerState()
    {
        bool stopAfterTrack = Service.StopAfterCurrentTrack;
        var endUtc = Service.SleepTimerEndUtc;
        if (stopAfterTrack)
        {
            IsSleepTimerActive = true;
            SleepTimerBadgeText = "本曲";
        }
        else if (endUtc is { } target)
        {
            var remaining = target - DateTime.UtcNow;
            if (remaining > TimeSpan.Zero)
            {
                IsSleepTimerActive = true;
                SleepTimerBadgeText = MusicSleepTimerFormatter.FormatRemaining(remaining);
            }
            else
            {
                IsSleepTimerActive = false;
                SleepTimerBadgeText = string.Empty;
            }
        }
        else
        {
            IsSleepTimerActive = false;
            SleepTimerBadgeText = string.Empty;
        }
    }

    private void OnServiceSleepTimerChanged(object? sender, EventArgs e)
    {
        RunOnUIThread(SyncSleepTimerState);
    }

    [RelayCommand]
    private void SetSleepTimerMinutes(string? minutesText)
    {
        if (int.TryParse(minutesText, out int minutes) && minutes > 0)
        {
            Service.SetSleepTimer(TimeSpan.FromMinutes(minutes));
        }
    }

    [RelayCommand]
    private void EnableStopAfterCurrentTrack()
    {
        Service.SetStopAfterCurrentTrack(true);
    }

    [RelayCommand]
    private void CancelSleepTimer()
    {
        Service.CancelSleepTimer();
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
            string currentKey = Service.CurrentTrackKey;
            foreach (var item in PlaylistTracks)
            {
                item.IsCurrent = string.Equals(item.TrackKey, currentKey, StringComparison.Ordinal);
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
            UpdateFavoriteCountForBrowsingSource();
            var current = Service.CurrentTrack;
            if (current is not null)
            {
                IsCurrentTrackLiked = Service.IsFavorite(current.Source, current.Id);
            }
            else if (_displayedTrackId > 0)
            {
                IsCurrentTrackLiked = Service.IsFavorite(_displayedSource, _displayedTrackId);
            }

            if (IsFavoritesViewActive)
            {
                RefreshDisplayedTracks();
            }
            else
            {
                foreach (var item in PlaylistTracks)
                {
                    item.IsLiked = Service.IsFavorite(item.Track.Source, item.Track.Id);
                }
            }
        });
    }

    private void OnServicePreferencesChanged(object? sender, EventArgs e)
    {
        RunOnUIThread(SyncPreferencesFromService);
    }

    private static string ResolveCategoryGlyph(MusicSourceId source, string? categoryId)
    {
        if (source == MusicSourceId.Punish)
        {
            return "\uE8D6";
        }

        return categoryId switch
        {
            "ost" => "\uE8D6",
            "remix" => "\uE7F6",
            "single" => "\uEC4F",
            "collab" => "\uE90B",
            _ => "\uE8D6",
        };
    }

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
        Service.SleepTimerChanged -= OnServiceSleepTimerChanged;

        if (_progressTimer is not null)
        {
            _progressTimer.Stop();
            _progressTimer.Tick -= OnProgressTimerTick;
            _progressTimer = null;
        }

        Categories.Clear();
        FilteredAlbums.Clear();
        PlaylistTracks.Clear();
        _pendingCoverLoads.Clear();
        _schemas.Clear();
        _albumLookups.Clear();
        _trackLookups.Clear();
        CurrentCoverImage = null;
        CurrentCoverThumbnail = null;
        _browsingSchema = null;
    }
}
