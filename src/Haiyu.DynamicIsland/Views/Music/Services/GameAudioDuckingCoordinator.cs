using Haiyu.DynamicIsland.Contracts;
using Haiyu.DynamicIsland.ViewModels;
using Haiyu.DynamicIsland.Views.ServerSelect.Services;
using Waves.Api.Models;
using Waves.Core.Contracts;
using Waves.Core.Models;
using Waves.Core.Services;
using Waves.Settings;

namespace Haiyu.DynamicIsland.Views.Music.Services;

/// <summary>
/// 检测到任意本地游戏启动时自动暂停灵动岛音乐，并在全部游戏退出后恢复播放的轻量协调器。
/// </summary>
public sealed class GameAudioDuckingCoordinator : IDynamicIslandCoordinator
{
    private const string MusicCapsuleId = "music";

    private readonly IDynamicIslandService _islandService;
    private readonly SystemEventPublisher _systemEventPublisher;
    private readonly MusicPlayerSettings _musicPlayerSettings;
    private readonly DispatcherQueue? _dispatcherQueue;
    private readonly List<(IGameContextV2 Context, EventHandler<GameRuntimeState> Handler)> _subscriptions = new();
    private readonly HashSet<string> _runningContextKeys = new(StringComparer.Ordinal);
    private readonly object _gate = new();
    private IMusicPlayerService? _watchedMusicService;
    private bool _pausedByGame;
    private bool _suppressPlaybackTracking;
    private int _disposed;

    public GameAudioDuckingCoordinator(
        IDynamicIslandService islandService,
        IServiceProvider serviceProvider,
        SystemEventPublisher systemEventPublisher,
        MusicPlayerSettings musicPlayerSettings
    )
    {
        _islandService = islandService ?? throw new ArgumentNullException(nameof(islandService));
        ArgumentNullException.ThrowIfNull(serviceProvider);
        _systemEventPublisher =
            systemEventPublisher ?? throw new ArgumentNullException(nameof(systemEventPublisher));
        _musicPlayerSettings =
            musicPlayerSettings ?? throw new ArgumentNullException(nameof(musicPlayerSettings));
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

        AttachContexts(serviceProvider, ServerSelectService.GetWavesV2Games);
        AttachContexts(serviceProvider, ServerSelectService.GetPunishV2Games);
    }

    private void AttachContexts(IServiceProvider serviceProvider, IEnumerable<ServerDisplay> servers)
    {
        foreach (var server in servers)
        {
            if (string.IsNullOrWhiteSpace(server.Key))
            {
                continue;
            }

            var context = serviceProvider.GetKeyedService<IGameContextV2>(server.Key);
            if (context is null)
            {
                continue;
            }

            string key = server.Key;
            EventHandler<GameRuntimeState> handler = (_, state) => OnGameRuntimeChanged(key, state);
            context.RuntimeStateChanged += handler;
            _subscriptions.Add((context, handler));

            if (context.RuntimeState.IsRunning)
            {
                lock (_gate)
                {
                    _runningContextKeys.Add(key);
                }
            }
        }
    }

    private void OnGameRuntimeChanged(string key, GameRuntimeState state)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        bool transitionToRunning = false;
        bool transitionToIdle = false;
        lock (_gate)
        {
            int before = _runningContextKeys.Count;
            if (state.IsRunning)
            {
                _runningContextKeys.Add(key);
            }
            else
            {
                _runningContextKeys.Remove(key);
            }
            int after = _runningContextKeys.Count;
            transitionToRunning = before == 0 && after > 0;
            transitionToIdle = before > 0 && after == 0;
        }

        if (transitionToRunning)
        {
            RunOnUIThread(() => _ = HandleGameStartedAsync());
        }
        else if (transitionToIdle)
        {
            RunOnUIThread(() => _ = HandleAllGamesExitedAsync());
        }
    }

    private async Task HandleGameStartedAsync()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var musicCapsule = _islandService.GetLoaded<MusicIslandItemViewModel>(MusicCapsuleId);
        if (musicCapsule is null)
        {
            return;
        }

        var music = musicCapsule.PlayerService;
        if (!music.IsPlaying)
        {
            return;
        }

        bool autoPauseEnabled;
        try
        {
            autoPauseEnabled = music.AutoPauseOnGameLaunch
                && await _musicPlayerSettings.GetAutoPauseOnGameLaunchAsync();
        }
        catch
        {
            autoPauseEnabled = music.AutoPauseOnGameLaunch;
        }

        if (!autoPauseEnabled || Volatile.Read(ref _disposed) != 0 || !music.IsPlaying)
        {
            return;
        }

        _pausedByGame = true;
        WatchMusicPlaybackState(music);
        _suppressPlaybackTracking = true;
        try
        {
            await music.PauseTask();
        }
        finally
        {
            _suppressPlaybackTracking = false;
        }

        _systemEventPublisher.Publish(
            new SystemMessagerModel
            {
                Title = "灵动岛音乐",
                Message = "检测到游戏运行，已自动暂停灵动岛音乐",
                Level = SystemMessageLevel.Info,
                Delay = 3,
            }
        );
    }

    private async Task HandleAllGamesExitedAsync()
    {
        if (Volatile.Read(ref _disposed) != 0 || !_pausedByGame)
        {
            return;
        }

        _pausedByGame = false;
        DetachMusicPlaybackWatcher();

        var musicCapsule = _islandService.GetLoaded<MusicIslandItemViewModel>(MusicCapsuleId);
        if (musicCapsule is null)
        {
            return;
        }

        var music = musicCapsule.PlayerService;
        if (!music.IsPlaying && music.AutoPauseOnGameLaunch)
        {
            await music.PlayTask();
        }
    }

    private void WatchMusicPlaybackState(IMusicPlayerService music)
    {
        if (ReferenceEquals(_watchedMusicService, music))
        {
            return;
        }

        DetachMusicPlaybackWatcher();
        _watchedMusicService = music;
        _watchedMusicService.PlaybackStateChanged += OnMusicPlaybackStateChanged;
    }

    private void DetachMusicPlaybackWatcher()
    {
        if (_watchedMusicService is not null)
        {
            _watchedMusicService.PlaybackStateChanged -= OnMusicPlaybackStateChanged;
            _watchedMusicService = null;
        }
    }

    private void OnMusicPlaybackStateChanged(object? sender, bool isPlaying)
    {
        if (_suppressPlaybackTracking)
        {
            return;
        }

        // 若用户在游戏中手动恢复播放，则清除自动暂停标记，退出游戏时不再干扰用户。
        if (isPlaying)
        {
            _pausedByGame = false;
            DetachMusicPlaybackWatcher();
        }
    }

    private void RunOnUIThread(Action action)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
        {
            action();
            return;
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                action();
            }
        });
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        DetachMusicPlaybackWatcher();
        foreach (var (context, handler) in _subscriptions)
        {
            context.RuntimeStateChanged -= handler;
        }
        _subscriptions.Clear();
    }
}
