using System.Runtime.InteropServices;
using Waves.Core.Common;

namespace Project.Test;

[TestClass]
public sealed class NativeProcessSnapshotTests
{
    private static readonly DateTime CreatedUtc = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static int HeaderLength => Marshal.SizeOf<ProcessScan.SystemProcessInformationHeader>();

    [TestMethod]
    public void PrefixLayoutMatchesSystemInformerWindows10And11Definitions()
    {
        Assert.AreEqual(0, Offset<ProcessScan.SystemProcessInformationHeader>("NextEntryOffset"));
        Assert.AreEqual(32, Offset<ProcessScan.SystemProcessInformationHeader>("CreateTime"));
        Assert.AreEqual(56, Offset<ProcessScan.SystemProcessInformationHeader>("ImageName"));
        Assert.AreEqual(IntPtr.Size == 8 ? 80 : 68,
            Offset<ProcessScan.SystemProcessInformationHeader>("UniqueProcessId"));
        Assert.AreEqual(IntPtr.Size == 8 ? 88 : 72, HeaderLength);
        Assert.AreEqual(IntPtr.Size == 8 ? 8 : 4, Offset<ProcessScan.NativeUnicodeString>("Buffer"));
        Assert.AreEqual(IntPtr.Size == 8 ? 16 : 8, Marshal.SizeOf<ProcessScan.NativeUnicodeString>());
        Assert.AreEqual(IntPtr.Size, Offset<ProcessScan.SystemProcessIdInformationHeader>("ImageName"));
        Assert.AreEqual(IntPtr.Size == 8 ? 24 : 12, Marshal.SizeOf<ProcessScan.SystemProcessIdInformationHeader>());
    }

    [TestMethod]
    public void ReadsImageNameAndCreationTimeFromTheSystemSnapshot()
    {
        const string name = "Client-Win64-Shipping.exe";
        WithBuffer(HeaderLength + name.Length * sizeof(char), (data, buffer) =>
        {
            var entry = Header(1234);
            entry.ImageName = new()
            {
                Buffer = IntPtr.Add(buffer, HeaderLength),
                Length = (ushort)(name.Length * sizeof(char)),
                MaximumLength = (ushort)(name.Length * sizeof(char)),
            };
            Marshal.StructureToPtr(entry, buffer, false);
            Marshal.Copy(name.ToCharArray(), 0, entry.ImageName.Buffer, name.Length);
            Assert.IsTrue(ProcessScan.TryReadProcessSnapshot(data, buffer, HeaderLength + name.Length * sizeof(char), out var result));
            Assert.AreEqual(1, result.Length);
            Assert.AreEqual(1234u, result[0].Id);
            Assert.AreEqual(name, result[0].ImageName);
            Assert.AreEqual(CreatedUtc, result[0].StartTimeUtc);
        });
    }

    [TestMethod]
    public void NextEntryOffsetSkipsVariableTrailingFieldsAndThreads()
    {
        var nextOffset = HeaderLength + 1024;
        WithBuffer(nextOffset + HeaderLength, (data, buffer) =>
        {
            var first = Header(1234);
            first.NextEntryOffset = (uint)nextOffset;
            Marshal.StructureToPtr(first, buffer, false);
            Marshal.StructureToPtr(Header(5678), IntPtr.Add(buffer, nextOffset), false);
            Assert.IsTrue(ProcessScan.TryReadProcessSnapshot(data, buffer, nextOffset + HeaderLength, out var result));
            CollectionAssert.AreEqual(new uint[] { 1234, 5678 }, result.Select(process => process.Id).ToArray());
        });
    }

    [DataTestMethod]
    [DataRow(1u)]
    [DataRow(uint.MaxValue)]
    public void RejectsInvalidEntryOffsetsWithoutReturningAPartialSnapshot(uint nextOffset)
    {
        WithBuffer(HeaderLength, (data, buffer) =>
        {
            var entry = Header(1234);
            entry.NextEntryOffset = nextOffset;
            Marshal.StructureToPtr(entry, buffer, false);
            Assert.IsFalse(ProcessScan.TryReadProcessSnapshot(data, buffer, HeaderLength, out var result));
            Assert.AreEqual(0, result.Length);
        });
    }

    [DataTestMethod]
    [DataRow("before-buffer")]
    [DataRow("after-buffer")]
    [DataRow("odd-length")]
    [DataRow("exceeds-maximum")]
    public void RejectsInvalidUnicodeStringBounds(string kind)
    {
        WithBuffer(HeaderLength + 4, (data, buffer) =>
        {
            var entry = Header(1234);
            entry.ImageName = new() { Buffer = IntPtr.Add(buffer, HeaderLength), Length = 4, MaximumLength = 4 };
            switch (kind)
            {
                case "before-buffer": entry.ImageName.Buffer = IntPtr.Add(buffer, -2); break;
                case "after-buffer": entry.ImageName.Buffer = IntPtr.Add(buffer, HeaderLength + 2); break;
                case "odd-length": entry.ImageName.Length = 3; break;
                case "exceeds-maximum": entry.ImageName.MaximumLength = 2; break;
            }
            Marshal.StructureToPtr(entry, buffer, false);
            Assert.IsFalse(ProcessScan.TryReadProcessSnapshot(data, buffer, HeaderLength + 4, out var result));
            Assert.AreEqual(0, result.Length);
        });
    }

    [TestMethod]
    public void InvalidCreationTimeKeepsTheProcessWithoutAHandleBasedFallback()
    {
        WithBuffer(HeaderLength, (data, buffer) =>
        {
            var entry = Header(1234);
            entry.CreateTime = long.MaxValue;
            Marshal.StructureToPtr(entry, buffer, false);
            Assert.IsTrue(ProcessScan.TryReadProcessSnapshot(data, buffer, HeaderLength, out var result));
            Assert.AreEqual(1234u, result[0].Id);
            Assert.IsNull(result[0].StartTimeUtc);
        });
    }

    [TestMethod]
    public void RejectsTruncatedOrMissingNativeBuffers()
    {
        Assert.IsFalse(ProcessScan.TryReadProcessSnapshot([], IntPtr.Zero, 0, out _));
        WithBuffer(HeaderLength, (data, buffer) =>
        {
            Assert.IsFalse(ProcessScan.TryReadProcessSnapshot(data, buffer, HeaderLength - 1, out _));
        });
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    public void RejectsNegativeBufferSizes(int length)
    {
        WithBuffer(HeaderLength, (data, buffer) =>
        {
            Assert.IsFalse(ProcessScan.TryReadProcessSnapshot(data, buffer, length, out _));
        });
    }

    [TestMethod]
    public void ExtendedDosPathsMapToTheSameNativePath()
    {
        var path = Path.Combine(Path.GetTempPath(), "game.exe");
        var expected = ProcessScan.TryGetNativePath(path);
        Assert.IsNotNull(expected);
        Assert.IsTrue(expected.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase));
        Assert.AreEqual(expected, ProcessScan.TryGetNativePath(@"\\?\" + path));
        Assert.IsNull(ProcessScan.TryGetNativePath("relative/game.exe"));
    }

    [TestMethod]
    public void NativePathsRoundTripToDosPathsWithoutOpeningTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "游戏目录", "game.exe");
        var nativePath = ProcessScan.TryGetNativePath(path);
        Assert.IsNotNull(nativePath);
        var dosPath = ProcessScan.TryGetDosPath(nativePath);
        Assert.IsNotNull(dosPath);
        Assert.AreEqual(nativePath, ProcessScan.TryGetNativePath(dosPath), true);
        var nativeRoot = ProcessScan.TryGetNativePath(Path.GetPathRoot(path)!);
        Assert.IsNotNull(nativeRoot);
        Assert.IsNull(ProcessScan.TryGetDosPath(nativeRoot.TrimEnd('\\') + "-other-volume\\game.exe"));
    }

    [DataTestMethod]
    [DataRow(@"\??\C:\Games\game.exe", @"C:\Games\game.exe")]
    [DataRow(@"\\?\C:\Games\game.exe", @"C:\Games\game.exe")]
    [DataRow(@"\??\UNC\server\share\game.exe", @"\\server\share\game.exe")]
    [DataRow(@"\Device\Mup\server\share\game.exe", @"\\server\share\game.exe")]
    public void ResolvesNativeDosAndUncPrefixes(string nativePath, string expected)
    {
        Assert.AreEqual(expected, ProcessScan.TryGetDosPath(nativePath));
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow("relative/game.exe")]
    [DataRow(@"\Device\UnknownVolume\game.exe")]
    public void UnmappablePathsDoNotMasqueradeAsDosPaths(string path)
    {
        Assert.IsNull(ProcessScan.TryGetDosPath(path));
    }

    [TestMethod]
    public void FiltersImageNamesInTheSnapshotAndPreservesCaseInsensitiveMatching()
    {
        WithEntries(["unrelated.exe", "client-win64-shipping.EXE", "Wuthering Waves.exe"], (data, address, offsets) =>
        {
            Assert.IsTrue(ProcessScan.TryReadProcessSnapshot(data, address, data.Length, out var result,
                [@"C:\Games\Client\Binaries\Win64\Client-Win64-Shipping.exe", @"C:\Games\Wuthering Waves.exe"]));
            CollectionAssert.AreEqual(new uint[] { 1235, 1236 }, result.Select(process => process.Id).ToArray());
            Assert.AreEqual("client-win64-shipping.EXE", result[0].ImageName);
            Assert.AreEqual(CreatedUtc, result[0].StartTimeUtc);
        });
    }

    [TestMethod]
    public void ThreadlessProcessSnapshotsDoNotMatchRunningGames()
    {
        WithEntries(["Wuthering Waves.exe", "Client-Win64-Shipping.exe"], (data, address, offsets) =>
        {
            var clone = Marshal.PtrToStructure<ProcessScan.SystemProcessInformationHeader>(address);
            clone.NumberOfThreads = 0;
            Marshal.StructureToPtr(clone, address, false);
            // 零线程克隆仍在通用快照中，但不能使游戏进入正在运行状态。
            Assert.IsTrue(ProcessScan.TryReadProcessSnapshot(data, address, data.Length, out var all));
            Assert.AreEqual(2, all.Length);
            Assert.IsTrue(ProcessScan.TryReadProcessSnapshot(data, address, data.Length, out var result,
                [@"C:\Games\Wuthering Waves.exe", @"C:\Games\Client-Win64-Shipping.exe"]));
            CollectionAssert.AreEqual(new uint[] { 1235 }, result.Select(process => process.Id).ToArray());
            Assert.IsTrue(ProcessScan.TryReadProcessSnapshot(data, address, data.Length, out var cloneOnly,
                [@"C:\Games\Wuthering Waves.exe"]));
            Assert.AreEqual(0, cloneOnly.Length);
        });
    }

    [TestMethod]
    public void FilteringDoesNotHideMalformedUnrelatedRecordsOrReturnAPartialSnapshot()
    {
        WithEntries(["Wuthering Waves.exe", "unrelated.exe"], (data, address, offsets) =>
        {
            var badEntry = Header(1235);
            badEntry.ImageName = new() { Buffer = IntPtr.Add(address, -2), Length = 4, MaximumLength = 4 };
            Marshal.StructureToPtr(badEntry, IntPtr.Add(address, offsets[1]), false);
            Assert.IsFalse(ProcessScan.TryReadProcessSnapshot(data, address, data.Length, out var result,
                [@"C:\Games\Wuthering Waves.exe"]));
            Assert.AreEqual(0, result.Length);
        });
    }

    [TestMethod]
    public void RejectsAReportedLengthBeyondTheManagedBuffer()
    {
        WithBuffer(HeaderLength, (data, address) =>
            Assert.IsFalse(ProcessScan.TryReadProcessSnapshot(data, address, data.Length + 1, out _)));
    }

    [TestMethod]
    public void FilteringUnrelatedProcessesDoesNotAllocatePerSnapshotEntry()
    {
        WithEntries(Enumerable.Repeat("background.exe", 512).ToArray(), (data, address, offsets) =>
        {
            string[] paths = [@"C:\Games\Client-Win64-Shipping.exe"];
            for (var i = 0; i < 20; i++)
                Assert.IsTrue(ProcessScan.TryReadProcessSnapshot(data, address, data.Length, out _, paths));
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var valid = true;
            for (var i = 0; i < 100; i++)
            {
                valid &= ProcessScan.TryReadProcessSnapshot(data, address, data.Length, out var result, paths);
                valid &= result.Length == 0;
            }
            var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            Assert.IsTrue(valid);
            Assert.AreEqual(0L, bytes, "无匹配项的快照解析不应随系统进程数量创建对象。");
        });
    }

    private static void WithEntries(string[] names, Action<byte[], IntPtr, int[]> action)
    {
        var offsets = new int[names.Length];
        var length = 0;
        for (var i = 0; i < names.Length; i++)
        {
            offsets[i] = length;
            length += (HeaderLength + names[i].Length * sizeof(char) + 7) & ~7;
        }
        WithBuffer(length, (data, address) =>
        {
            for (var i = 0; i < names.Length; i++)
            {
                var entry = Header(1234 + i);
                entry.NextEntryOffset = i == names.Length - 1 ? 0 : (uint)(offsets[i + 1] - offsets[i]);
                entry.ImageName = new()
                {
                    Buffer = IntPtr.Add(address, offsets[i] + HeaderLength),
                    Length = (ushort)(names[i].Length * sizeof(char)),
                    MaximumLength = (ushort)(names[i].Length * sizeof(char)),
                };
                Marshal.StructureToPtr(entry, IntPtr.Add(address, offsets[i]), false);
                Marshal.Copy(names[i].ToCharArray(), 0, entry.ImageName.Buffer, names[i].Length);
            }
            action(data, address, offsets);
        });
    }

    private static ProcessScan.SystemProcessInformationHeader Header(int id) => new()
    {
        UniqueProcessId = (IntPtr)id,
        NumberOfThreads = 1,
        CreateTime = CreatedUtc.ToFileTimeUtc(),
    };

    private static int Offset<T>(string name) => Marshal.OffsetOf<T>(name).ToInt32();

    private static void WithBuffer(int length, Action<byte[], IntPtr> action)
    {
        var data = GC.AllocateArray<byte>(length, pinned: true);
        action(data, Marshal.UnsafeAddrOfPinnedArrayElement(data, 0));
        GC.KeepAlive(data);
    }
}
