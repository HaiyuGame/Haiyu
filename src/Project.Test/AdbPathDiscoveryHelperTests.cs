using System;
using System.IO;
using System.Linq;
using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class AdbPathDiscoveryHelperTests
{
    [TestMethod]
    public void BuildCandidatePaths_IncludesPathEntriesStripsQuotesAndDeduplicates()
    {
        string pathEnv = $"\"C:\\Tools\\Adb\"{Path.PathSeparator}c:\\tools\\adb{Path.PathSeparator}  {Path.PathSeparator}D:\\Android";
        var candidates = AdbPathDiscoveryHelper.BuildCandidatePaths(
            pathEnv: pathEnv,
            localAppData: @"C:\Users\Alice\AppData\Local",
            userProfile: @"C:\Users\Alice"
        );

        Assert.AreEqual(1, candidates.Count(p => p.Equals(@"C:\Tools\Adb\adb.exe", StringComparison.OrdinalIgnoreCase)));
        Assert.IsTrue(candidates.Any(p => p.Equals(@"D:\Android\adb.exe", StringComparison.OrdinalIgnoreCase)));
        Assert.AreEqual(
            1,
            candidates.Count(p => p.Equals(@"C:\Users\Alice\AppData\Local\Android\Sdk\platform-tools\adb.exe", StringComparison.OrdinalIgnoreCase))
        );
    }

    [TestMethod]
    public void FindFirstExistingAdb_ReturnsFirstMatchOrNull()
    {
        string[] list = [@"C:\missing\adb.exe", @"D:\hit1\adb.exe", @"E:\hit2\adb.exe"];

        string? found = AdbPathDiscoveryHelper.FindFirstExistingAdb(
            candidatePaths: list,
            fileExists: p => p.StartsWith(@"D:\", StringComparison.OrdinalIgnoreCase)
                || p.StartsWith(@"E:\", StringComparison.OrdinalIgnoreCase)
        );
        string? none = AdbPathDiscoveryHelper.FindFirstExistingAdb(
            candidatePaths: list,
            fileExists: _ => false
        );

        Assert.AreEqual(@"D:\hit1\adb.exe", found);
        Assert.IsNull(none);
    }
}
