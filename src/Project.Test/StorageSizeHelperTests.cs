using System;
using System.IO;
using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class StorageSizeHelperTests
{
    [TestMethod]
    public void MeasureDirectory_MissingPath_ReturnsZeroAndNotExists()
    {
        var missing = Path.Combine(Path.GetTempPath(), "haiyu-missing-" + Guid.NewGuid().ToString("N"));
        var snapshot = StorageSizeHelper.MeasureDirectory(missing);

        Assert.IsFalse(snapshot.Exists);
        Assert.AreEqual(0, snapshot.Bytes);
        Assert.AreEqual(0, snapshot.FileCount);
    }

    [TestMethod]
    public void MeasureAndCleanDirectory_DeletesUnlockedAndSkipsLockedFile()
    {
        string root = Path.Combine(Path.GetTempPath(), "haiyu-storage-test-" + Guid.NewGuid().ToString("N"));
        string sub = Path.Combine(root, "nested");
        Directory.CreateDirectory(sub);

        string unlockedFile = Path.Combine(sub, "free.bin");
        string lockedFile = Path.Combine(root, "locked.bin");

        File.WriteAllBytes(unlockedFile, new byte[1024]);
        File.WriteAllBytes(lockedFile, new byte[512]);

        try
        {
            var before = StorageSizeHelper.MeasureDirectory(root);
            Assert.IsTrue(before.Exists);
            Assert.AreEqual(2, before.FileCount);
            Assert.AreEqual(1536, before.Bytes);

            DirectoryCleanupResult result;
            using (var lockStream = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                result = StorageSizeHelper.CleanDirectorySafe(root);
            }

            Assert.AreEqual(1, result.DeletedFiles);
            Assert.AreEqual(1024, result.FreedBytes);
            Assert.AreEqual(1, result.SkippedFiles);
            Assert.AreEqual(512, result.RemainingBytes);
            Assert.IsFalse(File.Exists(unlockedFile));
            Assert.IsFalse(Directory.Exists(sub));
            Assert.IsTrue(File.Exists(lockedFile));
        }
        finally
        {
            try
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
            catch { }
        }
    }

    [TestMethod]
    public void FormatByteSize_FormatsExpectedUnits()
    {
        Assert.AreEqual("0 B", StorageSizeHelper.FormatByteSize(-10));
        Assert.AreEqual("512 B", StorageSizeHelper.FormatByteSize(512));
        Assert.AreEqual("1 KB", StorageSizeHelper.FormatByteSize(1024));
        Assert.AreEqual("1.5 MB", StorageSizeHelper.FormatByteSize(1536 * 1024));
        Assert.AreEqual("2 GB", StorageSizeHelper.FormatByteSize(2L * 1024 * 1024 * 1024));
    }
}
