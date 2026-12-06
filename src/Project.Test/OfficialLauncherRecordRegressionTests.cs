using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Waves.Core.Contracts;
using Waves.Core.GameContext.ContextsV2.Waves;
using Waves.Core.GameContext;
using Waves.Core.Models.Enums;
using Waves.Core.Models.CoreApi;
using Waves.Core.Models;
using Waves.Core.Models.OfficialLauncher;
using Waves.Core.Models.Options;
using Waves.Core.Services;
using Waves.Settings;

namespace Project.Test;

[TestClass]
public class OfficialLauncherRecordRegressionTests
{
    private string _root = null!;
    private LoggerService _logger = null!;
    private OfficialLauncherRecordService _service = null!;
    private ServiceProvider _provider = null!;

    [TestInitialize]
    public void Setup()
    {
        _root = Directory.CreateTempSubdirectory("haiyu-record-regression-").FullName;
        _logger = new LoggerService();
        _logger.InitLogger(Path.Combine(_root, "review.log"), Serilog.RollingInterval.Infinite);
        _provider = new ServiceCollection().BuildServiceProvider();
        _service = new OfficialLauncherRecordService(_logger, new AppSettings(), _provider);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _provider.Dispose();
        (_logger.ILogger as IDisposable)?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private string NewDirectory()
    {
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static OfficialInstallRecord Record(bool multiple = false) => new("fixture-app", "HD", [new("common", "new"), new("hd", "new")])
    {
        AdditionalBundles = multiple ? [new("UHD", [new("common", "new"), new("uhd", "old-quality")])] : [],
    };

    [TestMethod]
    public async Task FailedReplacementPreservesOriginalBytesAndSharedPackVersions()
    {
        var dir = NewDirectory();
        var config = Path.Combine(dir, OfficialLauncherRecordService.InstalledConfigFileName);
        var original = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("""{"appId":"fixture-app","version":"old","bundles":{}}""")).ToArray();
        await File.WriteAllBytesAsync(config, original);
        var packs = Path.Combine(dir, OfficialLauncherRecordService.PackVersionDirName);
        Directory.CreateDirectory(packs);
        var common = Path.Combine(packs, "common.json");
        const string old = """{"packName":"common","version":"old"}""";
        await File.WriteAllTextAsync(common, old);
        var blocked = Path.Combine(packs, "uhd.json");
        await File.WriteAllTextAsync(blocked, "{}");
        File.SetAttributes(blocked, FileAttributes.ReadOnly);
        try
        {
            var result = await _service.WriteInstallRecordAsync(dir, Record(true));
            Assert.IsTrue(result.HasFailed);
            CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(config));
            Assert.AreEqual(old, await File.ReadAllTextAsync(common));
            Assert.IsFalse(File.Exists(Path.Combine(packs, "hd.json")));
            Assert.AreEqual(0, Directory.GetFiles(dir, "*.tmp", SearchOption.AllDirectories).Length);
        }
        finally { File.SetAttributes(blocked, FileAttributes.Normal); }
    }

    [TestMethod]
    [DataRow("{invalid metadata")]
    [DataRow("null")]
    [DataRow("{\"bundles\":null}")]
    public async Task InvalidExistingMetadataIsPreserved(string existing)
    {
        var dir = NewDirectory();
        var path = Path.Combine(dir, OfficialLauncherRecordService.InstalledConfigFileName);
        await File.WriteAllTextAsync(path, existing);
        var result = await _service.WriteInstallRecordAsync(dir, Record());
        Assert.IsTrue(result.HasFailed);
        Assert.AreEqual(existing, await File.ReadAllTextAsync(path));
        Assert.AreEqual(0, Directory.GetFiles(dir, "*.tmp", SearchOption.AllDirectories).Length);
    }

    [TestMethod]
    public async Task RemainingPackRecordsAreDiscoveredAndRemovedWithoutDeletingOtherFiles()
    {
        var dir = NewDirectory();
        var packs = Path.Combine(dir, OfficialLauncherRecordService.PackVersionDirName);
        Directory.CreateDirectory(packs);
        await File.WriteAllTextAsync(Path.Combine(packs, "common.json"), "{}");
        await File.WriteAllTextAsync(Path.Combine(packs, "keep.txt"), "fixture");
        Assert.IsTrue(await _service.HasAnyRecordAsync(dir));
        var result = await _service.RemoveRecordsAsync(dir);
        Assert.IsFalse(result.HasFailed);
        Assert.IsTrue(File.Exists(Path.Combine(packs, "keep.txt")));
        Assert.IsFalse(await _service.HasAnyRecordAsync(dir));
    }

    [TestMethod]
    public async Task CancellationBeforeStagingDoesNotChangeExistingFiles()
    {
        var dir = NewDirectory();
        var path = Path.Combine(dir, OfficialLauncherRecordService.InstalledConfigFileName);
        const string old = """{"version":"old","bundles":{}}""";
        await File.WriteAllTextAsync(path, old);
        await Assert.ThrowsExceptionAsync<OperationCanceledException>(() =>
            _service.WriteInstallRecordAsync(dir, Record(), new CancellationToken(true)));
        Assert.AreEqual(old, await File.ReadAllTextAsync(path));
        Assert.AreEqual(0, Directory.GetFiles(dir, "*.tmp", SearchOption.AllDirectories).Length);
    }

    [TestMethod]
    [DataRow("../outside")]
    [DataRow("..\\outside")]
    [DataRow("C:\\outside")]
    public async Task InvalidPackNameIsRejectedBeforeWriting(string name)
    {
        var dir = NewDirectory();
        var result = await _service.WriteInstallRecordAsync(dir, new("fixture-app", "HD", [new(name, "new")]));
        Assert.IsTrue(result.HasFailed);
        Assert.AreEqual(0, Directory.GetFileSystemEntries(dir).Length);
    }

    [TestMethod]
    public async Task ConflictingSharedPackVersionsAreRejectedBeforeWriting()
    {
        var dir = NewDirectory();
        var record = Record() with { AdditionalBundles = [new("UHD", [new("common", "different")])] };
        var result = await _service.WriteInstallRecordAsync(dir, record);
        Assert.IsTrue(result.HasFailed);
        Assert.AreEqual(0, Directory.GetFileSystemEntries(dir).Length);
    }

    [TestMethod]
    public async Task ResourceIndexUsesCurrentOfficialVersionsForStaleInstalledBundles()
    {
        var provider = DispatchProxy.Create<IGameResourceProvider, ManifestProvider>();
        var fixture = (ManifestProvider)provider;
        var context = new ManifestContext();
        typeof(KuroGameContextBaseV2).GetProperty(nameof(KuroGameContextBaseV2.GameResourceProvider))!.SetValue(context, provider);
        var settings = new AppSettings();
        var key = await settings.GetWavesAutoOpenContextAsync() ?? nameof(WavesMainGameContextV2);
        if (string.IsNullOrWhiteSpace(key)) key = nameof(WavesMainGameContextV2);
        using var services = new ServiceCollection().AddKeyedSingleton<IGameContextV2>(key, context).BuildServiceProvider();
        var service = new OfficialLauncherRecordService(_logger, settings, services);
        var result = await service.WriteResourceIndexAsync(NewDirectory(), Record(true));
        Assert.IsFalse(result.HasFailed);
        Assert.AreEqual(2, fixture.Requests.Count);
        Assert.AreEqual("official-HD", fixture.Requests[0].Version);
        Assert.AreEqual("official-UHD", fixture.Requests[1].Version);
        Assert.IsNull(fixture.Requests[0].Parameter.VerificationPackVersions);
        Assert.IsNull(fixture.Requests[1].Parameter.VerificationPackVersions);
    }

    [TestMethod]
    public async Task PackDirectoryJunctionIsNeverWrittenToOrDeletedThrough()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows junction test");
        var game = NewDirectory();
        var outside = NewDirectory();
        var sentinel = Path.Combine(outside, "common.json");
        await File.WriteAllTextAsync(sentinel, "outside-fixture");
        var linkedPackDirectory = Path.Combine(game, OfficialLauncherRecordService.PackVersionDirName);
        Directory.CreateDirectory(Path.GetDirectoryName(linkedPackDirectory)!);
        using (var process = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            ArgumentList = { "/c", "mklink", "/J", linkedPackDirectory, outside },
        })!)
        {
            await process.WaitForExitAsync();
            _ = await process.StandardOutput.ReadToEndAsync();
            Assert.AreEqual(0, process.ExitCode, await process.StandardError.ReadToEndAsync());
        }
        try
        {
            var write = await _service.WriteInstallRecordAsync(game, Record());
            Assert.IsTrue(write.HasFailed);
            Assert.IsFalse(File.Exists(Path.Combine(game, OfficialLauncherRecordService.InstalledConfigFileName)));
            Assert.AreEqual("outside-fixture", await File.ReadAllTextAsync(sentinel));
            var remove = await _service.RemoveRecordsAsync(game);
            Assert.IsTrue(remove.HasFailed);
            Assert.AreEqual("outside-fixture", await File.ReadAllTextAsync(sentinel));
        }
        finally { Directory.Delete(linkedPackDirectory); }
    }

    [TestMethod]
    public async Task CorruptExistingConfigIsStillReportedAsPresent()
    {
        var directory = NewDirectory();
        await File.WriteAllTextAsync(Path.Combine(directory, "Wuthering Waves.exe"), "fixture");
        var gameFolderConfig = Path.Combine(directory, "local-settings.json");
        var localConfig = new GameLocalConfig(gameFolderConfig);
        await localConfig.SaveConfigAsync(GameLocalSettingName.GameLauncherBassFolder, directory);
        var context = new ManifestContext();
        typeof(KuroGameContextBaseV2).GetProperty(nameof(KuroGameContextBaseV2.GameLocalConfig))!.SetValue(context, localConfig);
        typeof(KuroGameContextBaseV2).GetProperty(nameof(KuroGameContextBaseV2.Config))!.SetValue(context, new KuroGameApiConfig { GameExeName = "Wuthering Waves.exe" });
        var settings = new AppSettings();
        var key = await settings.GetWavesAutoOpenContextAsync() ?? nameof(WavesMainGameContextV2);
        if (string.IsNullOrWhiteSpace(key)) key = nameof(WavesMainGameContextV2);
        using var services = new ServiceCollection().AddKeyedSingleton<IGameContextV2>(key, context).BuildServiceProvider();
        var service = new OfficialLauncherRecordService(_logger, settings, services);
        var metadata = Path.Combine(directory, OfficialLauncherRecordService.InstalledConfigFileName);
        await File.WriteAllTextAsync(metadata, "{corrupt metadata");
        var result = await service.LocateGameFolderAsync();
        Assert.AreEqual(OfficialRecordLocateState.Ready, result.State);
        Assert.IsTrue(result.HasExistingRecord);
        Assert.AreEqual(0, result.ExistingBundles.Count);
    }

    [TestMethod]
    public async Task ResourceIndexFailureDoesNotPreventInstallRecordCommit()
    {
        using var services = CreateManifestService(out var service, out var fixture);
        fixture.Error = new IOException("fixture manifest failure");
        var dir = NewDirectory();
        var install = await service.WriteInstallRecordAsync(dir, Record(true));
        Assert.IsFalse(install.HasFailed);
        Assert.AreEqual(4, install.WrittenCount);
        var index = await service.WriteResourceIndexAsync(dir, Record(true));
        Assert.IsTrue(index.HasFailed);
        Assert.IsTrue(File.Exists(Path.Combine(dir, OfficialLauncherRecordService.InstalledConfigFileName)));
        Assert.IsTrue(File.Exists(Path.Combine(dir, OfficialLauncherRecordService.PackVersionDirName, "common.json")));
        Assert.IsTrue(File.Exists(Path.Combine(dir, OfficialLauncherRecordService.PackVersionDirName, "hd.json")));
        Assert.IsTrue(File.Exists(Path.Combine(dir, OfficialLauncherRecordService.PackVersionDirName, "uhd.json")));
        Assert.IsFalse(File.Exists(Path.Combine(dir, OfficialLauncherRecordService.LocalIndexFileName)));
    }

    [TestMethod]
    public async Task ResourceIndexReplacementFailureKeepsCompletedInstallRecords()
    {
        using var services = CreateManifestService(out var service, out _);
        var dir = NewDirectory();
        var install = await service.WriteInstallRecordAsync(dir, Record(true));
        Assert.IsFalse(install.HasFailed);
        var index = Path.Combine(dir, OfficialLauncherRecordService.LocalIndexFileName);
        await File.WriteAllTextAsync(index, "original-index");
        using (var lockedIndex = new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var result = await service.WriteResourceIndexAsync(dir, Record(true));
            Assert.IsTrue(result.HasFailed);
        }
        Assert.AreEqual("original-index", await File.ReadAllTextAsync(index));
        Assert.IsTrue(File.Exists(Path.Combine(dir, OfficialLauncherRecordService.InstalledConfigFileName)));
        Assert.IsTrue(File.Exists(Path.Combine(dir, OfficialLauncherRecordService.PackVersionDirName, "common.json")));
    }

    [TestMethod]
    public async Task EmptyResourceIndexIsRejectedWithoutWriting()
    {
        using var services = CreateManifestService(out var service, out var fixture);
        fixture.Empty = true;
        var dir = NewDirectory();
        var result = await service.WriteResourceIndexAsync(dir, Record());
        Assert.IsTrue(result.HasFailed);
        Assert.IsFalse(File.Exists(Path.Combine(dir, OfficialLauncherRecordService.LocalIndexFileName)));
        Assert.AreEqual(0, Directory.GetFiles(dir, "*.tmp", SearchOption.AllDirectories).Length);
    }

    private ServiceProvider CreateManifestService(out OfficialLauncherRecordService service, out ManifestProvider fixture)
    {
        var provider = DispatchProxy.Create<IGameResourceProvider, ManifestProvider>();
        fixture = (ManifestProvider)provider;
        var context = new ManifestContext();
        typeof(KuroGameContextBaseV2).GetProperty(nameof(KuroGameContextBaseV2.GameResourceProvider))!.SetValue(context, provider);
        var settings = new AppSettings();
        var key = settings.GetWavesAutoOpenContextAsync().GetAwaiter().GetResult();
        if (string.IsNullOrWhiteSpace(key)) key = nameof(WavesMainGameContextV2);
        var services = new ServiceCollection().AddKeyedSingleton<IGameContextV2>(key, context).BuildServiceProvider();
        service = new OfficialLauncherRecordService(_logger, settings, services);
        return services;
    }

    private sealed class ManifestContext : KuroGameContextBaseV2
    {
        public ManifestContext() : base(new(), "fixture", "fixture", null!, null!) { }
        public override bool IsBunle => true;
        public override bool SupportsPackageType => false;
        public override string GameContextNameKey => "fixture";
        public override GameType GameType => GameType.Waves;
        public override Type ContextType => typeof(ManifestContext);
    }

    public class ManifestProvider : DispatchProxy
    {
        public List<(string Version, GameResourceParameter Parameter)> Requests { get; } = [];
        public Exception? Error { get; set; }
        public bool Empty { get; set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name == "GetResourceSummaryAsync")
            {
                var summaryParameter = (GameResourceParameter)args![0]!;
                return Task.FromResult(new GameResourceSummary
                {
                    BundleName = summaryParameter.BundleName,
                    OfficialVersion = "official-" + summaryParameter.BundleName,
                });
            }
            if (method?.Name != "GetVerificationResourceAsync") throw new NotSupportedException(method?.Name);
            if (Error is not null) return Task.FromException<GameVersionInfo>(Error);
            var parameter = (GameResourceParameter)args![1]!;
            Requests.Add(((string)args[0]!, parameter));
            return Task.FromResult(new GameVersionInfo
            {
                DefaultResource = Empty ? [] : [new() { Dest = parameter.BundleName + "/fixture.bin", Hash = "fixture", Size = 1 }],
            });
        }
    }
}
