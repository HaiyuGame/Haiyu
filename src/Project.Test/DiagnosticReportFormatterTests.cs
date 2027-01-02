using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class DiagnosticReportFormatterTests
{
    [TestMethod]
    public void RedactUserPaths_ReplacesBackslashAndForwardSlashCaseInsensitively()
    {
        string input = @"Log: C:\Users\Alice\AppData\Local\Haiyu and c:/users/alice/Documents/test.txt";
        string redacted = DiagnosticReportFormatter.RedactUserPaths(input, @"C:\Users\Alice");

        Assert.IsFalse(redacted.Contains("Alice", System.StringComparison.OrdinalIgnoreCase));
        Assert.AreEqual(@"Log: %USERPROFILE%\AppData\Local\Haiyu and %USERPROFILE%/Documents/test.txt", redacted);
    }

    [TestMethod]
    public void BuildReport_FormatsOnlineAndOfflineStatesAndRedactsPaths()
    {
        var onlineInput = new DiagnosticReportInput(
            AppVersion: "1.6.1",
            OsDescription: "Windows 11",
            ProcessArchitecture: "X64",
            FrameworkDescription: ".NET 11.0",
            WindowsAppSdkVersion: "1.7.0",
            RunType: "AOT",
            SatoriGc: false,
            WebViewRuntime: "Evergreen",
            DesktopLifeOnline: true,
            DesktopLifePid: 1234,
            DesktopLifeUptimeSeconds: 125,
            DesktopLifeWorkingSetBytes: 64 * 1024 * 1024,
            DesktopLifeManagedHeapBytes: 16 * 1024 * 1024,
            ActiveTransferCount: 1,
            RunningGameCount: 1,
            ActiveGameKeys: ["WavesMain"],
            ActiveTaskCount: 2,
            IsCloudQueueing: true,
            IsAbiRunning: false,
            WebCacheBytes: 10 * 1024 * 1024,
            MusicCacheBytes: 20 * 1024 * 1024,
            WallpaperCacheBytes: 5 * 1024 * 1024,
            AppLogsBytes: 1024
        );

        string online = DiagnosticReportFormatter.BuildReport(onlineInput, @"C:\Users\Tester");
        Assert.IsTrue(online.Contains("【Haiyu 诊断报告】"));
        Assert.IsTrue(online.Contains("PID 1234"));
        Assert.IsTrue(online.Contains("WavesMain"));
        Assert.IsTrue(online.Contains("云鸣潮排队：是"));
        Assert.IsTrue(online.Contains("64 MB"));

        var offlineInput = onlineInput with
        {
            DesktopLifeOnline = false,
            ActiveGameKeys = [],
            IsCloudQueueing = false,
            WebViewRuntime = @"C:\Users\Tester\wv2",
        };
        string offline = DiagnosticReportFormatter.BuildReport(offlineInput, @"C:\Users\Tester");
        Assert.IsTrue(offline.Contains("离线 / 未响应"));
        Assert.IsTrue(offline.Contains("%USERPROFILE%\\wv2"));
        Assert.IsFalse(offline.Contains("Tester"));
    }
}
