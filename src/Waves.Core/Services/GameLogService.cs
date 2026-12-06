namespace Waves.Core.Services;

/// <summary>
/// 鸣潮客户端日志工具：定位 Client\Saved\Logs 下的 Client*.log 并解密 ELog 加密内容
/// </summary>
public class GameLogService : IGameLogService
{
    /// <summary>
    /// 鸣潮客户端日志目录（相对游戏根目录）
    /// </summary>
    public const string LogsRelativeFolder = "Client\\Saved\\Logs";

    /// <summary>
    /// 只处理 Client 前缀日志（Client.log 与 Client-backup-*.log）；
    /// cgsdk_.log 未加密且每次启动被游戏覆盖、Logs\NGX 为 NVIDIA 配置，均不处理
    /// </summary>
    public const string LogSearchPattern = "Client*.log";

    /// <summary>
    /// 解密输出文件名后缀
    /// </summary>
    public const string DecryptedSuffix = ".decrypted.log";

    public GameLogService(
        [FromKeyedServices("AppLog")] LoggerService loggerService,
        AppSettings appSettings,
        IServiceProvider serviceProvider
    )
    {
        LoggerService = loggerService;
        AppSettings = appSettings;
        ServiceProvider = serviceProvider;
    }

    public LoggerService LoggerService { get; }
    public AppSettings AppSettings { get; }
    public IServiceProvider ServiceProvider { get; }

    public async Task<GameLogLocateResult?> LocateGameLogsAsync(CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var contextName = await AppSettings.GetWavesAutoOpenContextAsync(token);
            if (string.IsNullOrWhiteSpace(contextName))
                contextName = nameof(WavesMainGameContextV2);
            var context = ServiceProvider.GetRequiredKeyedService<IGameContextV2>(contextName);
            return await LocateGameLogsAsync(context, token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            LoggerService.WriteWarning($"定位游戏日志失败：{ex.Message}");
            return null;
        }
    }

    public async Task<GameLogDecryptResult> DecryptGameLogsAsync(
        IReadOnlyList<string> logFiles,
        string outputFolder,
        CancellationToken token = default
    )
    {
        ArgumentNullException.ThrowIfNull(logFiles);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputFolder);

        var decryptedCount = 0;
        var copiedCount = 0;
        var failedCount = 0;
        var keyMismatchCount = 0;
        foreach (var logFile in logFiles)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var input = await ReadLogBytesAsync(logFile, token);

                // UTF-8 BOM 开头即未加密的明文日志，原样复制；否则按 ELog 双 key 异或解密
                if (!KrKeyHelper.IsELogEncrypted(input))
                {
                    var copiedPath = Path.Combine(
                        outputFolder,
                        Path.GetFileName(logFile) + DecryptedSuffix
                    );
                    await WriteLogBytesAsync(copiedPath, input, token);
                    copiedCount++;
                    continue;
                }

                var decrypted = KrKeyHelper.TransformELog(input);

                // 有效性校验：key 变更后解密结果是乱码而非明文，不导出、单独计数提示
                if (!KrKeyHelper.IsValidDecryptedLog(decrypted))
                {
                    keyMismatchCount++;
                    LoggerService.WriteError(
                        $"日志解密校验未通过（游戏可能已更换加密key，请更新 KrKeyHelper 中的 ELog key）: {Path.GetFileName(logFile)}"
                    );
                    continue;
                }

                var decryptedPath = Path.Combine(
                    outputFolder,
                    Path.GetFileName(logFile) + DecryptedSuffix
                );
                await WriteLogBytesAsync(decryptedPath, decrypted, token);
                decryptedCount++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                failedCount++;
                LoggerService.WriteError($"解密日志失败 {Path.GetFileName(logFile)}: {ex.Message}");
            }
        }
        return new GameLogDecryptResult
        {
            DecryptedCount = decryptedCount,
            CopiedCount = copiedCount,
            FailedCount = failedCount,
            KeyMismatchCount = keyMismatchCount,
        };
    }

    public async Task<string> DecryptGameLogsAsync(string filePath,CancellationToken token = default)
    {
        var input = await ReadLogBytesAsync(filePath, token);

        // UTF-8 BOM 开头即未加密的明文日志，原样复制；否则按 ELog 双 key 异或解密
        if (!KrKeyHelper.IsELogEncrypted(input))
        {
            return Encoding.UTF8.GetString(input);
        }

        var decrypted = KrKeyHelper.TransformELog(input);
        if (!KrKeyHelper.IsValidDecryptedLog(decrypted))
            throw new InvalidDataException("日志解密校验失败，游戏可能已更换加密密钥或日志已损坏。");
        return Encoding.UTF8.GetString(decrypted);
    }

    public async Task<GameLogLocateResult?> LocateGameLogsAsync(
        IGameContextV2 contextV2,
        CancellationToken token = default
    )
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var gameFolder = await contextV2.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.GameLauncherBassFolder,
                token
            );
            if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
            {
                return new GameLogLocateResult { State = GameLogLocateState.GameFolderMissing };
            }

            var logsFolder = Path.Combine(gameFolder, LogsRelativeFolder);
            if (!Directory.Exists(logsFolder))
            {
                return new GameLogLocateResult { State = GameLogLocateState.LogsFolderMissing };
            }

            var logFiles = new DirectoryInfo(logsFolder)
                .EnumerateFiles(LogSearchPattern, SearchOption.TopDirectoryOnly)
                .Where(x => !x.Name.EndsWith(DecryptedSuffix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.LastWriteTime)
                .Select(x => x.FullName)
                .ToList();
            if (logFiles.Count == 0)
            {
                return new GameLogLocateResult { State = GameLogLocateState.NoLogFiles };
            }

            return new GameLogLocateResult { State = GameLogLocateState.Ready, LogFiles = logFiles };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            LoggerService.WriteWarning($"定位游戏日志失败：{ex.Message}");
            return null;
        }
        
    }
    private static async Task<byte[]> ReadLogBytesAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 4096, useAsync: true);
        // 读取打开时的快照，避免游戏持续追加使导出一直追随文件增长。
        var data = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(data, token);
        return data;
    }

    private static async Task WriteLogBytesAsync(string path, byte[] content, CancellationToken token)
    {
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(tempPath, content, token);
            token.ThrowIfCancellationRequested();
            File.Move(tempPath, path, true);
        }
        finally
        {
            try { File.Delete(tempPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

}
