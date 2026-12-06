using System.Text.Json.Serialization.Metadata;
using Waves.Core.Contracts;
using Waves.Core.GameContext.ContextsV2.Waves;
using Waves.Core.Models;
using Waves.Core.Models.Enums;
using Waves.Core.Models.OfficialLauncher;
using Waves.Core.Models.Options;
using Waves.Core.Services.GameResourceProvider;

namespace Waves.Core.Services;

/// <summary>
/// 官方启动器安装记录工具：向游戏目录写入官方启动器（KRLauncher）格式的安装记录，
/// 使官方启动器"定位游戏目录"时识别为已安装，避免触发全量重下。
/// </summary>
public class OfficialLauncherRecordService
{
    public const string InstalledConfigFileName = "launcherDownloadConfig.json";
    public const string PackVersionDirName = "launcherDownloadConfig";
    public const string LocalIndexFileName = "LocalGameResources.json";

    public LoggerService Logger { get; }
    public AppSettings AppSettings { get; }
    public IServiceProvider ServiceProvider { get; }

    public OfficialLauncherRecordService(
        [FromKeyedServices("AppLog")] LoggerService loggerService,
        AppSettings appSettings,
        IServiceProvider serviceProvider
    )
    {
        Logger = loggerService;
        AppSettings = appSettings;
        ServiceProvider = serviceProvider;
    }

    public async Task<OfficialRecordLocateResult> LocateGameFolderAsync(CancellationToken token = default)
    {
        var context = await ResolveContextAsync(token);
        if (context is null)
        {
            return new OfficialRecordLocateResult { State = OfficialRecordLocateState.GameFolderMissing };
        }
        if (context.GameType != GameType.Waves)
        {
            return new OfficialRecordLocateResult { State = OfficialRecordLocateState.NotWavesGame };
        }
        var gameFolder = await context.GameLocalConfig.GetConfigAsync(
            GameLocalSettingName.GameLauncherBassFolder,
            token
        );
        if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
        {
            return new OfficialRecordLocateResult { State = OfficialRecordLocateState.GameFolderMissing };
        }
        var isEmpty = false;
        try
        {
            isEmpty = !Directory.EnumerateFileSystemEntries(gameFolder).Any();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Logger.WriteWarning($"游戏目录枚举失败，按非空处理：{gameFolder}；{ex.Message}");
        }
        if (isEmpty)
        {
            return new OfficialRecordLocateResult { State = OfficialRecordLocateState.GameFolderEmpty };
        }
        if (string.IsNullOrWhiteSpace(context.Config.GameExeName)
            || !File.Exists(Path.Combine(gameFolder, context.Config.GameExeName)))
        {
            return new OfficialRecordLocateResult { State = OfficialRecordLocateState.GameExeMissing };
        }
        var configPath = Path.Combine(gameFolder, InstalledConfigFileName);
        var existingConfig = await DeserializeAsync(
            configPath,
            OfficialLauncherJsonContext.Default.OfficialInstalledConfig,
            token
        );
        return new OfficialRecordLocateResult
        {
            State = OfficialRecordLocateState.Ready,
            GameFolder = gameFolder,
            ContextName = context.ContextName,
            HasExistingRecord = File.Exists(configPath),
            ExistingBundles = existingConfig?.Bundles?.Keys.ToList() ?? [],
        };
    }

    public async Task<OfficialInstallRecord?> BuildInstallRecordAsync(
        CancellationToken token = default
    )
    {
        var context = await ResolveContextAsync(token);
        if (context is null)
            return null;
        var provider = context.GameResourceProvider;
        if (provider is not BundleGameResourceProvider bundleProvider)
        {
            try
            {
                var localVersion = await context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.LocalGameVersion, token);
                if (string.IsNullOrWhiteSpace(localVersion))
                    return null;
                return new OfficialInstallRecord(
                    context.Config.AppId,
                    "default",
                    [new OfficialPackVersion("default", localVersion)]
                )
                {
                    IsLegacy = true,
                };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Logger.WriteError($"旧协议配置拉取失败：{ex.Message}");
                return null;
            }
        }
        return await BuildBundleRecordAsync(context, bundleProvider, token);
    }

    public async Task<OfficialRecordWriteResult> WriteInstallRecordAsync(
        string gameFolder,
        OfficialInstallRecord record,
        CancellationToken token = default
    )
    {
        var staged = new List<(string TempPath, string TargetPath, string RelativePath)>();
        var failed = new List<string>();
        try
        {
            ValidateRecord(record);
            token.ThrowIfCancellationRequested();
            await StageInstalledConfigAsync(gameFolder, record, staged, failed, token);
            await StagePackVersionsAsync(gameFolder, record, staged, failed, token);
            foreach (var additional in record.AdditionalBundles)
            {
                await StagePackVersionsAsync(gameFolder, ToInstallRecord(record, additional), staged, failed, token);
            }

        }
        catch (OperationCanceledException)
        {
            CleanupStaged(staged);
            throw;
        }
        catch (Exception ex)
        {
            Logger.WriteError($"官方安装记录写入异常：{ex.Message}");
            failed.Add(InstalledConfigFileName);
            CleanupStaged(staged);
            return new OfficialRecordWriteResult { FailedFiles = failed.Distinct(StringComparer.OrdinalIgnoreCase).ToList() };
        }
        if (failed.Count > 0)
        {
            CleanupStaged(staged);
            Logger.WriteWarning($"官方安装记录部分生成失败，本次写入全部不生效：{string.Join(", ", failed.Distinct())}");
            return new OfficialRecordWriteResult { FailedFiles = failed.Distinct(StringComparer.OrdinalIgnoreCase).ToList() };
        }

        var written = new List<string>();
        var backups = new Dictionary<string, byte[]?>(StringComparer.OrdinalIgnoreCase);
        var applied = new List<string>();
        var currentFile = InstalledConfigFileName;
        try
        {
            // 在替换任何目标前完成全部备份；共享分包只备份一次，保留原始字节和编码。
            foreach (var (tempPath, targetPath, relativePath) in staged)
            {
                currentFile = relativePath;
                token.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(tempPath))
                    backups[targetPath] = File.Exists(targetPath)
                        ? await File.ReadAllBytesAsync(targetPath, token)
                        : null;
            }
            foreach (var (tempPath, targetPath, relativePath) in staged)
            {
                currentFile = relativePath;
                token.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(tempPath))
                {
                    File.Move(tempPath, targetPath, true);
                    applied.Add(targetPath);
                }
                written.Add(relativePath);
            }
        }
        catch (Exception ex)
        {
            failed.Add(currentFile);
            foreach (var targetPath in applied.AsEnumerable().Reverse())
            {
                try
                {
                    if (backups[targetPath] is { } oldContent)
                        await WriteAtomicAsync(targetPath, oldContent, CancellationToken.None);
                    else
                        File.Delete(targetPath);
                }
                catch (Exception rollbackError)
                {
                    failed.Add(Path.GetRelativePath(gameFolder, targetPath));
                    Logger.WriteError($"官方记录回滚失败：{targetPath}；{rollbackError.Message}");
                }
            }
            if (ex is OperationCanceledException)
                throw;
            Logger.WriteWarning($"官方记录替换失败，已尝试回滚本次替换：{currentFile}；{ex.Message}");
            return new OfficialRecordWriteResult
            {
                FailedFiles = failed.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            };
        }
        finally
        {
            CleanupStaged(staged);
        }
        return new OfficialRecordWriteResult
        {
            WrittenFiles = written.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
        };
    }

    private void CleanupStaged(List<(string TempPath, string TargetPath, string RelativePath)> staged)
    {
        foreach (var (tempPath, _, _) in staged)
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception ex)
            {
                Logger.WriteWarning($"官方记录临时文件清理失败：{tempPath}；{ex.Message}");
            }
        }
    }

    private static OfficialInstallRecord ToInstallRecord(
        OfficialInstallRecord source,
        OfficialBundleRecord bundle
    ) =>
        new(source.AppId, bundle.BundleName, bundle.Packs);

    public async Task<OfficialRecordWriteResult> WriteResourceIndexAsync(
        string gameFolder,
        OfficialInstallRecord record,
        CancellationToken token = default
    )
    {
        var written = new List<string>();
        var failed = new List<string>();
        try
        {
            var content = await BuildResourceIndexContentAsync(record, token);
            var path = Path.Combine(gameFolder, LocalIndexFileName);
            if (
                await TryWriteAtomicAsync(
                    path,
                    content,
                    token
                )
            )
                written.Add(LocalIndexFileName);
            else
                failed.Add(LocalIndexFileName);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.WriteError($"官方资源清单写入失败：{ex.Message}");
            failed.Add(LocalIndexFileName);
        }
        return new OfficialRecordWriteResult { WrittenFiles = written, FailedFiles = failed };
    }

    private async Task<string> BuildResourceIndexContentAsync(
        OfficialInstallRecord record,
        CancellationToken token
    )
    {
        var files = await FetchTargetManifestAsync(record, token);
        if (!files.Any(x => !string.IsNullOrWhiteSpace(x.Dest)))
            throw new InvalidDataException("官方资源清单为空。");
        var indexRecord = new OfficialGameResourceRecord
        {
            Resource = files
                .Where(x => !string.IsNullOrWhiteSpace(x.Dest))
                .GroupBy(x => x.Dest, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.First())
                .Select(x => new OfficialResourceFileInfo
                {
                    Dest = x.Dest.Replace('\\', '/'),
                    Size = x.Size,
                    Md5 = x.Hash ?? string.Empty,
                    FromFolder = x.FromFolder,
                    ChunkInfos = x.Chunks.Count == 0
                        ? null
                        : x.Chunks
                            .Select(c => new OfficialResourceChunkInfo
                            {
                                Start = c.Start,
                                End = c.End,
                                Md5 = c.Hash ?? string.Empty,
                            })
                            .ToList(),
                })
                .ToList(),
        };
        return JsonSerializer.Serialize(indexRecord,
            OfficialLauncherJsonContext.Default.OfficialGameResourceRecord);
    }

    public async Task<OfficialRecordWriteResult> RemoveRecordsAsync(
        string gameFolder,
        CancellationToken token = default
    )
    {
        var removed = new List<string>();
        var failed = new List<string>();
        TryDelete(Path.Combine(gameFolder, InstalledConfigFileName), removed, failed);
        TryDeleteDirectory(Path.Combine(gameFolder, PackVersionDirName), removed, failed);
        TryDelete(Path.Combine(gameFolder, LocalIndexFileName), removed, failed);
        return new OfficialRecordWriteResult { RemovedEntries = removed, FailedFiles = failed };
    }

    private void TryDeleteDirectory(string path, List<string> removed, List<string> failed)
    {
        try
        {
            if (!Directory.Exists(path))
                return;
            if (IsReparsePoint(path))
            {
                Logger.WriteWarning($"拒绝沿目录联接移除官方分包记录：{path}");
                failed.Add($"{PackVersionDirName}/");
                return;
            }
            foreach (var file in Directory.GetFiles(path, "*.json"))
            {
                var relative = $"{PackVersionDirName}/{Path.GetFileName(file)}";
                try
                {
                    File.Delete(file);
                    removed.Add(relative);
                }
                catch (Exception ex)
                {
                    Logger.WriteWarning($"官方记录删除失败：{file}；{ex.Message}");
                    failed.Add(relative);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.WriteWarning($"官方记录目录访问失败：{path}；{ex.Message}");
            failed.Add($"{PackVersionDirName}/");
        }
    }

    /// <summary>
    /// 分包协议：从服务器分包配置组装安装记录，版本取本地已安装记录。
    /// 多画质检测：按 Haiyu 既有的 BunlePackVersion_* 分包版本记录（GetBunlesAsync 同款判定）
    /// 扫描全部画质组合，已安装的组合全部登记为 bundle 节点（官方 bundles 字典支持多节点并存）。
    /// </summary>
    private async Task<OfficialInstallRecord?> BuildBundleRecordAsync(
        IGameContextV2 context,
        BundleGameResourceProvider bundleProvider,
        CancellationToken token
    )
    {
        GameLauncherBunleSource source;
        try
        {
            source = await bundleProvider.ReadConfigAsync(token);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Logger.WriteError($"分包配置拉取失败：{ex.Message}");
            return null;
        }
        var savedName = await context.GameLocalConfig.GetConfigAsync(
            GameLocalSettingName.BunleName,
            token
        );
        var name =
            savedName
            ?? context.Config.BunleDefaultBundleName
            ?? (source.Bundles.Count == 1 ? source.Bundles.Keys.Single() : null);
        if (
            string.IsNullOrWhiteSpace(name)
            || !source.Bundles.TryGetValue(name, out var bundle)
            || bundle.ResourcePacks.Count == 0
        )
        {
            Logger.WriteWarning($"无法确定分包组合：{name ?? "(null)"}");
            return null;
        }
        var additional = new List<OfficialBundleRecord>();
        // 逐分包本地版本（BunlePackVersion_*，含"无分包记录时回退 LocalGameVersion"的既有语义）：
        // 附加画质可能停留在旧版本（装完未更），必须按本地实际版本写入——
        // 写服务器当前版本会给陈旧画质制造假"最新"记录，用户切过去文件缺失。
        var allPackNames = source.Bundles.Values
            .SelectMany(b => b.ResourcePacks)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var localVersions = await bundleProvider.ReadVersionsAsync(allPackNames, token);
        foreach (var (bundleName, bundleConfig) in source.Bundles)
        {
            if (bundleName == name || bundleConfig.ResourcePacks.Count == 0)
                continue;
            // 与 GetBunlesAsync 相同的已安装判定：该画质分包版本记录非空即视为已安装。
            var installedVersion = await context.GameLocalConfig.GetConfigAsync(
                GameLocalSettingName.GetBunlePackVersionKey(bundleName),
                token
            );
            if (string.IsNullOrWhiteSpace(installedVersion))
                continue;
            additional.Add(
                new OfficialBundleRecord(
                    bundleName,
                    BuildPackVersions(localVersions, bundleConfig)
                )
            );
        }
        return new OfficialInstallRecord(
            context.Config.AppId,
            name,
            BuildPackVersions(localVersions, bundle)
        )
        {
            AdditionalBundles = additional,
        };
    }

    /// <summary>从本地记录的逐分包版本取某画质组合的版本（本地记录缺失的置空，写入时跳过——诚实留白交给官方修复流程）。</summary>
    private static IReadOnlyList<OfficialPackVersion> BuildPackVersions(
        Dictionary<string, string> localVersions,
        GameLauncherBundle bundle
    ) =>
        bundle.ResourcePacks
            .Select(packName => new OfficialPackVersion(
                packName,
                localVersions.TryGetValue(packName, out var version) ? version : string.Empty
            ))
            .ToList();

    /// <summary>目录中是否存在任意官方记录（安装配置或资源清单）。</summary>
    public async Task<bool> HasAnyRecordAsync(string gameFolder, CancellationToken token = default)
    {
        var configPath = Path.Combine(gameFolder, InstalledConfigFileName);
        var indexPath = Path.Combine(gameFolder, LocalIndexFileName);
        return await Task.Run(() => File.Exists(configPath) || File.Exists(indexPath)
            || Directory.Exists(Path.Combine(gameFolder, PackVersionDirName))
                && Directory.EnumerateFiles(Path.Combine(gameFolder, PackVersionDirName), "*.json").Any(), token);
    }

    /// <summary>
    /// 拉取目标版本全量文件清单，语义与官方多画质并存对齐：
    /// 主 bundle + 全部附加画质组合分别拉取 verification（已展开 zip/patch 载体），
    /// 归并 group 载体的 DstFiles，按 dest 去重合并（common 为各画质共有分包，
    /// 索引内容天然一致自动合一；各画质独有分包互相补充），得到目录实际承载的全部文件台账。
    /// </summary>
    private async Task<List<GameFileInfo>> FetchTargetManifestAsync(
        OfficialInstallRecord record,
        CancellationToken token
    )
    {
        var context = await ResolveContextAsync(token);
        if (context is null)
            throw new InvalidOperationException("游戏上下文不可用。");
        var bundles = new[] { new OfficialBundleRecord(record.BundleName, record.Packs) }
            .Concat(record.AdditionalBundles);
        var files = new List<GameFileInfo>();
        foreach (var bundle in bundles)
        {
            token.ThrowIfCancellationRequested();
            // 安装记录保留每个分包的本地真实版本；LocalGameResources 是修复用的目标清单，
            // 必须按服务器当前版本取索引，否则旧画质/旧主包版本会被当前配置校验拒绝。
            var parameter = new GameResourceParameter { BundleName = bundle.BundleName };
            var summary = await context.GetResourceSummaryAsync(parameter, token);
            if (string.IsNullOrWhiteSpace(summary.OfficialVersion))
                throw new InvalidDataException($"无法解析画质组合 {bundle.BundleName} 的官方目标版本。");
            var verification = await context.GetVerificationResourceAsync(summary.OfficialVersion, parameter, token);
            files.AddRange(verification.DefaultResource);
            foreach (var group in verification.PatchResources.Where(x => x.IsGroup))
                files.AddRange(group.DstFiles);
        }
        return files;
    }

    /// <summary>生成安装配置的临时文件（不替换目标；合并语义：保留其他 bundle 节点与 appId，覆盖当前 bundle/旧协议顶层版本）。</summary>
    private async Task StageInstalledConfigAsync(
        string gameFolder,
        OfficialInstallRecord record,
        List<(string TempPath, string TargetPath, string RelativePath)> staged,
        List<string> failed,
        CancellationToken token
    )
    {
        var path = Path.Combine(gameFolder, InstalledConfigFileName);
        OfficialInstalledConfig config = new();
        if (File.Exists(path))
        {
            config = JsonSerializer.Deserialize(
                await File.ReadAllTextAsync(path, token),
                OfficialLauncherJsonContext.Default.OfficialInstalledConfig
            ) ?? throw new InvalidDataException("已有官方安装记录为空，未覆盖原文件。");
            if (config.Bundles is null)
                throw new InvalidDataException("已有官方安装记录的 bundles 无效，未覆盖原文件。");
        }
        config.AppId = record.AppId;
        if (record.IsLegacy)
        {
            // 旧协议：顶层 version/state 即官方旧格式的全部安装状态。
            config.Version = record.Packs[0].Version;
            config.State = string.Empty;
        }
        else
        {
            config.Bundles[record.BundleName] = new OfficialBundleInstalledInfo
            {
                Version = record.Packs[0].Version,
                State = string.Empty,
                ResourcePacks = record.Packs.Select(x => x.Name).ToList(),
            };
            // 多画质并存：同目录已安装的其他画质组合一并登记 bundle 节点
            //（与官方 kr_game_temp.bin 按 (resId, bundleName) 多条目录绑定的语义一致）。
            foreach (var additional in record.AdditionalBundles)
            {
                config.Bundles[additional.BundleName] = new OfficialBundleInstalledInfo
                {
                    Version = additional.Packs[0].Version,
                    State = string.Empty,
                    ResourcePacks = additional.Packs.Select(x => x.Name).ToList(),
                };
            }
        }
        await StageFileAsync(
            path,
            JsonSerializer.Serialize(config, OfficialLauncherJsonContext.Default.OfficialInstalledConfig),
            InstalledConfigFileName,
            staged,
            failed,
            token
        );
    }

    /// <summary>生成分包版本文件的临时文件（不替换目标；内容与目标一致的幂等文件直接计入成功、不生成临时文件）。</summary>
    private async Task StagePackVersionsAsync(
        string gameFolder,
        OfficialInstallRecord record,
        List<(string TempPath, string TargetPath, string RelativePath)> staged,
        List<string> failed,
        CancellationToken token
    )
    {
        if (record.IsLegacy)
            return;
        var dir = Path.Combine(gameFolder, PackVersionDirName);
        if (Directory.Exists(dir) && IsReparsePoint(dir))
        {
            Logger.WriteWarning($"拒绝沿目录联接写入官方分包记录：{dir}");
            failed.Add($"{PackVersionDirName}/");
            return;
        }
        Directory.CreateDirectory(dir);
        foreach (var pack in record.Packs)
        {
            if (string.IsNullOrWhiteSpace(pack.Name) || string.IsNullOrWhiteSpace(pack.Version))
                continue;
            var path = Path.Combine(dir, pack.Name + ".json");
            if (staged.Any(x => string.Equals(x.TargetPath, path, StringComparison.OrdinalIgnoreCase)))
                continue;
            var content = JsonSerializer.Serialize(
                new OfficialPackVersionConfig { PackName = pack.Name, Version = pack.Version },
                OfficialLauncherJsonContext.Default.OfficialPackVersionConfig
            );
            if (File.Exists(path) && IsReparsePoint(path))
            {
                Logger.WriteWarning($"拒绝沿文件链接访问官方分包记录：{path}");
                failed.Add($"{PackVersionDirName}/{pack.Name}.json");
                continue;
            }
            if (
                File.Exists(path)
                && (await File.ReadAllTextAsync(path, token)).Trim() == content.Trim()
            )
            {
                staged.Add((string.Empty, path, $"{PackVersionDirName}/{pack.Name}.json"));
                continue;
            }
            await StageFileAsync(
                path,
                content,
                $"{PackVersionDirName}/{pack.Name}.json",
                staged,
                failed,
                token
            );
        }
    }

    private async Task StageFileAsync(
        string path,
        string content,
        string relativePath,
        List<(string TempPath, string TargetPath, string RelativePath)> staged,
        List<string> failed,
        CancellationToken token
    )
    {
        try
        {
            if ((File.Exists(path) || Directory.Exists(path)) && IsReparsePoint(path))
                throw new IOException($"拒绝覆盖链接目标：{path}");
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);
            var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
            // 先登记临时文件，写入失败或取消时也能清理部分内容。
            staged.Add((tempPath, path, relativePath));
            await File.WriteAllTextAsync(tempPath, content, token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Logger.WriteWarning($"官方记录生成失败：{path}；{ex.Message}");
            failed.Add(relativePath);
        }
    }

    private static bool IsReparsePoint(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private void TryDelete(string path, List<string> removed, List<string> failed)
    {
        try
        {
            if (!File.Exists(path))
                return;
            File.Delete(path);
            removed.Add(Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            Logger.WriteWarning($"官方记录删除失败：{path}；{ex.Message}");
            failed.Add(Path.GetFileName(path));
        }
    }

    private static async Task<bool> TryWriteAtomicAsync(
        string path,
        string content,
        CancellationToken token
    )
    {
        try
        {
            await WriteAtomicAsync(path, Encoding.UTF8.GetBytes(content), token);
            return true;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return false; }
    }

    private static async Task WriteAtomicAsync(string path, byte[] content, CancellationToken token)
    {
        if ((File.Exists(path) || Directory.Exists(path)) && IsReparsePoint(path))
            throw new IOException($"拒绝覆盖链接目标：{path}");
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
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

    private static void ValidateRecord(OfficialInstallRecord record)
    {
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bundle in new[] { new OfficialBundleRecord(record.BundleName, record.Packs) }.Concat(record.AdditionalBundles))
        {
            if (string.IsNullOrWhiteSpace(bundle.BundleName) || bundle.Packs.Count == 0
                || string.IsNullOrWhiteSpace(bundle.Packs[0].Version))
                throw new InvalidDataException("安装记录缺少画质组合或本地主分包版本。");
            foreach (var pack in bundle.Packs)
            {
                if (string.IsNullOrWhiteSpace(pack.Name) || pack.Name is "." or ".."
                    || pack.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("分包名称必须是单个有效文件名。");
                if (versions.TryGetValue(pack.Name, out var version) && version != pack.Version)
                    throw new InvalidDataException($"共享分包版本不一致：{pack.Name}");
                versions[pack.Name] = pack.Version;
            }
        }
    }

    private static async Task<T?> DeserializeAsync<T>(
        string path,
        JsonTypeInfo<T> typeInfo,
        CancellationToken token
    )
    {
        try
        {
            var content = await File.ReadAllTextAsync(path, token);
            return JsonSerializer.Deserialize(content, typeInfo);
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return default;
        }
    }

    private async Task<IGameContextV2?> ResolveContextAsync(CancellationToken token)
    {
        var contextName = await AppSettings.GetWavesAutoOpenContextAsync(token);
        if (string.IsNullOrWhiteSpace(contextName))
        {
            contextName = nameof(WavesMainGameContextV2);
        }
        return ServiceProvider.GetKeyedService<IGameContextV2>(contextName);
    }
}
