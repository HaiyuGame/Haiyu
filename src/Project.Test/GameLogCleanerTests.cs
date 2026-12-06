using System.Diagnostics;
using Waves.Core.Services;

namespace Project.Test;

[TestClass]
public class GameLogCleanerTests
{
    private string _root = null!;
    private string _game = null!;
    private LoggerService _logger = null!;

    [TestInitialize]
    public void Setup()
    {
        _root = Directory.CreateTempSubdirectory("haiyu-log-cleaner-").FullName;
        _game = Path.Combine(_root, "game");
        Directory.CreateDirectory(_game);
        _logger = new LoggerService();
        _logger.InitLogger(Path.Combine(_root, "review.log"), Serilog.RollingInterval.Infinite);
    }

    [TestCleanup]
    public void Cleanup()
    {
        (_logger.ILogger as IDisposable)?.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    [TestMethod]
    public async Task LockedChildDoesNotPreventCleaningOtherFilesOrDirectories()
    {
        var logs = Path.Combine(_game, "Client", "Saved", "Logs");
        var lockedDirectory = Path.Combine(logs, "locked");
        var freeDirectory = Path.Combine(logs, "free");
        Directory.CreateDirectory(lockedDirectory);
        Directory.CreateDirectory(freeDirectory);
        var locked = Path.Combine(lockedDirectory, "busy.log");
        var free = Path.Combine(logs, "free.log");
        await File.WriteAllTextAsync(locked, "fixture");
        await File.WriteAllTextAsync(free, "fixture");
        using (File.Open(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await GameLogCleaner.CleanAsync(_game, _logger);
            Assert.IsTrue(File.Exists(locked));
            Assert.IsFalse(File.Exists(free));
            Assert.IsFalse(Directory.Exists(freeDirectory));
            Assert.IsTrue(Directory.Exists(logs));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task JunctionAtLogsOrAncestorDoesNotDeleteItsTarget(bool ancestor)
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows junction test");
        var outside = Path.Combine(_root, "outside");
        var destination = ancestor ? Path.Combine(outside, "Logs") : outside;
        Directory.CreateDirectory(destination);
        var sentinel = Path.Combine(destination, "keep.log");
        await File.WriteAllTextAsync(sentinel, "fixture");
        var junction = ancestor
            ? Path.Combine(_game, "Client", "Saved")
            : Path.Combine(_game, "Client", "Saved", "Logs");
        Directory.CreateDirectory(Path.GetDirectoryName(junction)!);
        var start = new ProcessStartInfo("cmd.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("/c");
        start.ArgumentList.Add("mklink");
        start.ArgumentList.Add("/J");
        start.ArgumentList.Add(junction);
        start.ArgumentList.Add(outside);
        using var process = Process.Start(start)!;
        await process.WaitForExitAsync();
        Assert.AreEqual(0, process.ExitCode, await process.StandardError.ReadToEndAsync());
        try
        {
            await GameLogCleaner.CleanAsync(_game, _logger);
            Assert.AreEqual("fixture", await File.ReadAllTextAsync(sentinel));
        }
        finally { Directory.Delete(junction); }
    }
}
