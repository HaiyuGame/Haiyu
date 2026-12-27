using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Waves.Core.Common;
using Waves.Core.Contracts;
using Waves.Core.GameContext;
using Waves.Core.GameContext.KruoGameContextBaseV2.Common;
using Waves.Core.Models;
using Waves.Core.Models.CoreApi;
using Waves.Core.Models.Enums;
using Waves.Core.Models.Options;
using Waves.Core.Services;
using Waves.Core.Services.GameResourceProvider;

namespace Project.Test;

[TestClass]
public sealed partial class ResourceExecutionTests
{
    [DataTestMethod]
    [DataRow("stale-summary", "1")]
    [DataRow("2", "2")] // Material-only update: the main version does not change.
    public async Task SharedInstallCommitsMainCommonAndMaterialVersionsTogether(string summaryVersion, string commonVersion)
    {
        await using var fixture = await Fixture.Create();
        await fixture.Context.GameLocalConfig.SaveConfigsAsync(new Dictionary<string, string>
        {
            // The summary version is deliberately stale: the merged plan records each pack's source.
            [GameLocalSettingName.LocalGameVersion] = summaryVersion,
            [GameLocalSettingName.BunlePackVersion_Common] = commonVersion,
            [GameLocalSettingName.BunlePackVersion_UHD] = "6",
            [GameLocalSettingName.BunlePackVersion_HD] = "keep-HD",
            [GameLocalSettingName.LocalGameUpdateing] = "True"
        });
        var cached = Path.Combine(fixture.Cache, "resources", "game.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
        await File.WriteAllBytesAsync(cached, Handler.Payload);
        var plan = new GameVersionInfo
        {
            ResourceVersion = "2", BundleName = "UHD", OldGameVersion = commonVersion, NewGameVersion = "2",
            ResourcePacks =
            [
                new() { Name = "Common", LocalVersion = commonVersion, TargetVersion = "2" },
                new() { Name = "UHD", LocalVersion = "6", TargetVersion = "8" }
            ],
            DefaultResource = [new() { Dest = "game.bin", Size = Handler.Payload.Length,
                Hash = Convert.ToHexString(MD5.HashData(Handler.Payload)) }]
        };
        // Both protocols feed this same installer with their normalized manifests.
        await fixture.Context.StartInstallGameResource(plan, new() { DownloadFolder = fixture.Cache });
        await fixture.AssertProgressTerminated();
        Assert.IsTrue(await fixture.VersionIs("2"));
        Assert.AreEqual("2", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.BunlePackVersion_Common));
        Assert.AreEqual("8", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.BunlePackVersion_UHD));
        Assert.AreEqual("keep-HD", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.BunlePackVersion_HD));
        Assert.AreEqual("UHD", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.BunleName));
        Assert.AreEqual("False", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.LocalGameUpdateing));
        Assert.AreEqual(Path.Combine(fixture.Game, "game.bin"), await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameLauncherBassProgram));
    }

    [TestMethod]
    public async Task ConfigCommitFailureThrowsAndPreservesAllRecordedVersions()
    {
        await using var fixture = await Fixture.Create();
        await fixture.Context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.BunlePackVersion_UHD, "old-material");
        var plan = new GameVersionInfo
        {
            ResourceVersion = "2", BundleName = "UHD", NewGameVersion = "2",
            ResourcePacks = [new() { Name = "Common", TargetVersion = "2" }, new() { Name = "UHD", TargetVersion = "8" }]
        };
        var writer = new WriteGameResourceConfig(fixture.Context.GameLocalConfig, "2", fixture.Context.Config, fixture.Context.Logger);
        // Windows denies the atomic replacement while the destination lacks delete sharing.
        using (var locked = new FileStream(fixture.Context.GameLocalConfig.SettingPath,
            FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await Assert.ThrowsExceptionAsync<IOException>(() => writer.WriteDownloadAndUpDateResultAsync(new(), plan: plan));
        }
        var persisted = new GameLocalConfig(fixture.Context.GameLocalConfig.SettingPath);
        Assert.AreEqual("1", await persisted.GetConfigAsync(GameLocalSettingName.LocalGameVersion));
        Assert.AreEqual("old-material", await persisted.GetConfigAsync(GameLocalSettingName.BunlePackVersion_UHD));
        Assert.IsNull(await persisted.GetConfigAsync(GameLocalSettingName.BunlePackVersion_Common));
    }

    [TestMethod]
    public async Task MissingMaterialTargetRejectsEntireConfigCommit()
    {
        await using var fixture = await Fixture.Create();
        var writer = new WriteGameResourceConfig(fixture.Context.GameLocalConfig, "2", fixture.Context.Config, fixture.Context.Logger);
        var plan = new GameVersionInfo
        {
            ResourceVersion = "2", BundleName = "UHD", NewGameVersion = "2",
            ResourcePacks = [new() { Name = "Common", TargetVersion = "2" }, new() { Name = "UHD", TargetVersion = "" }]
        };
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => writer.WriteDownloadAndUpDateResultAsync(new(), plan: plan));
        Assert.IsTrue(await fixture.VersionIs("1"));
        Assert.IsNull(await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.BunlePackVersion_Common));
    }

    [TestMethod]
    public async Task SlowResourceDiscoveryPublishesRetainedPreparationBeforeDownloaderExists()
    {
        await using var fixture = await Fixture.Create();
        fixture.Handler.ManifestGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = fixture.Context.StartDownloadTaskAsync(fixture.Game);
        try
        {
            await fixture.Handler.ManifestStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await fixture.WaitUntil(() => Task.FromResult(
                fixture.Context.ProgressState.CurrentAction == GameContextActionType.Preparing));
            Assert.IsFalse(start.IsCompleted);
            Assert.IsTrue(fixture.Context.ProgressState.IsActive);
            Assert.IsNull(fixture.Context.DownloadState);
            Assert.AreEqual("正在获取资源列表…", fixture.Context.ProgressState.LastArgs.TipMessage);
            Assert.IsFalse(await fixture.Context.StartDownloadTaskAsync(fixture.Game));
            // Page replay needs no additional response from the stalled manifest request.
            await fixture.Context.ReEmitLastOutputAsync();
            Assert.AreEqual(GameContextActionType.Preparing, fixture.Context.ProgressState.CurrentAction);
        }
        finally
        {
            fixture.Handler.ManifestGate.TrySetResult();
            await start;
        }
        await fixture.AssertProgressTerminated();
    }

    [TestMethod]
    public async Task CancelledResourceDiscoveryClearsPreparationAndOperationLock()
    {
        await using var fixture = await Fixture.Create();
        fixture.Handler.ManifestGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var start = fixture.Context.StartDownloadTaskAsync(fixture.Game, token: cancellation.Token);
        try
        {
            await fixture.Handler.ManifestStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            cancellation.Cancel();
            try
            {
                Assert.IsFalse(await start.WaitAsync(TimeSpan.FromSeconds(10)));
            }
            catch (OperationCanceledException) { }
        }
        finally
        {
            fixture.Handler.ManifestGate.TrySetResult();
        }
        await fixture.AssertProgressTerminated();
    }

    [TestMethod]
    public async Task PreparingStartsNewGenerationAndRejectsOldCompletion()
    {
        var tracker = new GameProgressTracker();
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.None });
        await tracker.HandleEventAsync(new() { Generation = 2, Type = GameContextActionType.Preparing,
            IsAction = true, TipMessage = "正在获取资源列表…" });
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.None });
        Assert.IsTrue(tracker.IsActive);
        Assert.AreEqual(GameContextActionType.Preparing, tracker.CurrentAction);
        await tracker.HandleEventAsync(new() { Generation = 2, Type = GameContextActionType.None });
        Assert.IsFalse(tracker.IsActive);
    }

    [TestMethod]
    public async Task TrackerForwardsRemainingTimeAndResetsBetweenStages()
    {
        var tracker = new GameProgressTracker();
        Assert.AreEqual("----", tracker.RemainingTimeText);
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.Download, RemainingTime = TimeSpan.FromSeconds(65) });
        Assert.AreEqual("00:01:05", tracker.RemainingTimeText);
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.Verify, RemainingTime = TimeSpan.FromSeconds(10) });
        Assert.AreEqual("00:00:10", tracker.RemainingTimeText);
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.Verify, IsPause = true, RemainingTime = TimeSpan.FromSeconds(10) });
        Assert.AreEqual("----", tracker.RemainingTimeText);
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.PublishStep });
        Assert.AreEqual("----", tracker.RemainingTimeText);
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.None });
        Assert.AreEqual("----", tracker.RemainingTimeText);
    }

    [TestMethod]
    public void RemainingTimeDisplaysPlaceholderUntilEstimated()
    {
        var args = new GameContextOutputArgs();
        Assert.IsNull(args.RemainingTime);
        Assert.AreEqual("----", args.RemainingTimeText);
        args.RemainingTime = TimeSpan.FromSeconds(3661);
        Assert.AreEqual("01:01:01", args.RemainingTimeText);
        args.RemainingTime = TimeSpan.Zero;
        Assert.AreEqual("00:00:00", args.RemainingTimeText);
        args.RemainingTime = TimeSpan.FromHours(25);
        Assert.AreEqual("25:00:00", args.RemainingTimeText);
        args.RemainingTime = null;
        Assert.AreEqual("----", args.RemainingTimeText);
    }

    [TestMethod]
    public async Task CompletionResetsProgressAndRejectsLateCallbacks()
    {
        var tracker = new GameProgressTracker();
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.Verify,
            IsAction = true, TotalSize = 100, CurrentSize = 100, IsStepUpdate = true,
            AllSteps = ["校验", "保存"], StepName = "校验", TotalSteps = 2 });
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.None, Prod = true });
        await tracker.HandleEventAsync(new() { Type = GameContextActionType.TipMessage, TipMessage = "迟到提示" });
        foreach (var generation in new long[] { 0, 1 })
            await tracker.HandleEventAsync(new() { Generation = generation, Type = GameContextActionType.Verify, IsAction = true, TotalSize = 100 });
        Assert.AreEqual(GameContextActionType.None, tracker.CurrentAction);
        Assert.IsFalse(tracker.IsActive);
        Assert.AreEqual(0, tracker.AllSteps.Count);
        Assert.IsTrue(tracker.Prod);
        await tracker.HandleEventAsync(new() { Generation = 2, Type = GameContextActionType.Download, IsAction = true, TotalSize = 100 });
        Assert.IsTrue(tracker.IsActive);
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.None });
        await tracker.HandleEventAsync(new() { Generation = 1, Type = GameContextActionType.Verify });
        Assert.AreEqual(GameContextActionType.Download, tracker.CurrentAction);
        Assert.IsTrue(tracker.IsActive);
    }

    [TestMethod]
    public async Task CompletionBarrierAlsoCoversUnnumberedResetAndRepeatedPageReplay()
    {
        foreach (var generation in new long[] { 0, 5 })
        foreach (var prod in new[] { false, true })
        {
            var tracker = new GameProgressTracker();
            await tracker.HandleEventAsync(new() { Generation = generation, Type = GameContextActionType.Download, IsAction = true });
            await tracker.HandleEventAsync(new() { Generation = 0, Type = GameContextActionType.None, Prod = prod });
            // 页面重建重发最后的结束消息，仍保持屏障。
            await tracker.HandleEventAsync(tracker.LastArgs);
            foreach (var type in new[] { GameContextActionType.Download, GameContextActionType.Verify,
                GameContextActionType.ZipDecompress, GameContextActionType.Decompress,
                GameContextActionType.BottomText, GameContextActionType.PublishStep })
            {
                await tracker.HandleEventAsync(new() { Generation = generation, Type = type, IsAction = true });
                Assert.AreEqual(GameContextActionType.None, tracker.CurrentAction);
                Assert.IsFalse(tracker.IsActive);
                Assert.AreEqual(0, tracker.TotalBytes);
            }
            await tracker.HandleEventAsync(new() { Generation = generation + 1, Type = GameContextActionType.Download, IsAction = true });
            Assert.IsTrue(tracker.IsActive);
        }
    }

    [TestMethod]
    public async Task FullInstallationConsumesUnifiedZipPlanAndVerifiesExtractedFiles()
    {
        await using var fixture = await Fixture.Create();
        fixture.Handler.ZipFullInstall = true;
        Assert.IsTrue(await fixture.Context.StartDownloadTaskAsync(fixture.Game));
        await fixture.WaitUntil(() => fixture.VersionIs("2"));
        await fixture.WaitUntil(() => Task.FromResult(!fixture.Context.IsResourceOperationActive));
        CollectionAssert.AreEqual(Handler.Payload, await File.ReadAllBytesAsync(Path.Combine(fixture.Game, "game.bin")));
        await fixture.AssertProgressTerminated();
    }

    [TestMethod]
    public async Task BundleZipFullInstallUsesInstallStepsAndDownloadsDirectFilesToGameFolder()
    {
        await using var fixture = await Fixture.Create(packages: true);
        fixture.Handler.BundleZipFullInstall = true;
        await fixture.Context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.LocalGameVersion, "");
        var recordedSteps = new List<string>();
        var gate = new object();
        using var subscription = await fixture.Context.GameEventPublisher.SubscribeAsync(args =>
        {
            if (args.IsStepUpdate || args.Type == GameContextActionType.PublishStep)
            {
                lock (gate)
                {
                    if (!string.IsNullOrWhiteSpace(args.StepName))
                        recordedSteps.Add(args.StepName);
                    if (args.AllSteps is { Count: > 0 })
                        recordedSteps.AddRange(args.AllSteps);
                }
            }
            return ValueTask.CompletedTask;
        });

        Assert.IsTrue(await fixture.Context.StartDownloadTaskAsync(fixture.Game));
        await fixture.WaitUntil(() => fixture.VersionIs("2"));
        await fixture.WaitUntil(() => Task.FromResult(!fixture.Context.IsResourceOperationActive));
        await fixture.AssertProgressTerminated();

        var distinctSteps = recordedSteps.Distinct(StringComparer.Ordinal).ToList();
        foreach (var expected in new[] { "下载游戏压缩包", "下载游戏文件", "解压游戏压缩包", "重新校验文件", "写入配置文件" })
            CollectionAssert.Contains(distinctSteps, expected, $"缺少步骤：{expected}；实际：{string.Join(", ", distinctSteps)}");
        foreach (var forbidden in new[] { "下载压缩包更新文件", "下载更新文件", "移动更新文件", "删除旧文件" })
            CollectionAssert.DoesNotContain(distinctSteps, forbidden, $"不应包含更新步骤：{forbidden}；实际：{string.Join(", ", distinctSteps)}");

        CollectionAssert.AreEqual(Handler.Payload, await File.ReadAllBytesAsync(Path.Combine(fixture.Game, "game.bin")));
        CollectionAssert.AreEqual(Handler.Payload, await File.ReadAllBytesAsync(Path.Combine(fixture.Game, "direct.bin")));
        Assert.IsFalse(Directory.Exists(Path.Combine(fixture.Game, "Diff", "resources")));
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Game, "Diff", "zips", "game.krzip")));
        Assert.AreEqual("2", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.GetBunlePackVersionKey("common")));
    }

    [TestMethod]
    public async Task RepairUsesFullTargetManifest()
    {
        await using var fixture = await Fixture.Create();
        Assert.IsTrue(await fixture.Context.RepairGameAsync(isDelete: false));
        Assert.IsTrue(await fixture.VersionIs("2"));
        Assert.IsTrue(fixture.Handler.Paths.Contains("/full-index"));
        Assert.IsFalse(fixture.Handler.Paths.Contains("/patch-index"));
        await fixture.WaitUntil(() => Task.FromResult(fixture.Context.ProgressState.LastArgs.Type == GameContextActionType.None));
        Assert.IsNull(fixture.Context.DownloadState);
        Assert.IsFalse(fixture.Context.IsResourceOperationActive);
        Assert.IsFalse(fixture.Context.ProgressState.IsActive);
        Assert.AreEqual(0, fixture.Context.ProgressState.AllSteps.Count);
    }

    [TestMethod]
    public async Task RepairCanRunAgainAfterCompletion()
    {
        await using var fixture = await Fixture.Create();
        for (var i = 0; i < 2; i++)
        {
            Assert.IsTrue(await fixture.Context.RepairGameAsync(isDelete: false));
            await fixture.WaitUntil(() => Task.FromResult(fixture.Context.ProgressState.LastArgs.Type == GameContextActionType.None));
            Assert.IsFalse(fixture.Context.IsResourceOperationActive);
            Assert.IsNull(fixture.Context.DownloadState);
            Assert.IsFalse(fixture.Context.ProgressState.IsActive);
        }
    }

    [TestMethod]
    public async Task CancelledRepairClearsUpdateFlagWithoutCommittingVersion()
    {
        await using var fixture = await Fixture.Create();
        await fixture.Context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.LocalGameUpdateing, "True");
        fixture.Handler.DelayDownloads = true;
        var repair = fixture.Context.RepairGameAsync(isDelete: false);
        await fixture.Handler.DownloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(8));
        Assert.IsTrue(await fixture.Context.StopCannelTaskAsync());
        Assert.IsFalse(await repair);
        Assert.AreEqual("False", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.LocalGameUpdateing));
        Assert.IsTrue(await fixture.VersionIs("1"));
        Assert.IsNull(fixture.Context.DownloadState);
        Assert.IsFalse(fixture.Context.IsResourceOperationActive);
    }

    [TestMethod]
    public async Task ExistingCacheFilesAreVerifiedAndReusedDuringUpdate()
    {
        await using var fixture = await Fixture.Create();
        var cached = Path.Combine(fixture.Cache, "resources", "game.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
        await File.WriteAllBytesAsync(cached, Handler.Payload);
        var unrelated = Path.Combine(fixture.Cache, "keep.txt");
        await File.WriteAllTextAsync(unrelated, "keep");
        Assert.IsTrue(await fixture.Context.UpdateGameResourceAsync(fixture.Cache));
        await fixture.WaitUntil(() => fixture.VersionIs("2"));
        await fixture.WaitUntil(() => Task.FromResult(fixture.Context.DownloadState is null && !fixture.Context.IsResourceOperationActive));
        Assert.AreEqual(0, fixture.Handler.FileDownloads);
        Assert.IsTrue(File.Exists(unrelated));
        CollectionAssert.AreEqual(Handler.Payload, await File.ReadAllBytesAsync(Path.Combine(fixture.Game, "game.bin")));
    }

    [TestMethod]
    public async Task PredownloadAndStandaloneInstallShareSelectedCache()
    {
        await using var fixture = await Fixture.Create();
        await fixture.Context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.BunlePackVersion_UHD, "installed-material");
        Assert.IsTrue(await fixture.Context.StartProdDownloadGameResourceAsync(fixture.Cache));
        await fixture.WaitUntil(async () => await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.ProdDownloadFolderDone) == "True");
        await fixture.WaitUntil(() => Task.FromResult(fixture.Context.ProdDownloadState is null && !fixture.Context.IsResourceOperationActive));
        Assert.IsTrue(await fixture.VersionIs("1"));
        Assert.AreEqual("installed-material", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.BunlePackVersion_UHD));
        Assert.AreEqual(fixture.Cache, await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.ProdDownloadPath));
        await fixture.WaitUntil(() => Task.FromResult(fixture.Context.ProgressState.LastArgs.Type == GameContextActionType.None));
        Assert.IsTrue(fixture.Context.ProgressState.LastArgs.Prod);
        Assert.IsFalse(fixture.Context.ProgressState.IsActive);
        fixture.Handler.OfficialVersion = "3";
        fixture.Handler.HasPredownload = false;
        await fixture.Context.StartInstallGameResource(InstallOption.CreateProdownlad());
        Assert.IsTrue(await fixture.VersionIs("3"));
        Assert.IsTrue(File.Exists(Path.Combine(fixture.Game, "game.bin")));
    }

    [TestMethod]
    public async Task AdvanceInstallVerifiesPredownloadTargetInsteadOfOfficialTarget()
    {
        await using var fixture = await Fixture.Create();
        await fixture.Context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.LocalGameVersion, "2");
        Assert.IsTrue(await fixture.Context.StartProdDownloadGameResourceAsync(fixture.Cache));
        await fixture.WaitUntil(async () => await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.ProdDownloadFolderDone) == "True");
        await fixture.WaitUntil(() => Task.FromResult(fixture.Context.ProdDownloadState is null && !fixture.Context.IsResourceOperationActive));
        await fixture.Context.AdvanceInstallGameResourceAsync();
        await fixture.WaitUntil(() => fixture.VersionIs("3"));
        Assert.IsTrue(fixture.Handler.Paths.Contains("/next-index"));
        Assert.IsFalse(fixture.Handler.Paths.Contains("/full-index"));
        await fixture.AssertProgressTerminated();
    }

    [TestMethod]
    public async Task FinalVerificationFailureDoesNotWriteTargetVersion()
    {
        await using var fixture = await Fixture.Create();
        fixture.Handler.InvalidFinalHash = true;
        fixture.Handler.DeleteObsolete = true;
        await File.WriteAllTextAsync(Path.Combine(fixture.Game, "obsolete.bin"), "old");
        Assert.IsTrue(await fixture.Context.UpdateGameResourceAsync(fixture.Cache));
        await fixture.WaitUntil(() => Task.FromResult(fixture.Handler.Paths.Contains("/full-index")));
        await fixture.WaitUntil(() => Task.FromResult(fixture.Context.DownloadState is null && !fixture.Context.IsResourceOperationActive));
        Assert.IsTrue(await fixture.VersionIs("1"));
        Assert.IsTrue(File.Exists(Path.Combine(fixture.Game, "obsolete.bin")));
        await fixture.AssertProgressTerminated();
    }

    [DataTestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public async Task OnlyVerifiedPatchTargetsCanSkipMissingCarrier(bool group, bool matches)
    {
        await using var fixture = await Fixture.Create();
        Directory.CreateDirectory(fixture.Game);
        await File.WriteAllTextAsync(Path.Combine(fixture.Game, "game.bin"), matches ? "new" : "old");
        var patch = new PatchGameFileInfo { Dest = group ? "missing.krpdiff" : "missing.krdiff", IsGroup = group };
        (group ? patch.DstFiles : patch.Entries).Add(new GameFileInfo
        {
            Dest = "game.bin", Size = 3, Hash = Convert.ToHexString(MD5.HashData("new"u8))
        });
        var plan = new GameVersionInfo { OldGameVersion = "1", NewGameVersion = "2", PatchResources = [patch] };
        await fixture.Context.StartInstallGameResource(plan, new InstallOption { DownloadFolder = fixture.Cache });
        Assert.IsTrue(await fixture.VersionIs(matches ? "2" : "1"));
    }

    [TestMethod]
    public async Task ManagedPatchFailureReportsOriginalExceptionAndPreservesSource()
    {
        await using var fixture = await Fixture.Create();
        Directory.CreateDirectory(fixture.Game);
        Directory.CreateDirectory(fixture.Cache);
        var source = Path.Combine(fixture.Game, "game.bin");
        await File.WriteAllTextAsync(source, "old");
        var carrier = Path.Combine(fixture.Cache, "invalid.krpdiff");
        await File.WriteAllTextAsync(carrier, "invalid patch");
        var temp = Path.Combine(fixture.Cache, "temp");
        Exception? error = null;
        var result = await Waves.Core.Common.Downloads.DiffDecompressTaskV2.DecompressKrdiffFile(
            fixture.Game, carrier, 0, 1, tempFolder: temp, onError: ex => error = ex);
        Assert.AreEqual(-1, result);
        Assert.IsNotNull(error);
        await using var events = new GameEventPublisher();
        await using var step = new InstallKrdiffGroupResource(fixture.Context.Logger);
        var patches = new List<PatchGameFileInfo>
        {
            new() { Dest = "invalid.krpdiff", IsGroup = true, SrcFiles = [new() { Dest = "game.bin" }] }
        };
        step.SetParam(new Dictionary<string, object>
        {
            ["krpdiffs"] = patches, ["groupFileInfos"] = patches, ["diffFolderPath"] = fixture.Cache,
            ["baseFolderPath"] = fixture.Game, ["decompressTempFolder"] = temp, ["isPreview"] = true
        }, events);
        Assert.AreEqual(false, await step.ExecuteAsync(true));
        Assert.AreEqual("old", await File.ReadAllTextAsync(source));
        Assert.IsTrue(File.Exists(carrier));
    }

    [TestMethod]
    public async Task MissingPatchOrGroupCarrierDoesNotCompleteInstallation()
    {
        foreach (var isGroup in new[] { false, true })
        {
            await using var fixture = await Fixture.Create();
            var plan = new GameVersionInfo
            {
                OldGameVersion = "1", NewGameVersion = "2",
                PatchResources = [new PatchGameFileInfo { Dest = isGroup ? "missing.krpdiff" : "missing.krdiff", IsGroup = isGroup }]
            };
            await fixture.Context.StartInstallGameResource(plan, new InstallOption { DownloadFolder = fixture.Cache });
            Assert.IsTrue(await fixture.VersionIs("1"));
        }
    }

    [TestMethod]
    public async Task MissingPatchStopsBeforeIndexRequestsAndStateChanges()
    {
        await using var fixture = await Fixture.Create();
        await fixture.Context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.LocalGameVersion, "unknown");
        Assert.IsFalse(await fixture.Context.UpdateGameResourceAsync(fixture.Cache));
        Assert.IsFalse(await fixture.Context.StartProdDownloadGameResourceAsync(fixture.Cache));
        Assert.IsTrue(fixture.Handler.Paths.All(x => x == "/config"));
        Assert.IsNull(fixture.Context.DownloadState);
        Assert.IsNull(fixture.Context.ProdDownloadState);
        Assert.IsTrue(await fixture.VersionIs("unknown"));
    }

    [TestMethod]
    public async Task CancellationAndDuplicateInvocationDoNotCompleteOperation()
    {
        await using var fixture = await Fixture.Create();
        fixture.Handler.DelayDownloads = true;
        Assert.IsTrue(await fixture.Context.UpdateGameResourceAsync(fixture.Cache));
        await fixture.Handler.DownloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(8));
        Assert.IsFalse(await fixture.Context.UpdateGameResourceAsync(fixture.Cache));
        Assert.IsTrue(await fixture.Context.PauseDownloadAsync());
        Assert.IsTrue(fixture.Context.DownloadState!.IsPaused);
        Assert.IsTrue(await fixture.Context.ResumeDownloadAsync());
        Assert.IsFalse(fixture.Context.DownloadState.IsPaused);
        Assert.IsTrue(await fixture.Context.StopCannelTaskAsync());
        await fixture.WaitUntil(() => Task.FromResult(fixture.Context.DownloadState is null && !fixture.Context.IsResourceOperationActive));
        Assert.IsTrue(await fixture.VersionIs("1"));
    }

    [TestMethod]
    public async Task BundleRouteNeverCreatesLegacyProvider()
    {
        using var client = new HttpClient(new Handler());
        foreach (var context in new Context[] { new BundleContext(), new Context() })
        {
            context.GamerConfigPath = Path.Combine(Path.GetTempPath(), "haiyu-route-" + Guid.NewGuid());
            context.HttpClientService = new Service(client);
            await context.InitAsync();
            if (context.IsBunle)
                Assert.IsInstanceOfType<BundleGameResourceProvider>(context.GameResourceProvider);
            else
                Assert.IsInstanceOfType<LegacyGameResourceProvider>(context.GameResourceProvider);
            ((IDisposable)context.Logger.ILogger).Dispose();
        }
    }

    [TestMethod]
    public void UnifiedManifestUsesSourceGeneratedSerialization()
    {
        Assert.IsFalse(JsonSerializer.IsReflectionEnabledByDefault);
        var plan = new GameVersionInfo { NewGameVersion = "3", DefaultResource = [new GameFileInfo { Dest = "game.bin", Chunks = [new GameFileChunkInfo { Start = 0, End = 9, Hash = "hash" }] }] };
        var json = JsonSerializer.Serialize(plan, GameResourceJsonContext.Default.GameVersionInfo);
        var decoded = JsonSerializer.Deserialize(json, GameResourceJsonContext.Default.GameVersionInfo)!;
        Assert.AreEqual("hash", decoded.DefaultResource[0].Chunks[0].Hash);
    }

    [TestMethod]
    public async Task ActiveFilesRemovesLateCompletionsClearsOnStepUpdateAndBoundsStaleEntries()
    {
        var tracker = new GameProgressTracker();
        var baseTime = DateTime.Now;

        await tracker.HandleEventAsync(new(baseTime.AddSeconds(1))
        {
            Generation = 1,
            Type = GameContextActionType.Verify,
            IsAction = true,
            TotalSize = 100,
            FilePath = "a.bin",
            FileCurrentSize = 10,
            FileTotalSize = 100
        });
        Assert.IsTrue(tracker.ActiveFiles.ContainsKey("a.bin"));

        // 乱序到达（CreateTime 早于上一条）的完成消息仍必须移出 ActiveFiles
        await tracker.HandleEventAsync(new(baseTime)
        {
            Generation = 1,
            Type = GameContextActionType.Verify,
            IsAction = true,
            TotalSize = 100,
            FilePath = "a.bin",
            FileCurrentSize = 100,
            FileTotalSize = 100
        });
        Assert.IsFalse(tracker.ActiveFiles.ContainsKey("a.bin"));

        // 大量未收到完成事件的文件应被限制在有界数量内
        for (var i = 0; i < 60; i++)
        {
            await tracker.HandleEventAsync(new(baseTime.AddSeconds(2 + i))
            {
                Generation = 1,
                Type = GameContextActionType.Verify,
                IsAction = true,
                TotalSize = 100,
                FilePath = $"stale_{i}.bin",
                FileCurrentSize = 10,
                FileTotalSize = 100
            });
        }
        Assert.IsTrue(tracker.ActiveFiles.Count <= 32, $"ActiveFiles 数量未受控：{tracker.ActiveFiles.Count}");

        // 切换步骤应清空残留活动文件
        await tracker.HandleEventAsync(new(baseTime.AddSeconds(100))
        {
            Generation = 1,
            Type = GameContextActionType.PublishStep,
            IsAction = true,
            IsStepUpdate = true,
            StepName = "下一步",
            AllSteps = ["第一步", "下一步"],
            CurrentStepIndex = 1,
            TotalSteps = 2
        });
        Assert.AreEqual(0, tracker.ActiveFiles.Count);
    }

    [TestMethod]
    public async Task DeleteResourceAsyncDeletesNestedFilesClearsConfigAndThrottlesProgress()
    {
        await using var fixture = await Fixture.Create();
        const int fileCount = 200;
        for (var i = 0; i < fileCount; i++)
        {
            var sub = Path.Combine(fixture.Game, $"dir_{i % 5}", $"sub_{i % 10}");
            Directory.CreateDirectory(sub);
            await File.WriteAllTextAsync(Path.Combine(sub, $"file_{i}.dat"), "x");
        }

        var reports = new List<(double Deleted, double Total)>();
        var gate = new object();
        var progress = new InlineDeleteProgress(p =>
        {
            lock (gate)
                reports.Add(p);
        });

        await fixture.Context.DeleteResourceAsync(progress);

        Assert.IsFalse(Directory.Exists(fixture.Game));
        Assert.AreEqual("", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameLauncherBassFolder));
        Assert.AreEqual("", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameLauncherBassProgram));
        Assert.AreEqual("", await fixture.Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.LocalGameVersion));
        Assert.IsTrue(reports.Count > 0);
        Assert.AreEqual(reports[^1].Total, reports[^1].Deleted);
        Assert.IsTrue(reports[^1].Total >= fileCount);
        Assert.IsTrue(reports.Count < fileCount / 2, $"进度回调未节流：{reports.Count} 次");
    }

    private sealed class InlineDeleteProgress(Action<(double Deleted, double Total)> onReport)
        : IProgress<(double deletedCount, double totalCount)>
    {
        public void Report((double deletedCount, double totalCount) value) => onReport(value);
    }

    private class Context : KuroGameContextBaseV2
    {
        public Context(bool bundle = false, bool packages = false) : base(new KuroGameApiConfig { ConfigUrl = "https://fixture.example/config", GameExeName = "game.bin" }, "fixture", "fixture", new Breaker(), new GrayExtension.GrayOpenService()) { IsBunle = bundle; SupportsPackageType = packages; }
        public override bool IsBunle { get; }
        public override bool SupportsPackageType { get; }
        public override string GameContextNameKey => "fixture";
        public override GameType GameType => GameType.Punish;
        public override Type ContextType => GetType();
    }
    private sealed class BundleContext() : Context(bundle: true);
    private sealed class Breaker : IIoCircuitBreaker { public bool TryAcquire() => true; public void Release() { } }
    private sealed class Service(HttpClient client) : IHttpClientService
    {
        public HttpClient HttpClient => client;
        public HttpClient GameDownloadClient => client;
        public HttpClient CreateHttpClient(Waves.Settings.Models.SystemProxyConfig? config) => new();
        public void BuildClient(Waves.Settings.Models.SystemProxyConfig? config = null) { }
    }
    private sealed class Handler : HttpMessageHandler
    {
        public static readonly byte[] Payload = Encoding.UTF8.GetBytes("target-data");
        private static readonly string Hash = Convert.ToHexString(MD5.HashData(Payload));
        public ConcurrentBag<string> Paths { get; } = [];
        public string OfficialVersion { get; set; } = "2";
        public bool HasPredownload { get; set; } = true;
        public bool PackageProtocol { get; set; }
        public bool InvalidFinalHash { get; set; }
        public bool DelayDownloads { get; set; }
        public bool ZipFullInstall { get; set; }
        public bool BundleZipFullInstall { get; set; }
        public bool DeleteObsolete { get; set; }
        private static readonly byte[] ZipPayload = CreateZip();
        public TaskCompletionSource DownloadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource? ManifestGate;
        public TaskCompletionSource ManifestStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int FileDownloads;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            if (path == "/full-index" && ManifestGate is { } gate)
            {
                ManifestStarted.TrySetResult();
                await gate.Task.WaitAsync(token);
            }
            if (path == "/config" && PackageProtocol)
            {
                global::Waves.Api.Models.BundleResourcePack Pack(string version) => new()
                {
                    Version = version, IndexFile = "/full-index", BaseUrl = "/full", Size = 22, UnCompressSize = 22,
                    ZipConfig = BundleZipFullInstall ? new()
                    {
                        Version = version,
                        IndexFile = "/zip-index",
                        BaseUrl = "/full",
                        Size = ZipPayload.Length + Payload.Length,
                        UnCompressSize = Payload.Length
                    } : null,
                    PatchConfig = [new() { Version = "1", IndexFile = "/full-index", BaseUrl = "/full", Size = 22, UnCompressSize = 22 }]
                };
                var config = new global::Waves.Api.Models.GameLauncherBunleSource
                {
                    CdnList = [new() { Url = "https://fixture.example", P = 1 }],
                    Bundles = new() { ["HD"] = new() { ResourcePacks = ["common"] } },
                    ResourcePacks = new() { ["common"] = Pack(OfficialVersion) },
                    Config = new() { PredownloadSwitch = 1 },
                    Predownload = new()
                    {
                        Bundles = new() { ["HD"] = new() { ResourcePacks = ["common"] } },
                        ResourcePacks = new() { ["common"] = Pack("3") }
                    }
                };
                return Json(JsonSerializer.Serialize(config, global::Waves.Api.Models.GameLauncherBunleSourceContext.Default.GameLauncherBunleSource));
            }
            if (path == "/config")
            {
                var pre = HasPredownload ? ",\"predownload\":{\"version\":\"3\",\"resourcesBasePath\":\"/next/\",\"config\":{\"size\":11,\"unCompressSize\":11,\"baseUrl\":\"/next/\",\"indexFile\":\"/next-index\",\"patchConfig\":[{\"version\":\"1\",\"size\":11,\"baseUrl\":\"/diff/\",\"indexFile\":\"/next-patch\"},{\"version\":\"2\",\"size\":11,\"baseUrl\":\"/diff/\",\"indexFile\":\"/next-patch\"}]}}" : "";
                return Json("{\"default\":{\"version\":\"" + OfficialVersion + "\",\"resourcesBasePath\":\"/full/\",\"cdnList\":[{\"P\":1,\"K1\":1,\"url\":\"https://fixture.example\"}],\"config\":{\"size\":11,\"unCompressSize\":11,\"baseUrl\":\"/full/\",\"indexFile\":\"/full-index\",\"patchConfig\":[{\"version\":\"1\",\"size\":11,\"baseUrl\":\"/diff/\",\"indexFile\":\"/patch-index\"}]}},\"predownloadSwitch\":1" + pre + "}");
            }
            if (BundleZipFullInstall && path == "/zip-index")
                return Json("{\"resource\":[{\"dest\":\"game.krzip\",\"size\":" + ZipPayload.Length + ",\"md5\":\"" + Convert.ToHexString(MD5.HashData(ZipPayload)) + "\"},{\"dest\":\"direct.bin\",\"size\":" + Payload.Length + ",\"md5\":\"" + Hash + "\"}],\"zipInfos\":[{\"dest\":\"game.krzip\",\"entries\":[{\"dest\":\"game.bin\",\"size\":" + Payload.Length + ",\"md5\":\"" + Hash + "\"}]}]}");
            if (BundleZipFullInstall && path == "/full-index")
                return Json("{\"resource\":[{\"dest\":\"game.bin\",\"md5\":\"" + Hash + "\",\"size\":" + Payload.Length + "},{\"dest\":\"direct.bin\",\"md5\":\"" + Hash + "\",\"size\":" + Payload.Length + "}]}");
            if (ZipFullInstall && path == "/full-index")
                return Json("{\"resource\":[{\"dest\":\"game.krzip\",\"size\":" + ZipPayload.Length + ",\"md5\":\"" + Convert.ToHexString(MD5.HashData(ZipPayload)) + "\"}],\"zipInfos\":[{\"dest\":\"game.krzip\",\"entries\":[{\"dest\":\"game.bin\",\"size\":11,\"md5\":\"" + Hash + "\"}]}]}");
            if (!path.EndsWith("game.bin") && !path.EndsWith("direct.bin") && !path.EndsWith("game.krzip"))
            {
                var hash = InvalidFinalHash && path == "/full-index" ? "bad-hash" : Hash;
                if (PackageProtocol)
                    return Json("{\"resource\":[{\"dest\":\"game.bin\",\"md5\":\"" + hash + "\",\"size\":11},{\"dest\":\"Client/Saved/Resources/story.bin\",\"md5\":\"" + hash + "\",\"size\":11}],\"tagGroups\":{\"min\":{\"exclude_prefixes\":[\"Client/Saved/Resources/\"]}}}");
                return Json("{\"resource\":[{\"dest\":\"game.bin\",\"md5\":\"" + hash + "\",\"size\":11}],\"deleteFiles\":" + (DeleteObsolete ? "[\"obsolete.bin\"]" : "[]") + "}");
            }
            var range = request.Headers.Range?.Ranges.Single();
            var payload = path.EndsWith("game.krzip") ? ZipPayload : Payload;
            var from = range?.From ?? 0;
            var requestedEnd = range?.To ?? payload.Length - 1;
            if (requestedEnd < 2 * 1024 * 1024 - 1)
            {
                Interlocked.Increment(ref FileDownloads);
                DownloadStarted.TrySetResult();
                if (DelayDownloads) await Task.Delay(Timeout.Infinite, token);
            }
            var end = Math.Min(requestedEnd, payload.Length - 1);
            var content = new ByteArrayContent(payload[(int)from..((int)end + 1)]);
            content.Headers.ContentRange = new ContentRangeHeaderValue(from, end, payload.Length);
            return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = content };
        }
        private static byte[] CreateZip()
        {
            using var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
            using (var entry = archive.CreateEntry("game.bin").Open()) entry.Write(Payload);
            return stream.ToArray();
        }
        private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private sealed class Fixture(bool packages) : IAsyncDisposable
    {
        public Context Context { get; } = new(bundle: packages, packages: packages);
        public Handler Handler { get; } = new();
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "haiyu-execution-" + Guid.NewGuid().ToString("N"));
        public string Game => Path.Combine(Root, "game");
        public string Cache => Path.Combine(Root, "cache");
        private HttpClient Client = null!;
        public static async Task<Fixture> Create(bool packages = false)
        {
            var fixture = new Fixture(packages);
            if (packages)
            {
                fixture.Context.Config.BunleConfigUrl = "https://fixture.example/config";
                fixture.Context.Config.BunleDefaultBundleName = "HD";
                fixture.Context.Config.PackageStatePath = "bridge/state.json";
                fixture.Handler.PackageProtocol = true;
            }
            Directory.CreateDirectory(fixture.Game);
            fixture.Client = new HttpClient(fixture.Handler);
            fixture.Context.HttpClientService = new Service(fixture.Client);
            fixture.Context.GameEventPublisher = new GameEventPublisher();
            fixture.Context.SystemEventPublisher = new SystemEventPublisher();
            fixture.Context.GamerConfigPath = Path.Combine(fixture.Root, "settings");
            await fixture.Context.InitAsync();
            fixture.Context.CDNSpeedTester._client.Dispose();
            fixture.Context.CDNSpeedTester._client = fixture.Client;
            await fixture.Context.GameLocalConfig.SaveConfigsAsync(new Dictionary<string, string>
            {
                [GameLocalSettingName.GameLauncherBassFolder] = fixture.Game,
                [GameLocalSettingName.LocalGameVersion] = "1"
            });
            return fixture;
        }
        public async Task<bool> VersionIs(string version) => await Context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.LocalGameVersion) == version;
        public async Task AssertProgressTerminated()
        {
            await WaitUntil(() => Task.FromResult(!Context.IsResourceOperationActive
                && Context.ProgressState.LastArgs?.Type == GameContextActionType.None));
            Assert.IsNull(Context.DownloadState);
            Assert.IsNull(Context.ProdDownloadState);
            Assert.IsFalse(Context.ProgressState.IsActive);
            Assert.AreEqual(0, Context.ProgressState.AllSteps.Count);
            Assert.AreEqual(0, Context.ProgressState.ActiveFiles.Count);
        }
        public async Task WaitUntil(Func<Task<bool>> predicate)
        {
            var timeout = Stopwatch.StartNew();
            while (!await predicate())
            {
                if (timeout.Elapsed > TimeSpan.FromSeconds(10)) Assert.Fail("资源任务未在预期时间完成。");
                await Task.Delay(20);
            }
        }
        public async ValueTask DisposeAsync()
        {
            await Context.StopCannelTaskAsync();
            await WaitUntil(() => Task.FromResult(!Context.IsResourceOperationActive));
            await Context.ProgressState.DisposeAsync();
            await ((GameEventPublisher)Context.GameEventPublisher).DisposeAsync();
            await Context.SystemEventPublisher.DisposeAsync();
            ((IDisposable)Context.Logger.ILogger).Dispose();
            Client.Dispose();
            // 临时目录保留在测试输出中；不影响用户选择的任何目录。
        }
    }
}
