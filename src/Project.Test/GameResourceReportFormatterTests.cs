using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public class GameResourceReportFormatterTests
{
    [TestMethod]
    public void ScanGameResourceSizes_NullOrMissingPaths_ReturnsZero()
    {
        var (gameSize, prodSize) = GameResourceReportFormatter.ScanGameResourceSizes(
            null,
            Path.Combine(Path.GetTempPath(), $"haiyu_missing_{Guid.NewGuid():N}")
        );

        Assert.AreEqual(0L, gameSize);
        Assert.AreEqual(0L, prodSize);
    }

    [TestMethod]
    public void ScanGameResourceSizes_ExcludesProdSubfolderIgnoringCaseAndTrailingSlash()
    {
        var root = Path.Combine(Path.GetTempPath(), $"haiyu_res_{Guid.NewGuid():N}");
        var subDir = Path.Combine(root, "Client");
        var prodDir = Path.Combine(root, "Preload");
        try
        {
            Directory.CreateDirectory(subDir);
            Directory.CreateDirectory(prodDir);
            File.WriteAllBytes(Path.Combine(root, "root.bin"), new byte[100]);
            File.WriteAllBytes(Path.Combine(subDir, "pak.bin"), new byte[250]);
            File.WriteAllBytes(Path.Combine(prodDir, "patch.bin"), new byte[400]);

            var prodWithDifferentCaseAndSlash = prodDir.ToUpperInvariant() + Path.DirectorySeparatorChar;
            var (gameSize, prodSize) = GameResourceReportFormatter.ScanGameResourceSizes(
                root + Path.DirectorySeparatorChar,
                prodWithDifferentCaseAndSlash
            );

            Assert.AreEqual(350L, gameSize);
            Assert.AreEqual(400L, prodSize);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [TestMethod]
    public void FormatReport_IncludesSizesAndHandlesMissingVersions()
    {
        var summary = new GameResourceReportData(
            ContextName: "WavesV2",
            InstallPath: @"D:\Games\WutheringWaves",
            GameSizeBytes: 2L * 1024 * 1024 * 1024,
            PreloadSizeBytes: 512L * 1024 * 1024,
            DlssVersion: "3.7.10",
            DlssGVersion: " ",
            XessVersion: null
        );

        var report = GameResourceReportFormatter.FormatReport(summary);

        StringAssert.Contains(report, "WavesV2");
        StringAssert.Contains(report, @"D:\Games\WutheringWaves");
        StringAssert.Contains(report, "本体占用: 2 GB");
        StringAssert.Contains(report, "预下载占用: 512 MB");
        StringAssert.Contains(report, "总计占用: 2.5 GB");
        StringAssert.Contains(report, "DLSS: 3.7.10");
        StringAssert.Contains(report, "DLSS 帧生成 (DLSS-G): 未检测到");
        StringAssert.Contains(report, "XeSS: 未检测到");
    }
}
