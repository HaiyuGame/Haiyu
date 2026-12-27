using Waves.Core.Models.Options;

namespace Waves.Core.Services.GameResourceProvider;

/// <summary>分包协议：配置查询和逐包索引适配，不下载游戏文件，也不写安装状态。</summary>
public sealed partial class BundleGameResourceProvider : IGameResourceProvider
{
    private static readonly HttpClient DefaultClient = new(
        new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }
    );
    private readonly Func<HttpClient> _getClient;

    public BundleGameResourceProvider()
        : this(DefaultClient) { }

    public BundleGameResourceProvider(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        _getClient = () => client;
    }

    public BundleGameResourceProvider(IHttpClientService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _getClient = () => service.HttpClient;
    }

    public GameLocalConfig LocalConfig { get; private set; } = null!;
    public KuroGameApiConfig ApiConfig { get; private set; } = null!;

    /// <summary>null 使用服务端组合/全局配置中的 Apply Method。</summary>
    public string? ApplyMethod { get; set; }
    public string? CurrentBundleName { get; set; }
    private string? _savedBundleName;

    public void SetConfig(GameLocalConfig gameLocal, KuroGameApiConfig apiConfig)
    {
        LocalConfig = gameLocal ?? throw new ArgumentNullException(nameof(gameLocal));
        ApiConfig = apiConfig ?? throw new ArgumentNullException(nameof(apiConfig));
    }

    public async Task<GameLauncherBunleSource> ReadConfigAsync(CancellationToken token = default)
    {
        if (LocalConfig is null || ApiConfig is null)
            throw new InvalidOperationException("请先调用 SetConfig 初始化资源管理器。");
        if (string.IsNullOrWhiteSpace(ApiConfig.BunleConfigUrl))
            throw new InvalidOperationException(
                "请配置 BunleConfigUrl，或读取新版启动器的 Assets/KRApp.conf。"
            );
        _savedBundleName = await LocalConfig.GetConfigAsync(GameLocalSettingName.BunleName, token);
        var source = await ReadJsonAsync(
            ConfigurationUrls(),
            GameLauncherBunleSourceContext.Default.GameLauncherBunleSource,
            token
        );
        if (source.Bundles.Count == 0 || source.ResourcePacks.Count == 0)
            throw new InvalidDataException("分包地址返回的配置未包含 bundles/resourcePacks。");
        return source;
    }

    private string GetBundleName(GameLauncherBunleSource source, GameResourceParameter? parameter)
    {
        if (!string.IsNullOrWhiteSpace(parameter?.BundleName))
            return parameter.BundleName;
        if (!string.IsNullOrWhiteSpace(CurrentBundleName))
            return CurrentBundleName;
        if (!string.IsNullOrWhiteSpace(_savedBundleName))
            return _savedBundleName;
        if (!string.IsNullOrWhiteSpace(ApiConfig.BunleDefaultBundleName))
            return ApiConfig.BunleDefaultBundleName;
        if (source.Bundles.ContainsKey("default"))
            return "default";
        if (source.Bundles.Count == 1)
            return source.Bundles.Keys.Single();
        throw new InvalidOperationException(
            "请选择资源组合并传入 BundleName，或设置 CurrentBundleName。"
        );
    }

    private static GameLauncherBundle SelectBundle(
        Dictionary<string, GameLauncherBundle> bundles,
        Dictionary<string, BundleResourcePack> packs,
        string name
    )
    {
        if (
            !bundles.TryGetValue(name, out var bundle) || bundle.ResourcePacks is not { Count: > 0 }
        )
            throw new InvalidOperationException($"资源组合不存在或未包含资源包：{name}");
        foreach (var packName in bundle.ResourcePacks)
        {
            ValidateRelativePath(packName, false);
            if (packName.Contains('/') || packName.Contains('\\'))
                throw new InvalidDataException("资源包名称应为单一目录名。");
            if (
                !packs.TryGetValue(packName, out var pack)
                || string.IsNullOrWhiteSpace(pack.Version)
            )
                throw new InvalidDataException(
                    $"资源组合 {name} 引用了缺失或无版本的资源包：{packName}"
                );
            ValidateRelativePath(pack.Version, false);
            if (pack.Version.Contains('/') || pack.Version.Contains('\\'))
                throw new InvalidDataException($"资源包版本应为单一路径段：{packName}");
        }
        return bundle;
    }

    public async Task<Dictionary<string, string>> ReadVersionsAsync(
        IEnumerable<string> names,
        CancellationToken token = default
    )
    {
        var localVersion =
            await LocalConfig.GetConfigAsync(GameLocalSettingName.LocalGameVersion, token) ?? "";
        var versions = new Dictionary<string, string>(StringComparer.Ordinal);
        var keys = names.Distinct(StringComparer.Ordinal).ToArray();
        var hasPackRecords = false;
        foreach (
            var name in keys.Concat(["Common", "HD", "SD", "UHD"]).Distinct(StringComparer.Ordinal)
        )
        {
            var version = await LocalConfig.GetConfigAsync(
                GameLocalSettingName.GetBunlePackVersionKey(name),
                token
            );
            hasPackRecords |= version is not null;
            versions[name] = version ?? "";
        }
        return keys.ToDictionary(
            name => name,
            name => hasPackRecords ? versions[name] : localVersion,
            StringComparer.Ordinal
        );
    }

    public async Task<bool> CheckUpdateAsync(
        GameResourceParameter? parameter = null,
        CancellationToken token = default
    )
    {
        var summary = await GetResourceSummaryAsync(parameter, token);
        return summary.Update.Availability != GameResourceAvailability.AlreadyCurrent;
    }

    public async Task<GameResourceSummary> GetResourceSummaryAsync(
        GameResourceParameter? parameter = null,
        CancellationToken token = default
    )
    {
        var source = await ReadConfigAsync(token);
        var name = GetBundleName(source, parameter);
        var bundle = SelectBundle(source.Bundles, source.ResourcePacks, name);
        var pre = GetPredownload(source, name);
        var names = bundle.ResourcePacks.Concat(pre?.Bundles[name].ResourcePacks ?? []);
        var versions = await ReadVersionsAsync(names, token);
        var apply = ResolveApplyMethod(source, bundle);
        var install = Describe(source.ResourcePacks, bundle, versions, false, false, apply);
        var update = Describe(source.ResourcePacks, bundle, versions, true, false, apply);
        var pred = pre is null
            ? null
            : Describe(
                pre.ResourcePacks,
                pre.Bundles[name],
                versions,
                true,
                false,
                ResolveApplyMethod(source, pre.Bundles[name])
            );
        return new GameResourceSummary
        {
            LocalVersion = versions[bundle.ResourcePacks[0]],
            BundleName = name,
            AvailableBundles = source.Bundles.Keys.ToList(),
            OfficialVersion = source.ResourcePacks[bundle.ResourcePacks[0]].Version,
            PredownloadVersion = pre is null
                ? null
                : pre.ResourcePacks[pre.Bundles[name].ResourcePacks[0]].Version,
            PredownloadEnabled = pre is not null,
            HistoricalVersions = (source.ResourcePacks[bundle.ResourcePacks[0]].PatchConfig ?? [])
                .Select(x => x.Version)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList(),
            Install = Summarize(install, apply),
            Update = Summarize(update, apply),
            Predownload = pred is null
                ? new GameResourceSize { Availability = GameResourceAvailability.NoPredownload }
                : Summarize(pred, ResolveApplyMethod(source, pre!.Bundles[name])),
        };
    }

    private static BundlePredownload? GetPredownload(GameLauncherBunleSource source, string name)
    {
        var pre = source.Predownload;
        if (pre is null || !pre.Bundles.ContainsKey(name)
            || (source.Bundles[name].Config.PredownloadSwitch ?? source.Config.PredownloadSwitch) != 1)
            return null;
        var bundle = SelectBundle(pre.Bundles, pre.ResourcePacks, name);
        return bundle.ResourcePacks.Any(n =>
            !source.ResourcePacks.TryGetValue(n, out var current)
            || CompareVersion(pre.ResourcePacks[n].Version, current.Version) > 0
        )
            ? pre
            : null;
    }

    public Task<GameVersionInfo> GetInstallGameResourceAsync(
        GameResourceParameter? parameter = null,
        CancellationToken token = default
    ) => BuildAsync(parameter, false, false, null, token);

    public Task<GameVersionInfo> GetUpdateGameResourceAsync(
        GameResourceParameter? parameter = null,
        CancellationToken token = default
    ) => BuildAsync(parameter, true, false, null, token);

    public Task<GameVersionInfo> GetGameProdownloadResourceAsync(
        GameResourceParameter? parameter = null,
        CancellationToken token = default
    ) => BuildAsync(parameter, true, true, null, token);

    public Task<GameVersionInfo> GetVerificationResourceAsync(
        string targetVersion,
        GameResourceParameter? parameter = null,
        CancellationToken token = default
    ) => BuildAsync(parameter, false, false, targetVersion, token);

    private async Task<GameVersionInfo> BuildAsync(
        GameResourceParameter? parameter,
        bool update,
        bool predownload,
        string? verificationVersion,
        CancellationToken token
    )
    {
        var source = await ReadConfigAsync(token);
        var name = GetBundleName(source, parameter);
        var packs = source.ResourcePacks;
        var bundles = source.Bundles;
        var cdns = source.CdnList;
        var bundle = SelectBundle(bundles, packs, name);
        // 下载类型或显式校验来源决定配置；版本匹配失败绝不切换来源。
        var usePredownload = predownload || verificationVersion is not null
            && parameter?.VerificationSource == GameVerificationSource.Predownload;
        if (usePredownload)
        {
            var pre = verificationVersion is null ? GetPredownload(source, name) : source.Predownload;
            if (pre is null || !pre.Bundles.ContainsKey(name))
            {
                if (verificationVersion is not null)
                    throw new InvalidOperationException($"预下载校验配置不存在：{verificationVersion}，资源组合：{name}");
                return new GameVersionInfo
                {
                    ResourceVersion = "2",
                    BundleName = name,
                    Availability = GameResourceAvailability.NoPredownload,
                };
            }
            packs = pre.ResourcePacks;
            bundles = pre.Bundles;
            bundle = SelectBundle(bundles, packs, name);
            if (pre.CdnList.Count > 0)
                cdns = pre.CdnList;
        }
        var target = packs[bundle.ResourcePacks[0]].Version;
        if (
            verificationVersion is not null
            && parameter?.VerificationPackVersions is { } expected
            && !MatchesTargets(packs, bundle, expected)
        )
            throw new InvalidOperationException(
                "逐包目标版本配置已失效，保留原下载清单并重新查询配置。"
            );
        if (verificationVersion is not null && verificationVersion != target)
            throw new InvalidOperationException($"目标版本配置已失效：{verificationVersion}");
        var versions = await ReadVersionsAsync(bundle.ResourcePacks, token);
        var packageType = SupportsPackageType
            ? parameter?.PackageType ?? await ReadPackageTypeAsync(name, token)
            : (GamePackageType?)null;
        var apply = ResolveApplyMethod(source, bundle);
        var selected = Describe(
            packs,
            bundle,
            versions,
            update,
            verificationVersion is not null,
            apply
        );
        var size = Summarize(selected, apply);
        var result = new GameVersionInfo
        {
            ResourceVersion = "2",
            BundleName = name,
            PackageType = packageType,
            SyncPackageTypeToGame = packageType is not null,
            OldGameVersion = versions[bundle.ResourcePacks[0]],
            NewGameVersion = target,
            Availability = size.Availability,
            DownloadSize = size.DownloadSize,
            TargetSize = size.TargetSize,
            RequiredSpace = size.RequiredSpace,
            ResourcePacks = selected.Select(x => x.Info).ToList(),
            CdnCandidates = OrderCdns(cdns)
                .Select(x => new GameResourceCdn
                {
                    Url = x.Url,
                    Priority = x.P,
                    SpeedWeight = x.K1,
                    PriorityWeight = x.K2,
                })
                .ToList(),
        };
        // 已是目标版本等非执行状态不请求索引；Legacy 的缺补丁规则不混入分包协议。
        if (result.Availability != GameResourceAvailability.Ready)
            return result;
        var comparison = new GameVersionInfo();
        var indexes = new Dictionary<string, PatchIndexGameResource>();
        foreach (
            var selection in selected.Where(x =>
                x.Info.Availability == GameResourceAvailability.Ready
            )
        )
        {
            token.ThrowIfCancellationRequested();
            var indexPath = selection.Patch?.IndexFile ?? selection.Pack.IndexFile;
            var hash = selection.Patch?.IndexFileMd5 ?? selection.Pack.IndexFileMd5;
            selection.Info.IndexUrlCandidates = OrderCdns(cdns)
                .Select(c => JoinUrl(c.Url, indexPath))
                .Distinct()
                .ToList();
            selection.Info.IndexHash = hash;
            var index = await ReadIndexAsync(selection.Info.IndexUrlCandidates, hash, token);
            if (packageType is not null)
                indexes[indexPath] = index;
            var filtered = packageType is not null
                ? BundleIndexFilter.Apply(index, packageType)
                : index;
            result.HasPackageTags |= index.TagGroups?.Any(x =>
                string.Equals(x.Key, "min", StringComparison.OrdinalIgnoreCase) && x.Value is not null) == true;
            MapIndex(result, filtered, selection, cdns, apply, verificationVersion is not null);
            if (update && packageType is not null)
            {
                var minimal = BundleIndexFilter.Apply(index, GamePackageType.Minimal);
                MapIndex(comparison, packageType == GamePackageType.Minimal ? index : minimal,
                    selection, cdns, apply, verificationVersion is not null);
            }
        }
        if (packageType is not null)
        {
            await ApplyGroupFallbackAsync(result, parameter, usePredownload, token);
            var ratioText = bundle.Config.Experiment.Download.DiskSpaceCalculationRatio
                ?? source.Config.Experiment.Download.DiskSpaceCalculationRatio;
            var ratio = double.TryParse(ratioText, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var configuredRatio) && configuredRatio > 0
                ? configuredRatio : 1.2;
            var gameFolder = await LocalConfig.GetConfigAsync(GameLocalSettingName.GameLauncherBassFolder, token);
            RecalculatePackageSizes(result, usePredownload, ratio, gameFolder);
            foreach (var selection in selected.Where(_ => result.HasPackageTags))
            {
                var urls = OrderCdns(cdns).Select(c => JoinUrl(c.Url, selection.Pack.IndexFile)).ToList();
                var origin = indexes.TryGetValue(selection.Pack.IndexFile, out var cachedIndex)
                    ? cachedIndex : await ReadIndexAsync(urls, selection.Pack.IndexFileMd5, token);
                var originPlan = new GameVersionInfo();
                MapIndex(originPlan, BundleIndexFilter.Apply(origin, packageType), selection, cdns, apply, true);
                selection.Info.TargetSize = originPlan.DefaultResource.Sum(x => x.Size);
            }
            result.TargetSize = selected.Sum(x => x.Info.TargetSize);
        }
        // 更新范围不区分资源量时，保留游戏侧状态，避免覆盖游戏内的资源操作。
        if (update && packageType is not null)
        {
            await ApplyGroupFallbackAsync(comparison, parameter, usePredownload, token);
            result.SyncPackageTypeToGame = SelectedFiles(result).Sum(x => x.Size)
                != SelectedFiles(comparison).Sum(x => x.Size);
            result.NeedsPackageTypeConfirmation = result.HasPackageTags && result.SyncPackageTypeToGame
                && await HasPackageStateChangedAsync(name, token);
        }
        result.DeleteFiles = result.DeleteFiles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return result;
    }

    public async Task<int> DeleteResourcePackFilesAsync(
        string packName,
        IProgress<double>? progress = null,
        CancellationToken token = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packName);
        var source = await ReadConfigAsync(token);
        var name =
            source.ResourcePacks.Keys.FirstOrDefault(x =>
                string.Equals(x, packName, StringComparison.OrdinalIgnoreCase)
            ) ?? throw new ArgumentException($"资源包不存在：{packName}", nameof(packName));
        var bundle = new GameLauncherBundle { ResourcePacks = [name] };
        SelectBundle(new() { [name] = bundle }, source.ResourcePacks, name);
        var selection = Describe(
                source.ResourcePacks,
                bundle,
                new() { [name] = "" },
                false,
                true,
                "default"
            )
            .Single();
        var urls = OrderCdns(source.CdnList)
            .Select(c => JoinUrl(c.Url, selection.Pack.IndexFile))
            .Distinct()
            .ToList();
        var index = await ReadIndexAsync(urls, selection.Pack.IndexFileMd5, token);
        var plan = new GameVersionInfo();
        MapIndex(plan, index, selection, source.CdnList, "default", true);
        var folder = await LocalConfig.GetConfigAsync(
            GameLocalSettingName.GameLauncherBassFolder,
            token
        );
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new DirectoryNotFoundException("游戏目录不存在。");
        var root = Path.GetFullPath(folder);
        var paths = plan
            .DefaultResource.Select(file => BuildFileHelper.ResolveFilePath(root, file.Dest))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        await Task.Run(
            () =>
            {
                foreach (var path in paths)
                {
                    token.ThrowIfCancellationRequested();
                    for (var current = path; current is not null; current = Path.GetDirectoryName(current))
                    {
                        if (
                            (File.Exists(current) || Directory.Exists(current))
                            && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0
                        )
                            throw new IOException($"资源路径包含目录或文件链接：{current}");
                        if (string.Equals(current, root, StringComparison.OrdinalIgnoreCase))
                            break;
                    }
                }
            },
            token
        );
        token.ThrowIfCancellationRequested();
        // 空记录明确表示未安装，避免移除键后回退到 LocalGameVersion。
        // 删除中途取消或失败也不再保留“该包完整安装”的版本记录。
        if (
            !await LocalConfig.SaveConfigAsync(
                GameLocalSettingName.GetBunlePackVersionKey(name),
                "",
                token
            )
        )
            throw new IOException($"清空资源包版本记录失败：{name}");
        progress?.Report(0);
        return await Task.Run(
            () =>
            {
                var deleted = 0;
                var lastReportTick = System.Diagnostics.Stopwatch.GetTimestamp();
                for (var i = 0; i < paths.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (File.Exists(paths[i]))
                    {
                        File.Delete(paths[i]);
                        deleted++;
                    }
                    if (
                        progress is not null
                        && System.Diagnostics.Stopwatch.GetElapsedTime(lastReportTick).TotalMilliseconds >= 50
                    )
                    {
                        lastReportTick = System.Diagnostics.Stopwatch.GetTimestamp();
                        progress.Report((i + 1) * 100d / paths.Length);
                    }
                }
                progress?.Report(100);
                return deleted;
            },
            token
        );
    }

    public async Task<ObservableCollection<BunleResourceSize>> GetBunlesAsync()
    {
        var result = new ObservableCollection<BunleResourceSize>();
        var source = await ReadConfigAsync();
        foreach (var (name, _) in source.Bundles)
        {
            var bundle = SelectBundle(source.Bundles, source.ResourcePacks, name);
            var packNames = bundle.ResourcePacks.Distinct(StringComparer.Ordinal).ToArray();
            // 战双只有 default 包，不保证存在 common 或第二个资源包。
            var displayPack = packNames.FirstOrDefault(pack =>
                string.Equals(pack, name, StringComparison.OrdinalIgnoreCase)) ?? packNames[^1];
            var installedVersion = packNames.Length == 1 && !SupportsPackageType
                ? (await ReadVersionsAsync(packNames))[displayPack]
                : await LocalConfig.GetConfigAsync(
                    GameLocalSettingName.GetBunlePackVersionKey(displayPack)
                );
            result.Add(
                new BunleResourceSize(packNames.Sum(pack => source.ResourcePacks[pack].Size))
                {
                    BunleName = name,
                    GPUS = [.. bundle.Config.RecommendGpu],
                    ResourceCommand = displayPack,
                    Version = source.ResourcePacks[displayPack].Version,
                    Install = !string.IsNullOrWhiteSpace(installedVersion),
                }
            );
        }
        return result;
    }

    public async Task<GameResourceParameter> GetLocalGameReosurceParamter(CancellationToken token = default)
    {
        return new GameResourceParameter
        {
            BundleName = await LocalConfig.GetConfigAsync(GameLocalSettingName.BunleName, token)
        };
    }

    private string ResolveApplyMethod(GameLauncherBunleSource source, GameLauncherBundle bundle)
    {
        if (!string.IsNullOrWhiteSpace(ApplyMethod))
            return ApplyMethod;
        var method = bundle.Config?.Experiment?.Apply?.ApplyMethodFeature;
        if (string.IsNullOrWhiteSpace(method))
            method = source.Config.Experiment?.Apply?.ApplyMethodFeature;
        return string.IsNullOrWhiteSpace(method) ? "default" : method;
    }

    private static bool MatchesTargets(
        Dictionary<string, BundleResourcePack> packs,
        GameLauncherBundle bundle,
        IReadOnlyDictionary<string, string> targets
    ) =>
        bundle.ResourcePacks.Distinct(StringComparer.Ordinal).Count() == targets.Count
        && bundle.ResourcePacks.All(name =>
            targets.TryGetValue(name, out var version)
            && packs.TryGetValue(name, out var pack)
            && pack.Version == version
        );

    private static bool SameTargets(
        Dictionary<string, BundleResourcePack> packs,
        GameLauncherBundle bundle,
        Dictionary<string, BundleResourcePack> otherPacks,
        GameLauncherBundle otherBundle
    ) =>
        MatchesTargets(
            otherPacks,
            otherBundle,
            bundle
                .ResourcePacks.Distinct(StringComparer.Ordinal)
                .ToDictionary(name => name, name => packs[name].Version)
        );

    private sealed record Selection(
        BundleResourcePack Pack,
        BundlePatchConfig? Patch,
        GameResourcePackInfo Info
    );

    private static List<Selection> Describe(
        Dictionary<string, BundleResourcePack> packs,
        GameLauncherBundle bundle,
        Dictionary<string, string> versions,
        bool update,
        bool verify,
        string apply
    )
    {
        var result = new List<Selection>();
        foreach (var name in bundle.ResourcePacks.Distinct(StringComparer.Ordinal))
        {
            var pack = packs[name];
            var local = versions[name];
            var availability =
                update && !string.IsNullOrEmpty(local) && CompareVersion(local, pack.Version) >= 0
                    ? GameResourceAvailability.AlreadyCurrent
                    : GameResourceAvailability.Ready;
            var patch = !verify ? pack.ZipConfig : null;
            var kind = patch is null ? GameResourcePackKind.Origin : GameResourcePackKind.Zip;
            if (
                update
                && availability == GameResourceAvailability.Ready
                && !string.IsNullOrEmpty(local)
            )
            {
                var matchedPatch = (pack.PatchConfig ?? []).FirstOrDefault(x =>
                    CompareVersion(x.Version, local) == 0
                );
                if (matchedPatch is not null)
                {
                    patch = matchedPatch;
                    kind = GameResourcePackKind.Patch;
                }
            }
            if (
                pack.UnCompressSize < 0
                || (patch is not null && (patch.Size < 0 || patch.UnCompressSize < 0))
            )
                throw new InvalidDataException($"资源包大小无效：{name}");
            long download = patch?.Size ?? pack.Size;
            // zipConfig.UnCompressSize 仅表示压缩包分片解压后的体积，不含未打包的散文件；
            // 未提供 RequiredDiskSpace 时，全量安装峰值空间需覆盖完整游戏体积与压缩包暂存开销。
            long workspace =
                patch?.Ext?.RequiredDiskSpace
                ?? (
                    kind == GameResourcePackKind.Zip && patch is not null
                        ? checked(pack.UnCompressSize + Math.Min(patch.Size, patch.UnCompressSize))
                        : patch?.UnCompressSize ?? pack.UnCompressSize
                );
            long delta = patch?.Ext?.DeltaSize ?? 0;
            long maxFile = patch?.Ext?.MaxFileSize ?? 0;
            if (kind == GameResourcePackKind.Patch)
            {
                var evaluation = patch?.Ext?.ApplyEvaluations?.FirstOrDefault(x => x.Name == apply);
                if (evaluation is not null)
                {
                    download = evaluation.Size;
                    workspace = evaluation.RequiredDiskSpace;
                    delta = evaluation.DeltaSize;
                    maxFile = evaluation.MaxFileSize;
                }
            }
            if (download < 0 || workspace < 0 || pack.UnCompressSize < 0)
                throw new InvalidDataException($"资源包大小无效：{name}");
            result.Add(
                new Selection(
                    pack,
                    patch,
                    new GameResourcePackInfo
                    {
                        Name = name,
                        LocalVersion = local,
                        TargetVersion = pack.Version,
                        Kind = kind,
                        Availability = availability,
                        DownloadSize =
                            availability == GameResourceAvailability.Ready ? download : 0,
                        TargetSize = pack.UnCompressSize,
                        RequiredSpace = workspace,
                        DeltaSize = delta,
                        MaxFileSize = maxFile,
                    }
                )
            );
        }
        return result;
    }

    private static GameResourceSize Summarize(List<Selection> selections, string apply)
    {
        var availability =
            selections.Any(x => x.Info.Availability == GameResourceAvailability.MissingPatch)
                ? GameResourceAvailability.MissingPatch
            : selections.All(x => x.Info.Availability == GameResourceAvailability.AlreadyCurrent)
                ? GameResourceAvailability.AlreadyCurrent
            : GameResourceAvailability.Ready;
        var active = selections
            .Where(x => x.Info.Availability == GameResourceAvailability.Ready)
            .ToList();
        long download =
            availability == GameResourceAvailability.Ready
                ? active.Sum(x => x.Info.DownloadSize)
                : 0;
        long extra = 0,
            cumulativeDelta = 0,
            groupPeak = 0;
        foreach (var selection in active)
        {
            if (apply == "group" && selection.Info.Kind == GameResourcePackKind.Patch)
            {
                groupPeak = Math.Max(
                    groupPeak,
                    checked(cumulativeDelta + selection.Info.RequiredSpace)
                );
                cumulativeDelta = checked(cumulativeDelta + selection.Info.DeltaSize);
            }
            else
                extra = checked(extra + selection.Info.RequiredSpace);
        }
        return new GameResourceSize
        {
            Availability = availability,
            DownloadSize = download,
            TargetSize = selections.Sum(x => x.Info.TargetSize),
            RequiredSpace =
                availability == GameResourceAvailability.Ready
                    // RequiredDiskSpace/UnCompressSize 已经是库洛接口给出的所需磁盘容量；
                    // DownloadSize 仅用于展示和下载进度，不能在这里再次累加。
                    ? checked(extra + groupPeak)
                    : 0,
        };
    }

    private async Task<PatchIndexGameResource> ReadIndexAsync(
        IList<string> urls,
        string expectedHash,
        CancellationToken token
    )
    {
        Exception? last = null;
        foreach (var url in urls)
        {
            try
            {
                using var response = await _getClient().GetAsync(url, token);
                response.EnsureSuccessStatusCode();
                var bytes = await ReadJsonBytesAsync(response.Content, token);
                if (
                    !string.IsNullOrWhiteSpace(expectedHash)
                    && !Convert
                        .ToHexString(MD5.HashData(bytes))
                        .Equals(expectedHash, StringComparison.OrdinalIgnoreCase)
                )
                    throw new InvalidDataException($"资源索引 Hash 不匹配：{url}");
                var index =
                    JsonSerializer.Deserialize(
                        bytes,
                        PathIndexGameResourceContext.Default.PatchIndexGameResource
                    ) ?? throw new JsonException($"资源索引为空：{url}");
                if (index.Resource is null && index.GroupResource is null)
                    throw new InvalidDataException($"资源索引缺少文件列表：{url}");
                return index;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException ex)
            {
                last = ex;
            }
            catch (Exception ex)
                when (ex
                        is HttpRequestException
                            or IOException
                            or InvalidDataException
                            or JsonException
                )
            {
                last = ex;
            }
        }
        throw new IOException("所有 CDN 的分包索引请求均失败。", last);
    }

    private sealed class MapFileContext(
        Selection selection,
        string[] orderedCdnUrls
    )
    {
        public Selection Selection { get; } = selection;
        public string[] OrderedCdnUrls { get; } = orderedCdnUrls;
        public string CachePrefix { get; } = JoinRelative(selection.Info.Name, selection.Info.TargetVersion);
        public Dictionary<string, string[]> PrefixCache { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> StringPool { get; } = new(StringComparer.Ordinal);

        public string[] GetPrefixes(string remote)
        {
            if (PrefixCache.TryGetValue(remote, out var cached))
                return cached;
            var list = new List<string>(OrderedCdnUrls.Length);
            foreach (var cdnUrl in OrderedCdnUrls)
            {
                var prefix = JoinUrl(cdnUrl, remote).TrimEnd('/');
                if (!list.Contains(prefix, StringComparer.Ordinal))
                    list.Add(prefix);
            }
            var prefixes = list.ToArray();
            if (prefixes.Length == 0)
                throw new InvalidDataException("分包配置没有可用 CDN。");
            PrefixCache[remote] = prefixes;
            return prefixes;
        }

        public string Pool(string value)
        {
            if (StringPool.TryGetValue(value, out var pooled))
                return pooled;
            StringPool[value] = value;
            return value;
        }
    }

    private static void MapIndex(
        GameVersionInfo result,
        PatchIndexGameResource index,
        Selection selection,
        List<BundleCdnSource> cdns,
        string apply,
        bool verification
    )
    {
        var orderedCdns = OrderCdns(cdns).Select(c => c.Url).ToArray();
        if (orderedCdns.Length == 0)
            throw new InvalidDataException("分包配置没有可用 CDN。");
        var context = new MapFileContext(selection, orderedCdns);

        var useGroup =
            !verification
            && apply == "group"
            && index.ApplyTypes?.Contains("group") == true
            && index.GroupResource is not null;

        Dictionary<string, ZipFileInfo>? zipLookup = null;
        if (index.ZipFileInfos is { Count: > 0 } zipInfos)
        {
            zipLookup = new(zipInfos.Count, StringComparer.Ordinal);
            foreach (var item in zipInfos)
                zipLookup.TryAdd(item.Dest, item);
        }
        Dictionary<string, PatchInfo>? patchLookup = null;
        if (index.PatchInfos is { Count: > 0 } patchInfos)
        {
            patchLookup = new(patchInfos.Count, StringComparer.Ordinal);
            foreach (var item in patchInfos)
                patchLookup.TryAdd(item.Dest, item);
        }
        Dictionary<string, GroupFileInfo>? groupLookup = null;
        if (index.GroupInfos is { Count: > 0 } groupInfos)
        {
            groupLookup = new(groupInfos.Count, StringComparer.Ordinal);
            foreach (var item in groupInfos)
                groupLookup.TryAdd(item.Dest, item);
        }

        IEnumerable<(IndexResource File, bool Selected)> files;
        if (!useGroup && index.GroupResource is null or { Count: 0 })
        {
            files = EnumerateDistinctResources(index.Resource);
        }
        else
        {
            files = (index.Resource ?? [])
                .Select(f => (File: f, Selected: !useGroup))
                .Concat((index.GroupResource ?? []).Select(f => (File: f, Selected: useGroup)))
                .GroupBy(x => x.File.Dest, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                    g.FirstOrDefault(x => x.Selected).File is not null
                        ? g.First(x => x.Selected)
                        : g.First()
                );
        }

        foreach (var (file, selected) in files)
        {
            ZipFileInfo? zip = null;
            zipLookup?.TryGetValue(file.Dest, out zip);
            PatchInfo? patch = null;
            patchLookup?.TryGetValue(file.Dest, out patch);
            GroupFileInfo? group = null;
            groupLookup?.TryGetValue(file.Dest, out group);
            if (verification && !selected)
                continue;
            var mapped = MapFile(file, context, false);
            mapped.IsSelected = selected;
            if (zip is null && patch is null && group is null)
            {
                if (
                    file.Dest.EndsWith(".krzip", StringComparison.OrdinalIgnoreCase)
                    || file.Dest.EndsWith(".krdiff", StringComparison.OrdinalIgnoreCase)
                    || file.Dest.EndsWith(".krpdiff", StringComparison.OrdinalIgnoreCase)
                )
                    throw new InvalidDataException(
                        $"下载载体缺少 Entries/SrcFiles/DstFiles 描述：{file.Dest}"
                    );
                result.DefaultResource.Add(mapped);
                continue;
            }
            if (verification)
            {
                foreach (var entry in group?.DstFiles ?? zip?.Entries ?? patch?.Entries ?? [])
                    result.DefaultResource.Add(MapFile(entry, context, true));
                continue;
            }
            var task = new PatchGameFileInfo
            {
                ResourcePackName = mapped.ResourcePackName,
                Dest = mapped.Dest,
                FromFolder = mapped.FromFolder,
                Size = mapped.Size,
                Hash = mapped.Hash,
                Chunks = mapped.Chunks,
                Start = mapped.Start,
                End = mapped.End,
                IsSelected = selected,
                IsGroup = group is not null,
                Entries = (zip?.Entries ?? patch?.Entries ?? [])
                    .Select(x => MapFile(x, context, true))
                    .ToList(),
                SrcFiles = (group?.SrcFiles ?? [])
                    .Select(x => MapFile(x, context, true))
                    .ToList(),
                DstFiles = (group?.DstFiles ?? [])
                    .Select(x => MapFile(x, context, true))
                    .ToList(),
            };
            task.CopyLocationFrom(mapped);
            if (zip is not null)
                result.ZipResources.Add(task);
            else
                result.PatchResources.Add(task);
        }
        if (!verification)
            foreach (var file in index.DeleteFiles ?? [])
            {
                ValidateRelativePath(file, false);
                result.DeleteFiles.Add(file);
            }
    }

    private static IEnumerable<(IndexResource File, bool Selected)> EnumerateDistinctResources(
        IList<IndexResource>? resources
    )
    {
        if (resources is null || resources.Count == 0)
            yield break;
        var seen = new HashSet<string>(resources.Count, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < resources.Count; i++)
        {
            var file = resources[i];
            if (seen.Add(file.Dest))
                yield return (file, true);
        }
    }

    private static GameFileInfo MapFile(
        IndexResource file,
        MapFileContext context,
        bool origin
    )
    {
        ValidateRelativePath(file.Dest, false);
        var selection = context.Selection;
        var folder = origin
            ? selection.Pack.Folder
            : selection.Patch?.Folder ?? selection.Pack.Folder;
        ValidateRelativePath(folder, true);
        var baseUrl = origin
            ? selection.Pack.BaseUrl
            : selection.Patch?.BaseUrl ?? selection.Pack.BaseUrl;
        var fromFolder = file.FromFolder is null ? null : context.Pool(file.FromFolder);
        var remote = fromFolder ?? JoinUrl(baseUrl, folder);
        var prefixes = context.GetPrefixes(remote);
        var chunks =
            file.ChunkInfos is { Count: > 0 } chunkInfos
                ? chunkInfos
                    .Select(x => new GameFileChunkInfo
                    {
                        Start = x.Start,
                        End = x.End,
                        Hash = x.Md5,
                    })
                    .ToArray()
                : Array.Empty<GameFileChunkInfo>();
        var result = new GameFileInfo
        {
            ResourcePackName = selection.Info.Name,
            Dest = file.Dest,
            FromFolder = fromFolder,
            Size = file.Size,
            Hash = file.Md5 ?? "",
            Start = file.Start,
            End = file.End,
            Chunks = chunks,
        };
        result.SetLazyLocation(new LazyUrlCandidateList(prefixes, file.Dest), context.CachePrefix);
        return result;
    }

    private static IEnumerable<BundleCdnSource> OrderCdns(IEnumerable<BundleCdnSource> cdns) =>
        cdns.Where(x => !string.IsNullOrWhiteSpace(x.Url))
            .OrderBy(x => x.P == 0 ? int.MaxValue : x.P);

    private static string JoinRelative(params string[] parts) =>
        string.Join(
            '/',
            parts.Where(x => !string.IsNullOrEmpty(x)).Select(x => x.Replace('\\', '/').Trim('/'))
        );

    private static string JoinUrl(string root, string relative) =>
        Uri.TryCreate(relative, UriKind.Absolute, out var absolute)
        && absolute.Scheme is "https" or "http"
            ? absolute.AbsoluteUri
            : root.TrimEnd('/')
                + (string.IsNullOrEmpty(relative) ? "" : "/" + relative.TrimStart('/'));

    private static void ValidateRelativePath(string path, bool allowEmpty)
    {
        if (allowEmpty && string.IsNullOrEmpty(path))
            return;
        if (
            string.IsNullOrWhiteSpace(path)
            || Path.IsPathRooted(path)
            || path.Contains(':')
            || path.Replace('\\', '/').Split('/').Any(x => x == ".." || x == ".")
        )
            throw new InvalidDataException($"资源相对路径无效：{path}");
    }

    private static int CompareVersion(string left, string right)
    {
        if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
        {
            if (!string.IsNullOrEmpty(left))
                return 1;
            if (!string.IsNullOrEmpty(right))
                return -1;
            return 0;
        }
        var a = left.Split('.');
        var b = right.Split('.');
        var common = Math.Min(a.Length, b.Length);
        for (int i = 0; i < common; i++)
        {
            var av = int.Parse(a[i]);
            var bv = int.Parse(b[i]);
            if (av != bv)
                return av.CompareTo(bv);
        }
        return a.Length.CompareTo(b.Length);
    }
}
