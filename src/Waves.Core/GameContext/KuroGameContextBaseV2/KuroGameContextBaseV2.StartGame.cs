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
                await SynchronizeGameProcessCoreAsync(CancellationToken.None);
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
                this._playGameTime = DateTime.UtcNow;
                PublishRuntimeState();
                StartGameRunTimer();
                Logger.WriteInfo("正在启动游戏……");
                this.GameEventPublisher.Publish(
                    new GameContextOutputArgs { Type = GameContextActionType.None }
                );
                return true;
            }
            catch (Exception ex)
            {
                this._isStarting = false;
                PublishRuntimeState();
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

        public TimeSpan GetGameTime()
        {
            if (!_isStarting || _playGameTime == DateTime.MinValue)
                return TimeSpan.Zero;
            var elapsed = DateTime.UtcNow - _playGameTime;
            return elapsed > TimeSpan.Zero ? elapsed : TimeSpan.Zero;
        }

        public async Task<bool> StopGameAsync()
        {
            await _gameProcessLock.WaitAsync();
            try
            {
                // 在结束外部启动的游戏前先接管运行时间，避免漏记本次会话。
                await SynchronizeGameProcessCoreAsync(CancellationToken.None);
                if (!_isStarting)
                    return false;
                var stopped = await GameProcessService.StopAsync(_gameExecutablePaths);
                if (stopped)
                {
                    Logger.WriteInfo("已强制退出游戏");
                    await OnGameExited();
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
