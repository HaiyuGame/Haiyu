namespace Waves.Core.GameContext;

partial class KuroGameContextBaseV2
{
    private System.Timers.Timer? gameRunTimer;
    private string? _processDetectionFolder;
    private string[] _processDetectionPaths = [];
    private GamePlayTimeTracker? _playTimeTracker;
    private DateTime _lastPlayTimeSaveUtc;
    private DateTime _savedRecordedUntilUtc;
    private DateTime _lastObservedGameUtc;

    public GameRuntimeState RuntimeState { get; private set; } = new(false, TimeSpan.Zero, TimeSpan.Zero);
    public event EventHandler<GameRuntimeState>? RuntimeStateChanged;

    private void StartGameRunTimer()
    {
        if (gameRunTimer != null)
            return;
        // 上下文为应用级单例；退出游戏后仍需检测后续从外部启动的游戏。
        gameRunTimer = new System.Timers.Timer { Interval = 3000, AutoReset = true };
        gameRunTimer.Elapsed += GameRunTimer_Elapsed;
        gameRunTimer.Start();
    }

    internal async Task SynchronizeGameProcessAsync(CancellationToken token = default)
    {
        await _gameProcessLock.WaitAsync(token);
        try
        {
            await SynchronizeGameProcessCoreAsync(token);
        }
        finally
        {
            _gameProcessLock.Release();
        }
    }

    private async Task SynchronizeGameProcessCoreAsync(CancellationToken token)
    {
        _playTimeTracker ??= new GamePlayTimeTracker(
            await GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameRunTotalTime, token),
            await GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameRunRecordedUntilUtc, token));
        var executablePaths = _gameExecutablePaths;
        if (!_isStarting || executablePaths.Length == 0)
        {
            var gameFolder = await GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameLauncherBassFolder, token);
            if (!string.Equals(gameFolder, _processDetectionFolder, StringComparison.Ordinal))
            {
                _processDetectionPaths = !string.IsNullOrWhiteSpace(gameFolder) && Path.IsPathFullyQualified(gameFolder)
                    ? GameProcessService.GetExecutablePaths(gameFolder, GameType)
                    : [];
                _processDetectionFolder = gameFolder;
            }
            executablePaths = _processDetectionPaths;
        }
        var processState = await Task.Run(() => GameProcessService.GetState(executablePaths), token);
        if (!processState.IsAvailable)
        {
            // 查询失败不是游戏退出；保留上一状态，下次轮询重试。
            PublishRuntimeState();
            return;
        }
        var now = DateTime.UtcNow;
        if (processState.IsRunning)
        {
            var firstObservation = !_hasObservedGameProcess;
            var startTime = processState.StartTime is { } value && value <= now
                ? value
                : _isStarting && _playGameTime != DateTime.MinValue ? _playGameTime : now;
            if (!_isStarting || firstObservation || startTime > _lastObservedGameUtc)
            {
                _playGameTime = startTime;
                if (!_isStarting)
                    Logger.WriteInfo("检测到外部启动的游戏");
            }
            else if (startTime < _playGameTime)
            {
                _playGameTime = startTime;
            }
            _isStarting = true;
            _gameExecutablePaths = executablePaths;
            _hasObservedGameProcess = true;
            _lastObservedGameUtc = now;
            _playTimeTracker.Record(startTime, now);
            await SavePlayTimeAsync(firstObservation);
        }
        else if (_isStarting && (_hasObservedGameProcess || GetGameTime() >= TimeSpan.FromSeconds(30)))
        {
            // 第三方启动器可能先启动再交接给游戏；未观察到游戏时保留启动宽限期。
            await OnGameExited();
            return;
        }
        else
        {
            await SavePlayTimeAsync();
        }
        PublishRuntimeState();
    }

    private async void GameRunTimer_Elapsed(object? sender, ElapsedEventArgs e)
    {
        if (!await _gameProcessLock.WaitAsync(0))
            return;
        try
        {
            await SynchronizeGameProcessCoreAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            Logger.WriteError($"检查游戏状态失败 {ex.Message}");
        }
        finally
        {
            _gameProcessLock.Release();
        }
    }

    private async Task SavePlayTimeAsync(bool force = false)
    {
        if (_playTimeTracker == null || _playTimeTracker.RecordedUntilUtc == _savedRecordedUntilUtc)
            return;
        var now = DateTime.UtcNow;
        if (!force && now - _lastPlayTimeSaveUtc < TimeSpan.FromSeconds(30))
            return;
        // 累计秒数与已统计水位必须同时落盘，重启后才能补齐且不重复计时。
        if (await GameLocalConfig.SaveConfigsAsync(_playTimeTracker.GetSettings()))
        {
            _savedRecordedUntilUtc = _playTimeTracker.RecordedUntilUtc;
            _lastPlayTimeSaveUtc = now;
        }
        else
        {
            Logger.WriteWarning("保存游戏游玩时间失败，将在下次检测时重试");
        }
    }

    private void PublishRuntimeState()
    {
        var state = new GameRuntimeState(_isStarting, GetGameTime(), _playTimeTracker?.TotalTime ?? TimeSpan.Zero);
        if (state == RuntimeState)
            return;
        RuntimeState = state;
        RuntimeStateChanged?.Invoke(this, state);
    }

    private async Task OnGameExited()
    {
        if (!_isStarting)
            return;
        var elapsed = GetGameTime();
        if (_hasObservedGameProcess)
            _playTimeTracker?.Record(_playGameTime, DateTime.UtcNow);
        await SavePlayTimeAsync(force: true);
        _gameProcess?.Dispose();
        _gameProcess = null;
        _isStarting = false;
        _hasObservedGameProcess = false;
        _playGameTime = DateTime.MinValue;
        _gameExecutablePaths = [];
        Logger.WriteInfo($"游戏已退出，游戏运行时长:{elapsed:G}");
        PublishRuntimeState();
        GameEventPublisher.Publish(new GameContextOutputArgs { Type = GameContextActionType.GameExit });
    }
}
