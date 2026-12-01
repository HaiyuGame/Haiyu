using Waves.Core.Models.Options;

namespace Waves.Core.GameContext
{
    partial class KuroGameContextBaseV2
    {
        Process? _gameProcess = null;
        private bool _isStarting;
        private readonly SemaphoreSlim _gameProcessLock = new(1, 1);
        private string[] _gameExecutablePaths = [];
        private bool _hasObservedGameProcess;
        private DateTime _playGameTime = DateTime.MinValue;
        private System.Timers.Timer? gameRunTimer;

        public async Task<bool> StartGameAsync()
        {
            var arguments =
                await GameLocalConfig.GetConfigAsync(GameLocalSettingName.StartGameArguments)
                ?? string.Empty;
            var exeName =
                await GameLocalConfig.GetConfigAsync(GameLocalSettingName.StartGameExeName)
                ?? string.Empty;

            if (this.GameType == GameType.Waves)
            {
                var dx11 = await GameLocalConfig.GetConfigAsync(GameLocalSettingName.IsDx11);
                var disableDlss = await GameLocalConfig.GetConfigAsync(
                    GameLocalSettingName.DisableDlss
                );
                bool isDx11 = bool.TryParse(dx11, out var dx11Value) && dx11Value;
                bool isDisableDlss =
                    bool.TryParse(disableDlss, out var disableDlssValue) && disableDlssValue;

                return await StartGameAsync(
                    StartGameOption.BuildWavesGameOption(
                        isDx11,
                        isDisableDlss,
                        arguments,
                        exeName
                    )
                );
            }

            return await StartGameAsync(StartGameOption.BuildPunishGameOption(arguments, exeName));
        }

        public virtual async Task<bool> StartGameAsync(StartGameOption option)
        {
            await _gameProcessLock.WaitAsync();
            try
            {
                if (_isStarting)
                    return false;
                var gameFolder = await GameLocalConfig.GetConfigAsync(
                    GameLocalSettingName.GameLauncherBassFolder
                );
                if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
                {
                    this.GameEventPublisher.Publish(
                        new GameContextOutputArgs()
                        {
                            Type = GameContextActionType.TipMessage,
                            TipMessage = "未找到游戏本体文件",
                        }
                    );
                    return false;
                }

                if (this.GameType == GameType.Waves)
                {
                    var cleanLogs = await GameLocalConfig.GetConfigAsync(
                        GameLocalSettingName.CleanGameLogsOnStart
                    );
                    if (bool.TryParse(cleanLogs, out var cleanLogsValue) && cleanLogsValue)
                    {
                        await CleanGameLogsAsync(gameFolder);
                    }
                }

                var customLauncher = await CustomLauncherOptions.LoadAsync(GameLocalConfig);
                var executablePath = customLauncher.Enabled
                    ? customLauncher.TargetPath
                    : ResolveStartGameExecutablePath(gameFolder, option);
                if (string.IsNullOrWhiteSpace(executablePath))
                {
                    this.GameEventPublisher.Publish(
                        new GameContextOutputArgs()
                        {
                            Type = GameContextActionType.TipMessage,
                            TipMessage = "未找到可用的启动对象，请先在游戏设置中选择正确的启动文件",
                        }
                    );
                    return false;
                }

                if (GameResourceProvider is Services.GameResourceProvider.BundleGameResourceProvider provider
                    && option.WavesOption is { } wavesOption)
                {
                    wavesOption.Arguments = await provider.ResolveLaunchArgumentsAsync(gameFolder, wavesOption.Arguments);
                }
                Process ps = new();
                string? argument = option.ToString();
                ProcessStartInfo info = customLauncher.Enabled
                    ? customLauncher.CreateStartInfo(option.GetGameArguments())
                    : new(executablePath)
                    {
                        Arguments = argument,
                        WorkingDirectory = gameFolder,
                        Verb = "runas",
                        UseShellExecute = true,
                    };
                _gameExecutablePaths = GameProcessService.GetExecutablePaths(gameFolder, GameType);
                _hasObservedGameProcess = false;
                this._gameProcess = ps;
                _gameProcess.StartInfo = info;
                _gameProcess.Start();
                this._isStarting = true;
                this._playGameTime = DateTime.Now;
                gameRunTimer = new System.Timers.Timer();
                gameRunTimer.Elapsed += GameRunTimer_Elapsed;
                gameRunTimer.Interval = 3000;
                gameRunTimer.Start();
                Logger.WriteInfo("正在启动游戏……");
                this.GameEventPublisher.Publish(
                    new GameContextOutputArgs { Type = GameContextActionType.None }
                );
                return true;
            }
            catch (Exception ex)
            {
                this._isStarting = false;
                Logger.WriteError($"游戏启动错误{ex.Message}");
                SystemEventPublisher.Publish(new() { Message = $"游戏启动错误{ex.Message}" });
                this.GameEventPublisher.Publish(
                    new GameContextOutputArgs { Type = GameContextActionType.None }
                );
                return false;
            }
            finally
            {
                _gameProcessLock.Release();
            }
        }

        private async void GameRunTimer_Elapsed(object? sender, ElapsedEventArgs e)
        {
            if (!await _gameProcessLock.WaitAsync(0))
                return;
            try
            {
                if (!_isStarting)
                    return;
                var running = await Task.Run(() => GameProcessService.IsGameRunning(_gameExecutablePaths));
                _hasObservedGameProcess |= running;
                // 根目录引导程序或第三方启动器可能先退出，再启动实际客户端。
                if (!running && !_hasObservedGameProcess && GetGameTime() < TimeSpan.FromSeconds(30))
                    return;
                if (!running)
                {
                    Logger.WriteInfo("游戏退出");
                    await OnGameExited();
                }
            }
            catch (Exception ex)
            {
                Logger.WriteError($"检查游戏状态失败 {ex.Message}");
                SystemEventPublisher.Publish(new() { Message = $"检查游戏状态失败 {ex.Message}" });
            }
            finally
            {
                _gameProcessLock.Release();
            }
        }

        private async Task OnGameExited()
        {
            if (!_isStarting)
                return;
            if (gameRunTimer != null)
                gameRunTimer.Elapsed -= GameRunTimer_Elapsed;
            gameRunTimer?.Dispose();
            gameRunTimer = null;
            _gameProcess?.Dispose();
            _gameProcess = null;
            _isStarting = false;
            var realRunTime = GetGameTime();
            Logger.WriteInfo($"游戏已退出，游戏运行时长:{realRunTime:G}");
            var runGameTime = await GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameRunTotalTime);
            double runTime = 0.0;
            if (runGameTime != null)
                runTime = int.Parse(runGameTime);
            await this.GameLocalConfig.SaveConfigAsync(
                GameLocalSettingName.GameRunTotalTime,
                (runTime += Convert.ToInt32(realRunTime.TotalSeconds)).ToString()
            );
            this.GameEventPublisher.Publish(new GameContextOutputArgs { Type = GameContextActionType.GameExit });
        }

        public TimeSpan GetGameTime()
        {
            if (_playGameTime == DateTime.MinValue)
            {
                return TimeSpan.Zero;
            }
            return DateTime.Now - _playGameTime;
        }

        public async Task<bool> StopGameAsync()
        {
            await _gameProcessLock.WaitAsync();
            try
            {
                var paths = _isStarting
                    ? _gameExecutablePaths
                    : GameProcessService.GetExecutablePaths(
                        await GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameLauncherBassFolder) ?? string.Empty,
                        GameType);
                var stopped = await GameProcessService.StopAsync(paths);
                if (stopped)
                {
                    Logger.WriteInfo("已强制退出游戏");
                    if (_isStarting)
                        await OnGameExited();
                    else
                        GameEventPublisher.Publish(new GameContextOutputArgs { Type = GameContextActionType.GameExit });
                }
                return stopped;
            }
            finally
            {
                _gameProcessLock.Release();
            }
        }

        /// <summary>
        /// 启动游戏前清空鸣潮日志/崩溃转储目录，清空内容但保留目录本身；
        /// 单个目录清理失败只记录日志，不阻断启动
        /// </summary>
        /// <param name="gameFolder">游戏根目录</param>
        private async Task CleanGameLogsAsync(string gameFolder)
        {
            var cleaned = 0;
            foreach (var relative in StartGameOption.WavesLogFolders)
            {
                var target = Path.Combine(gameFolder, relative);
                if (!Directory.Exists(target))
                    continue;
                try
                {
                    await Task.Run(() =>
                    {
                        foreach (var dir in Directory.EnumerateDirectories(target))
                            Directory.Delete(dir, true);
                        foreach (var file in Directory.EnumerateFiles(target))
                            File.Delete(file);
                    });
                    cleaned++;
                }
                catch (Exception ex)
                {
                    Logger.WriteWarning($"清理游戏日志目录失败：{target}，{ex.Message}");
                }
            }
            if (cleaned > 0)
            {
                Logger.WriteInfo($"已清理 {cleaned} 个游戏日志目录");
            }
        }

        private static string? ResolveStartGameExecutablePath(string gameFolder, StartGameOption option)
        {
            IReadOnlyCollection<string> executableCandidates = option.Type switch
            {
                GameType.Waves => StartGameOption.GetWavesExes,
                GameType.Punish => StartGameOption.GetPunishExes,
                _ => Array.Empty<string>(),
            };

            string? selectedExe = option.Type switch
            {
                GameType.Waves => option.WavesOption?.BaseExe,
                GameType.Punish => option.PunishOption?.BaseExe,
                _ => null,
            };

            if (!string.IsNullOrWhiteSpace(selectedExe))
            {
                var selectedPath = Path.Combine(gameFolder, selectedExe);
                if (File.Exists(selectedPath))
                {
                    return selectedPath;
                }
            }

            foreach (var candidate in executableCandidates)
            {
                var candidatePath = Path.Combine(gameFolder, candidate);
                if (File.Exists(candidatePath))
                {
                    return candidatePath;
                }
            }

            return null;
        }
    }
}
