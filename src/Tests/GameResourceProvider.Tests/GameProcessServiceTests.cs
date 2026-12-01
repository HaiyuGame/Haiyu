using System.Diagnostics;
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

    [TestInitialize]
    public void Initialize()
    {
        directory = Path.Combine(Path.GetTempPath(), "Haiyu force quit tests " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
    }

    [TestCleanup]
    public void Cleanup()
    {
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
