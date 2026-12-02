using System.Diagnostics;
using System.Reflection;
using Waves.Core.Common;
using Waves.Core.Contracts;
using Waves.Core.GameContext;
using Waves.Core.Models;
using Waves.Core.Models.CoreApi;
using Waves.Core.Models.Options;
using System.Text;
using Waves.Core.Models.Enums;
using Waves.Core.Services;

namespace Project.Test;

[TestClass]
[DoNotParallelize]
public sealed class GameProcessServiceTests
{
    private string directory = null!;
    private readonly List<Process> processes = [];
    private readonly List<TestContext> contexts = [];

    [TestInitialize]
    public void Initialize()
    {
        directory = Path.Combine(Path.GetTempPath(), "Haiyu force quit tests " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        foreach (var context in contexts)
            await DisposeContextAsync(context);
        foreach (var process in processes)
        {
            if (!process.HasExited)
            {
                process.Kill(true);
                process.WaitForExit(10000);
            }
            process.Dispose();
        }
        Directory.Delete(directory, true);
    }

    [TestMethod]
    public void IncludesBothWavesExecutablesEvenWhenBootstrapIsMissing()
    {
        var paths = Paths();
        CollectionAssert.AreEqual(new[]
        {
            Path.Combine(directory, "Wuthering Waves.exe"),
            Path.Combine(directory, @"Client\Binaries\Win64\Client-Win64-Shipping.exe"),
        }, paths);
        Assert.IsFalse(File.Exists(paths[0]));
    }

    [TestMethod]
    public void RejectsMissingOrRelativeGameDirectory()
    {
        foreach (var path in new[] { "", "relative", @"C:relative" })
            Assert.ThrowsException<ArgumentException>(() => GameProcessService.GetExecutablePaths(path, GameType.Waves));
    }

    [TestMethod]
    public async Task StoppingAnAlreadyExitedGameReturnsFalse()
    {
        Assert.IsFalse(GameProcessService.IsGameRunning(Paths()));
        Assert.IsFalse(await GameProcessService.StopAsync(Paths()));
    }

    [TestMethod]
    public async Task ReadsProcessCreationTimeFromNtQuerySystemInformation()
    {
        var process = Start(Paths()[1]);
        await Task.Delay(250);
        var times = ProcessScan.TryGetProcessStartTimes([(uint)process.Id]);
        Assert.IsTrue(times.TryGetValue((uint)process.Id, out var createdUtc), "NT 查询必须直接返回创建时间，不能由回退逻辑掩盖失败。");
        Assert.AreEqual(DateTimeKind.Utc, createdUtc.Kind);
        Assert.IsTrue((createdUtc - process.StartTime.ToUniversalTime()).Duration() < TimeSpan.FromMilliseconds(1));
        var state = GameProcessService.GetState(Paths());
        Assert.IsTrue(state.IsRunning);
        Assert.IsNotNull(state.StartTime);
        Assert.IsTrue(state.StartTime <= DateTime.UtcNow);
        Assert.IsTrue(DateTime.UtcNow - state.StartTime < TimeSpan.FromMinutes(1));
        Assert.IsTrue(await GameProcessService.StopAsync(Paths()));
        Assert.IsTrue(process.HasExited);
    }

    [TestMethod]
    public void QueriesTheCompleteNativeImagePathByProcessId()
    {
        var process = Start(Paths()[1]);
        var path = ProcessScan.TryGetProcessImagePathById((uint)process.Id);
        Assert.IsNotNull(path);
        Assert.AreEqual(ProcessScan.TryGetNativePath(Paths()[1]), path, true);
        Assert.IsTrue(ProcessScan.TryGetProcessSnapshot(out var snapshot));
        var entry = snapshot.Single(item => item.Id == (uint)process.Id);
        Assert.AreEqual("Client-Win64-Shipping.exe", entry.ImageName);
        Assert.IsNotNull(entry.StartTimeUtc);
        Assert.IsNull(ProcessScan.TryGetProcessImagePathById(uint.MaxValue));
    }

    [DataTestMethod]
    [DataRow("Wuthering Waves.exe")]
    [DataRow(@"Client\Binaries\Win64\Client-Win64-Shipping.exe")]
    public void LegacyScannerReturnsTheParentAndDosPathWithoutOpeningTheGame(string relativePath)
    {
        var path = Path.Combine(directory, relativePath);
        var process = Start(path);
        Assert.IsTrue(ProcessScan.CheckGameAliveWithWin32(Path.GetFileName(path).ToUpperInvariant(),
            (uint)process.Id, out var contained, out var parentId, out var filePath));
        Assert.IsTrue(contained);
        Assert.AreEqual((uint)Environment.ProcessId, parentId);
        Assert.AreEqual(path, filePath, true);
        Assert.AreEqual(path, ProcessScan.GetProcessPath((uint)process.Id), true);
        Assert.AreEqual(path, ProcessScan.TryGetProcessPath((uint)process.Id), true);
    }

    [TestMethod]
    public void LegacyScannerDoesNotReturnAnUnrelatedProcessesPathWhenThereIsNoMatch()
    {
        var process = Start(Paths()[1]);
        foreach (var (name, id) in new[]
        {
            ("Other-Game.exe", (uint)process.Id),
            ("Client-Win64-Shipping.exe", uint.MaxValue),
        })
        {
            Assert.IsTrue(ProcessScan.CheckGameAliveWithWin32(name, id,
                out var contained, out var parentId, out var filePath));
            Assert.IsFalse(contained);
            Assert.AreEqual(0u, parentId);
            Assert.AreEqual(string.Empty, filePath);
        }
    }

    [TestMethod]
    public void LegacyPathHelpersReturnNullForMissingProcesses()
    {
        Assert.IsNull(ProcessScan.GetProcessPath(uint.MaxValue));
        Assert.IsNull(ProcessScan.TryGetProcessPath(uint.MaxValue));
    }

    [TestMethod]
    public void LegacyScannerDoesNotMatchAnExitedProcess()
    {
        var process = Start(Paths()[1]);
        var id = (uint)process.Id;
        process.Kill();
        Assert.IsTrue(process.WaitForExit(10000));
        // 测试保留的进程对象可能让系统仍能查询映像路径；运行状态必须以进程快照为准。
        Assert.IsTrue(ProcessScan.CheckGameAliveWithWin32("Client-Win64-Shipping.exe", id,
            out var contained, out var parentId, out var filePath));
        Assert.IsFalse(contained);
        Assert.AreEqual(0u, parentId);
        Assert.AreEqual(string.Empty, filePath);
    }

    [TestMethod]
    public void GrowsTheImagePathBufferUsingUnicodeStringMaximumLength()
    {
        const string fileName = "Client-Win64-Shipping.exe";
        var segment = new string('x', Math.Max(1, 248 - directory.Length - fileName.Length - 2));
        var path = Path.Combine(directory, segment, fileName);
        var expected = ProcessScan.TryGetNativePath(path);
        Assert.IsNotNull(expected);
        Assert.IsTrue(expected.Length * sizeof(char) > 512, "测试路径必须超过首次分配的 NT 路径缓冲区。");
        var process = Start(path);
        Assert.AreEqual(expected, ProcessScan.TryGetProcessImagePathById((uint)process.Id), true);
        Assert.AreEqual(path, ProcessScan.GetProcessPath((uint)process.Id), true);
        Assert.AreEqual(path, ProcessScan.TryGetProcessPath((uint)process.Id), true);
    }

    [DataTestMethod]
    [DataRow(GameType.Waves)]
    [DataRow(GameType.Punish)]
    public async Task ExitVerificationWaitsForTheGameToDisappear(GameType gameType)
    {
        var paths = GameProcessService.GetExecutablePaths(directory, gameType);
        var game = Start(paths[^1]);
        var verification = GameProcessService.WaitForExitAsync(paths, TimeSpan.FromSeconds(5));
        Assert.IsFalse(verification.IsCompleted);
        await Task.Delay(150);
        game.Kill();
        await game.WaitForExitAsync();
        Assert.IsTrue(await verification);
        Assert.IsFalse(GameProcessService.IsGameRunning(paths));
    }

    [DataTestMethod]
    [DataRow(GameType.Waves)]
    [DataRow(GameType.Punish)]
    public async Task ExitVerificationDoesNotReportSuccessWhileTheGameIsStillRunning(GameType gameType)
    {
        var paths = GameProcessService.GetExecutablePaths(directory, gameType);
        var game = Start(paths[^1]);
        Assert.IsFalse(await GameProcessService.WaitForExitAsync(paths, TimeSpan.FromMilliseconds(150)));
        Assert.IsFalse(game.HasExited);
        Assert.IsTrue(GameProcessService.IsGameRunning(paths));
    }

    [TestMethod]
    public async Task StopsRootExecutable()
    {
        var process = Start(Paths()[0]);
        Assert.IsTrue(GameProcessService.IsGameRunning(Paths()));
        Assert.IsTrue(await GameProcessService.StopAsync(Paths()));
        Assert.IsTrue(process.HasExited);
        Assert.IsFalse(GameProcessService.IsGameRunning(Paths()));
    }

    [TestMethod]
    public async Task StopsDirectShippingExecutableWithoutRootExecutable()
    {
        var process = Start(Paths()[1]);
        Assert.IsFalse(File.Exists(Paths()[0]));
        Assert.IsTrue(GameProcessService.IsGameRunning(Paths()));
        Assert.IsTrue(await GameProcessService.StopAsync(Paths()));
        Assert.IsTrue(process.HasExited);
    }

    [TestMethod]
    public async Task StopsBothExecutables()
    {
        var bootstrap = Start(Paths()[0]);
        var client = Start(Paths()[1]);
        Assert.IsTrue(await GameProcessService.StopAsync(Paths()));
        Assert.IsTrue(bootstrap.HasExited);
        Assert.IsTrue(client.HasExited);
    }

    [TestMethod]
    public async Task KeepsOtherInstallationsAndCustomLaunchersRunning()
    {
        var selected = Start(Paths()[1]);
        var otherPaths = GameProcessService.GetExecutablePaths(Path.Combine(directory, "other"), GameType.Waves);
        var otherBootstrap = Start(otherPaths[0]);
        var otherClient = Start(otherPaths[1]);
        var customLauncher = Start(Path.Combine(directory, "mod-loader.exe"));
        Assert.IsTrue(await GameProcessService.StopAsync(Paths()));
        Assert.IsTrue(selected.HasExited);
        Assert.IsFalse(otherBootstrap.HasExited);
        Assert.IsFalse(otherClient.HasExited);
        Assert.IsFalse(customLauncher.HasExited);
    }

    [TestMethod]
    public async Task MatchesWindowsPathsIgnoringCase()
    {
        var process = Start(Paths()[1]);
        var paths = Paths().Select(path => path.ToUpperInvariant()).ToArray();
        Assert.IsTrue(GameProcessService.IsGameRunning(paths));
        Assert.IsTrue(await GameProcessService.StopAsync(paths));
        Assert.IsTrue(process.HasExited);
    }

    [TestMethod]
    public async Task KeepsTrackingClientAfterBootstrapExits()
    {
        var bootstrap = Start(Paths()[0]);
        Assert.IsTrue(GameProcessService.IsGameRunning(Paths()));
        var client = Start(Paths()[1]);
        bootstrap.Kill();
        await bootstrap.WaitForExitAsync();
        Assert.IsTrue(GameProcessService.IsGameRunning(Paths()));
        Assert.IsTrue(await GameProcessService.StopAsync(Paths()));
        Assert.IsTrue(client.HasExited);
    }

    [TestMethod]
    public async Task StopsEveryInstanceFromTheSelectedInstallation()
    {
        var first = Start(Paths()[1]);
        var second = Start(Paths()[1]);
        Assert.IsTrue(await GameProcessService.StopAsync(Paths()));
        Assert.IsTrue(first.HasExited);
        Assert.IsTrue(second.HasExited);
    }

    [TestMethod]
    public async Task ElevatedScriptRechecksPathsAndEscapesDirectoryNames()
    {
        var paths = GameProcessService.GetExecutablePaths(Path.Combine(directory, "安装'目录; $()"), GameType.Waves);
        var bootstrap = Start(paths[0]);
        var client = Start(paths[1]);
        var other = Start(Paths()[1]);
        var script = GameProcessService.BuildStopScript(paths);
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        // 直接运行同一脚本验证匹配逻辑，不在自动化测试中触发 UAC。
        using var helper = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = $"-NoProfile -NonInteractive -EncodedCommand {encoded}",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        })!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await helper.WaitForExitAsync(timeout.Token);
        Assert.AreEqual(0, helper.ExitCode);
        Assert.IsTrue(bootstrap.HasExited);
        Assert.IsTrue(client.HasExited);
        Assert.IsFalse(other.HasExited);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public async Task AttachesGameStartedBeforeHaiyu(int executableIndex)
    {
        Start(Paths()[executableIndex]);
        await Task.Delay(1200);
        var context = await CreateContextAsync();
        Assert.IsTrue(context.RuntimeState.IsRunning);
        Assert.IsTrue(context.GetGameTime() >= TimeSpan.FromSeconds(1));
        Assert.IsTrue(context.RuntimeState.TotalTime >= TimeSpan.FromSeconds(1));
        Assert.IsTrue(await context.StopGameAsync());
        Assert.IsFalse(context.RuntimeState.IsRunning);
        Assert.AreEqual(TimeSpan.Zero, context.GetGameTime());
    }

    [DataTestMethod]
    [DataRow(GameType.Waves)]
    [DataRow(GameType.Punish)]
    public async Task IdleMonitorDetectsExternalGameAgainAfterExit(GameType gameType)
    {
        var executablePath = GameProcessService.GetExecutablePaths(directory, gameType)[^1];
        var context = await CreateContextAsync(gameType: gameType);
        Assert.IsFalse(context.RuntimeState.IsRunning);
        var first = Start(executablePath);
        await WaitUntilAsync(() => context.RuntimeState.IsRunning);
        var attachedTotal = context.RuntimeState.TotalTime;
        await WaitUntilAsync(() => context.RuntimeState.TotalTime > attachedTotal);
        first.Kill();
        await first.WaitForExitAsync();
        await WaitUntilAsync(() => !context.RuntimeState.IsRunning);
        var previousTotal = context.RuntimeState.TotalTime;
        Start(executablePath);
        await WaitUntilAsync(() => context.RuntimeState.IsRunning);
        Assert.IsTrue(context.RuntimeState.TotalTime >= previousTotal);
        Assert.IsTrue(await context.StopGameAsync());
    }

    [TestMethod]
    public async Task ExistingExternalGamePreventsDuplicateLaunchAndLogCleaning()
    {
        Start(Paths()[1]);
        var context = await CreateContextAsync();
        await context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.CleanGameLogsOnStart, "True");
        var log = Path.Combine(directory, StartGameOption.WavesLogFolders.First(), "keep.log");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        await File.WriteAllTextAsync(log, "keep");
        Assert.IsFalse(await context.StartGameAsync());
        Assert.IsTrue(File.Exists(log));
        Assert.IsTrue(context.RuntimeState.IsRunning);
    }

    [TestMethod]
    public async Task RestartingHaiyuDoesNotCountTheSameSessionTwice()
    {
        var process = Start(Paths()[1]);
        await Task.Delay(1200);
        var first = await CreateContextAsync();
        var settings = first.GamerConfigPath;
        await DisposeContextAsync(first);
        contexts.Remove(first);
        await Task.Delay(1200);
        var second = await CreateContextAsync(settings);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => second.SynchronizeGameProcessAsync()));
        var actualSeconds = (DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalSeconds;
        Assert.IsTrue(Math.Abs(second.RuntimeState.TotalTime.TotalSeconds - actualSeconds) < 1.1,
            "恢复时只能补齐未统计的区间，不能再次累加整个进程生命周期。");
        Assert.IsTrue(await second.StopGameAsync());
        var saved = await second.GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameRunTotalTime);
        Assert.AreEqual((long)second.RuntimeState.TotalTime.TotalSeconds, long.Parse(saved!));
        var final = second.RuntimeState.TotalTime;
        await second.SynchronizeGameProcessAsync();
        Assert.AreEqual(final, second.RuntimeState.TotalTime);
    }

    [TestMethod]
    public async Task ForceStopAttachesExternalSessionBeforeTheFirstTimerTick()
    {
        var context = await CreateContextAsync();
        Start(Paths()[1]);
        await Task.Delay(1200);
        Assert.IsTrue(await context.StopGameAsync());
        Assert.IsFalse(context.RuntimeState.IsRunning);
        Assert.IsTrue(context.RuntimeState.TotalTime >= TimeSpan.FromSeconds(1));
    }

    [TestMethod]
    public async Task OtherInstallationsAndCustomLaunchersDoNotSetRunningState()
    {
        var otherPaths = GameProcessService.GetExecutablePaths(Path.Combine(directory, "other"), GameType.Waves);
        var other = Start(otherPaths[1]);
        var launcher = Start(Path.Combine(directory, "mod-loader.exe"));
        var context = await CreateContextAsync();
        Assert.IsFalse(context.RuntimeState.IsRunning);
        Assert.AreEqual(TimeSpan.Zero, context.RuntimeState.TotalTime);
        Assert.IsFalse(await context.StopGameAsync());
        Assert.IsFalse(other.HasExited);
        Assert.IsFalse(launcher.HasExited);
    }

    [TestMethod]
    public async Task ConcurrentQueriesDoNotMixReusedSnapshotOrPathBuffers()
    {
        var paths = Paths();
        var otherPaths = GameProcessService.GetExecutablePaths(Path.Combine(directory, "other"), GameType.Waves);
        var game = Start(paths[1]);
        var other = Start(otherPaths[1]);
        var expected = ProcessScan.TryGetNativePath(paths[1]);
        var expectedOther = ProcessScan.TryGetNativePath(otherPaths[1]);
        Assert.IsNotNull(expected);
        Assert.IsNotNull(expectedOther);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 8; i++)
            {
                Assert.IsTrue(GameProcessService.GetState(paths).IsRunning);
                Assert.AreEqual(expected, ProcessScan.TryGetProcessImagePathById((uint)game.Id), true);
                Assert.AreEqual(expectedOther, ProcessScan.TryGetProcessImagePathById((uint)other.Id), true);
                Assert.IsTrue(ProcessScan.ProcessImagePathMatches((uint)game.Id, [expected]));
                Assert.IsFalse(ProcessScan.ProcessImagePathMatches((uint)game.Id, [expectedOther]));
                Assert.AreEqual(expected, ProcessScan.TryGetNativePath(paths[1]), true);
                Assert.IsTrue(ProcessScan.TryGetProcessSnapshot(out var snapshot, paths));
                Assert.IsTrue(snapshot.Any(process => process.Id == (uint)game.Id));
                Assert.IsTrue(snapshot.Any(process => process.Id == (uint)other.Id));
            }
        })));
    }

    [TestMethod]
    public void SnapshotResultsRemainValidAfterTheBufferIsReused()
    {
        var paths = Paths();
        var game = Start(paths[1]);
        Assert.IsTrue(ProcessScan.TryGetProcessSnapshot(out var first, paths));
        var original = first.Single(process => process.Id == (uint)game.Id);
        Assert.IsTrue(ProcessScan.TryGetProcessSnapshot(out var second, [@"C:\missing\no-such-game.exe"]));
        Assert.AreEqual(0, second.Length);
        GC.Collect();
        Assert.AreEqual(original, first.Single(process => process.Id == (uint)game.Id));
        Assert.AreEqual("Client-Win64-Shipping.exe", original.ImageName);
    }

    [TestMethod]
    public async Task ChangingTheIdleGameDirectoryUpdatesThePreparedExecutablePaths()
    {
        var context = await CreateContextAsync();
        Assert.IsFalse(context.RuntimeState.IsRunning);
        var oldGame = Start(Paths()[1]);
        var newFolder = Path.Combine(directory, "new-installation");
        var newPaths = GameProcessService.GetExecutablePaths(newFolder, GameType.Waves);
        await context.GameLocalConfig.SaveConfigAsync(GameLocalSettingName.GameLauncherBassFolder, newFolder);
        await context.SynchronizeGameProcessAsync();
        Assert.IsFalse(context.RuntimeState.IsRunning);
        Start(newPaths[1]);
        await context.SynchronizeGameProcessAsync();
        Assert.IsTrue(context.RuntimeState.IsRunning);
        Assert.IsTrue(await context.StopGameAsync());
        Assert.IsFalse(oldGame.HasExited);
    }

    [TestMethod]
    public void PunishUsesItsOwnExecutablePaths()
    {
        CollectionAssert.AreEqual(new[] { Path.Combine(directory, "PGR.exe") },
            GameProcessService.GetExecutablePaths(directory, GameType.Punish));
    }

    [TestMethod]
    public async Task TracksAndStopsExternallyStartedPunishGame()
    {
        var path = GameProcessService.GetExecutablePaths(directory, GameType.Punish).Single();
        var game = Start(path);
        await Task.Delay(1200);
        var context = await CreateContextAsync(gameType: GameType.Punish);
        Assert.IsTrue(context.RuntimeState.IsRunning);
        Assert.IsTrue(context.GetGameTime() >= TimeSpan.FromSeconds(1));
        Assert.IsTrue(context.RuntimeState.TotalTime >= TimeSpan.FromSeconds(1));
        Assert.IsFalse(await context.StartGameAsync());
        Assert.IsTrue(await context.StopGameAsync());
        Assert.IsTrue(game.HasExited);
        Assert.IsFalse(context.RuntimeState.IsRunning);
        Assert.AreEqual(TimeSpan.Zero, context.GetGameTime());
        var saved = await context.GameLocalConfig.GetConfigAsync(GameLocalSettingName.GameRunTotalTime);
        Assert.AreEqual((long)context.RuntimeState.TotalTime.TotalSeconds, long.Parse(saved!));
    }

    [TestMethod]
    public async Task PunishScanAndStopExcludeOtherInstallationsWavesAndCustomLaunchers()
    {
        var paths = GameProcessService.GetExecutablePaths(directory, GameType.Punish);
        var otherPaths = GameProcessService.GetExecutablePaths(Path.Combine(directory, "other"), GameType.Punish);
        var other = Start(otherPaths.Single());
        var waves = Start(Paths()[1]);
        var launcher = Start(Path.Combine(directory, "mod-loader.exe"));
        var context = await CreateContextAsync(gameType: GameType.Punish);
        Assert.IsFalse(context.RuntimeState.IsRunning);
        Assert.IsFalse(await context.StopGameAsync());
        var game = Start(paths.Single());
        await context.SynchronizeGameProcessAsync();
        Assert.IsTrue(context.RuntimeState.IsRunning);
        Assert.IsTrue(await context.StopGameAsync());
        Assert.IsTrue(game.HasExited);
        Assert.IsFalse(other.HasExited);
        Assert.IsFalse(waves.HasExited);
        Assert.IsFalse(launcher.HasExited);
    }

    private async Task<TestContext> CreateContextAsync(string? settingsPath = null, GameType gameType = GameType.Waves)
    {
        var context = new TestContext(gameType)
        {
            GamerConfigPath = settingsPath ?? Path.Combine(directory, "settings", Guid.NewGuid().ToString("N")),
            HttpClientService = new HttpClientService(),
            GameEventPublisher = new GameEventPublisher(),
            SystemEventPublisher = new SystemEventPublisher(),
        };
        contexts.Add(context);
        var settings = new GameLocalConfig(Path.Combine(context.GamerConfigPath, "Settings.bat"));
        await settings.SaveConfigAsync(GameLocalSettingName.GameLauncherBassFolder, directory);
        await context.InitAsync();
        return context;
    }

    private static async Task DisposeContextAsync(TestContext context)
    {
        // 生产上下文为应用级单例，测试必须停止其后台计时器再删除独立临时目录。
        var type = typeof(KuroGameContextBaseV2);
        (type.GetField("gameRunTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context)
            as System.Timers.Timer)?.Dispose();
        var gate = (SemaphoreSlim)type.GetField("_gameProcessLock", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context)!;
        await gate.WaitAsync();
        gate.Release();
        await context.ProgressState.DisposeAsync();
        await ((GameEventPublisher)context.GameEventPublisher).DisposeAsync();
        (context.Logger.ILogger as IDisposable)?.Dispose();
        context.HttpClientService.HttpClient.Dispose();
        context.HttpClientService.GameDownloadClient.Dispose();
        context.CDNSpeedTester._client.Dispose();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        while (!condition())
            await Task.Delay(50, timeout.Token);
    }

    private sealed class TestContext(GameType gameType = GameType.Waves) : KuroGameContextBaseV2(
        new KuroGameApiConfig { GameExeName = gameType == GameType.Punish ? "PGR.exe" : "Wuthering Waves.exe" },
        "runtime-test", "runtime-test", new Breaker(), new GrayExtension.GrayOpenService())
    {
        public override bool IsBunle => false;
        public override bool SupportsPackageType => false;
        public override string GameContextNameKey => "runtime-test";
        public override GameType GameType => gameType;
        public override Type ContextType => GetType();
    }

    private sealed class Breaker : IIoCircuitBreaker
    {
        public bool TryAcquire() => true;
        public void Release() { }
    }

    private string[] Paths() => GameProcessService.GetExecutablePaths(directory, GameType.Waves);

    private Process Start(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path))
            File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"), path);
        // 保持一个无子进程、无窗口的测试进程，绝不启动或结束真实游戏。
        var process = Process.Start(new ProcessStartInfo(path, "/D /Q /K")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        processes.Add(process);
        Assert.IsFalse(process.WaitForExit(100), "Fixture executable unexpectedly exited.");
        return process;
    }
}
