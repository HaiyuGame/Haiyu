using System.Buffers;
using System.Buffers.Binary;
using Waves.Diff.Checksums;
using Waves.Diff.Codecs;

namespace Waves.Diff;

/// <summary>
/// HDIFF19 容器编排（hpatchz.exe sub_14000DF50 / sub_1400059C0 / sub_140004530）。
/// 支持全部四种 oldPathIsDir/newPathIsDir 组合、空 oldPath、禁覆盖模式、
/// 可插拔解压算法，以及可选的库洛断点续写与容错语义。
/// </summary>
internal sealed class Hdiff19Patcher
{
    private readonly string _oldRoot;
    private readonly bool _isEmptyOldRoot;
    private readonly string _diffFile;
    private readonly string _newRoot;
    private readonly string _writeRoot;
    private readonly string? _stagingRoot;
    private readonly bool _inPlaceFile;
    private readonly DiffPatchOptions _options;
    private readonly Action<DiffProgress>? _onProgress;
    private readonly CancellationToken _ct;
    private readonly Hdiff19Head _head;
    private readonly IChecksum _checksumProto;
    private readonly DirData _dir;

    private Hdiff19Patcher(
        string oldRoot,
        string diffFile,
        string newRoot,
        Action<DiffProgress>? onProgress,
        CancellationToken ct,
        Hdiff19Head? head = null,
        byte[]? dirData = null,
        DiffPatchOptions? options = null
    )
    {
        _diffFile = diffFile;
        _options = options ?? DiffPatchOptions.Default;
        _options.Validate();
        _onProgress = onProgress;
        _ct = ct;
        _isEmptyOldRoot = string.IsNullOrEmpty(oldRoot);
        _oldRoot = _isEmptyOldRoot
            ? ""
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(oldRoot));
        _newRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(newRoot));
        _head = head ?? Hdiff19Head.Parse(diffFile);

        ValidateRootPaths();

        bool samePath = !_isEmptyOldRoot && PathComparer.Equals(_oldRoot, _newRoot);
        if (samePath)
        {
            if (_head.NewPathIsDir)
            {
                string parent =
                    Path.GetDirectoryName(_newRoot)
                    ?? throw new DiffPatchException(DiffErrorCode.PathError, "In-place output requires a non-volume directory.", _newRoot);
                _stagingRoot = Path.Combine(
                    parent,
                    "." + Path.GetFileName(_newRoot) + ".hdiff." + Guid.NewGuid().ToString("N")
                );
                _writeRoot = _stagingRoot;
            }
            else
            {
                _inPlaceFile = true;
                _stagingRoot = _newRoot + ".hdiff." + Guid.NewGuid().ToString("N") + ".tmp";
                _writeRoot = _stagingRoot;
            }
        }
        else
        {
            _writeRoot = _newRoot;
        }

        _checksumProto = ChecksumFactory.Create(_head.ChecksumType);
        try
        {
            if (_checksumProto.Size != (int)_head.ChecksumByteSize)
                throw new DiffPatchException(
                    DiffErrorCode.ChecksumSetError,
                    $"{diffFile}：校验字节长度 {_head.ChecksumByteSize} != {_head.ChecksumType} 的 {_checksumProto.Size}。"
                );
            _dir = DirData.Parse(dirData ?? LoadDirData(), _head, diffFile);
            if (
                SumSizes(_dir.OldRefSizeList) != _head.OldRefSize
                || SumSizes(_dir.NewRefSizeList) != _head.NewRefSize
            )
                throw new DiffPatchException(
                    DiffErrorCode.LoadDirDataError,
                    "Directory reference sizes differ from header totals."
                );
            ValidateRootPathEntries();
        }
        catch
        {
            _checksumProto.Dispose();
            throw;
        }
    }

    private void ValidateRootPaths()
    {
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        string fullDiff = Path.GetFullPath(_diffFile);
        if (string.Equals(_newRoot, fullDiff, comparison))
            throw new DiffPatchException(DiffErrorCode.PathError, "Output path must differ from the patch file.", _newRoot);
        if (!_isEmptyOldRoot && string.Equals(_oldRoot, fullDiff, comparison))
            throw new DiffPatchException(DiffErrorCode.PathError, "Old path must differ from the patch file.", _oldRoot);

        bool targetExistsFile = File.Exists(_newRoot);
        bool targetExistsDir = Directory.Exists(_newRoot);

        if (!_options.Overwrite && (targetExistsFile || targetExistsDir))
            throw new DiffPatchException(DiffErrorCode.PathError, "Output path already exists and overwrite is disabled.", _newRoot);

        if (_head.NewPathIsDir && targetExistsFile)
            throw new DiffPatchException(DiffErrorCode.PathError, "Cannot overwrite an existing file with a directory patch.", _newRoot);
        if (!_head.NewPathIsDir && targetExistsDir)
            throw new DiffPatchException(DiffErrorCode.PathError, "Cannot overwrite an existing directory with a file patch.", _newRoot);

        if (_isEmptyOldRoot)
        {
            if (_head.OldRefSize != 0 || _head.SamePairCount != 0)
                throw new DiffPatchException(DiffErrorCode.PathError, "Empty oldPath is only valid when the patch has no old references or same pairs.");
        }
        else if (_head.OldPathIsDir)
        {
            if (!Directory.Exists(_oldRoot))
                throw new DiffPatchException(DiffErrorCode.PathError, $"Old path must be an existing directory: {_oldRoot}", _oldRoot);
        }
        else
        {
            if (!File.Exists(_oldRoot))
                throw new DiffPatchException(DiffErrorCode.PathError, $"Old path must be an existing file: {_oldRoot}", _oldRoot);
        }
    }

    private void ValidateRootPathEntries()
    {
        if (!_head.OldPathIsDir)
        {
            if (_dir.OldPaths.Length > 1 || (_dir.OldPaths.Length == 1 && _dir.OldPaths[0].Length != 0))
                throw new DiffPatchException(DiffErrorCode.LoadDirDataError, "File-root oldPath must contain at most one empty path entry.");
        }
        if (!_head.NewPathIsDir)
        {
            if (_dir.NewPaths.Length != 1 || _dir.NewPaths[0].Length != 0)
                throw new DiffPatchException(DiffErrorCode.LoadDirDataError, "File-root newPath must contain a single empty path entry.");
        }
    }

    private string ResolveOldPath(string relative) =>
        _head.OldPathIsDir ? Path.Combine(_oldRoot, relative) : _oldRoot;

    private string ResolveOutputPath(string root, string relative) =>
        _head.NewPathIsDir ? Path.Combine(root, relative) : root;

    private static ulong SumSizes(ulong[] sizes)
    {
        ulong total = 0;
        foreach (ulong size in sizes)
        {
            if (size > long.MaxValue || size > (ulong)long.MaxValue - total)
                throw new DiffPatchException(DiffErrorCode.LoadDirDataError, "Directory reference size overflow.");
            total += size;
        }
        return total;
    }

    public static void Patch(
        string oldRoot,
        string diffFile,
        string newRoot,
        Action<DiffProgress>? onProgress,
        CancellationToken ct,
        DiffPatchOptions? options = null
    )
    {
        ct.ThrowIfCancellationRequested();
        new Hdiff19Patcher(oldRoot, diffFile, newRoot, onProgress, ct, options: options)
            .RunAsync(false)
            .GetAwaiter()
            .GetResult();
    }

    public static async Task PatchAsync(
        string oldRoot,
        string diffFile,
        string newRoot,
        Action<DiffProgress>? onProgress,
        CancellationToken ct,
        DiffPatchOptions? options = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var head = await Hdiff19Head.ParseAsync(diffFile, ct).ConfigureAwait(false);
        var data = await LoadDirDataAsync(diffFile, head, ct).ConfigureAwait(false);
        await new Hdiff19Patcher(oldRoot, diffFile, newRoot, onProgress, ct, head, data, options)
            .RunAsync(true)
            .ConfigureAwait(false);
    }

    private const int BufferSize = 128 * 1024;
    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static FileStream OpenRead(string path, bool asyncIo) =>
        new(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read,
                BufferSize = 1,
                Options =
                    FileOptions.SequentialScan
                    | (asyncIo ? FileOptions.Asynchronous : FileOptions.None),
            }
        );

    private static FileStream OpenWrite(string path, bool asyncIo) =>
        new(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Create,
                Access = FileAccess.Write,
                Share = FileShare.None,
                BufferSize = 64 * 1024,
                Options =
                    FileOptions.SequentialScan
                    | (asyncIo ? FileOptions.Asynchronous : FileOptions.None),
            }
        );

    private static FileStream OpenResume(string path, bool asyncIo) =>
        new(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                BufferSize = 64 * 1024,
                Options =
                    FileOptions.RandomAccess
                    | (asyncIo ? FileOptions.Asynchronous : FileOptions.None),
            }
        );

    private static string TemporaryPath(string path) =>
        path + ".hdiff." + Guid.NewGuid().ToString("N") + ".tmp";

    private byte[] LoadDirData()
    {
        _ct.ThrowIfCancellationRequested();
        using var fs = OpenRead(_diffFile, false);
        using var region = new RegionStream(fs, _head.DirDataStart, _head.DirDataFileSize);
        var raw = new byte[checked((int)_head.DirDataRawSize)];
        if (_head.DirDataCompSize == 0)
        {
            region.ReadExactly(raw);
            return raw;
        }
        using var ds = DecompressorFactory.Create(_head.CompressType, region, raw.Length);
        int done = 0;
        while (done < raw.Length)
        {
            _ct.ThrowIfCancellationRequested();
            int n = ds.Read(raw, done, Math.Min(BufferSize, raw.Length - done));
            if (n == 0)
                throw new DiffPatchException(DiffErrorCode.LoadDirDataError, $"{_diffFile}：dirData 解压长度与声明不符。");
            done += n;
        }
        if (ds.ReadByte() != -1)
            throw new DiffPatchException(DiffErrorCode.LoadDirDataError, $"{_diffFile}：dirData 解压长度与声明不符。");
        return raw;
    }

    private static async Task<byte[]> LoadDirDataAsync(
        string path,
        Hdiff19Head head,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var file = OpenRead(path, true);
        using var region = new RegionStream(file, head.DirDataStart, head.DirDataFileSize);
        var raw = new byte[checked((int)head.DirDataRawSize)];
        using Stream decoded =
            head.DirDataCompSize == 0
                ? region
                : DecompressorFactory.Create(head.CompressType, region, raw.Length);
        for (int offset = 0; offset < raw.Length; )
        {
            int count = Math.Min(BufferSize, raw.Length - offset);
            int n = await decoded.ReadAsync(raw.AsMemory(offset, count), ct).ConfigureAwait(false);
            if (n == 0)
                throw new DiffPatchException(DiffErrorCode.LoadDirDataError, $"{path}：dirData 解压长度与声明不符。");
            offset += n;
        }
        var tail = new byte[1];
        if (await decoded.ReadAsync(tail, ct).ConfigureAwait(false) != 0)
            throw new DiffPatchException(DiffErrorCode.LoadDirDataError, $"{path}：dirData 解压长度与声明不符。");
        return raw;
    }

    private async Task RunAsync(bool asyncIo)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        var pendingRenames = new List<(string Temp, string Final)>();
        bool anyHashMismatch = false;
        string? firstMismatchMessage = null;
        try
        {
            if (ShouldValidate(DiffChecksumValidation.Diff))
                await VerifyDiffSelfChecksumAsync(buffer, asyncIo).ConfigureAwait(false);
            var (oldRefPaths, missingOldRefs) = ResolveOldRefPaths();
            if (ShouldValidate(DiffChecksumValidation.Old))
                await VerifyOldRefChecksumAsync(oldRefPaths, missingOldRefs, buffer, asyncIo).ConfigureAwait(false);

            SingleDiffDispatcher.Info singleInfo;
            using (var headerStream = OpenRead(_diffFile, asyncIo))
                singleInfo = asyncIo
                    ? await SingleDiffDispatcher
                        .InspectAsync(headerStream, _head.SingleDiffStart, _head.SingleDiffEnd, _ct)
                        .ConfigureAwait(false)
                    : SingleDiffDispatcher.Inspect(
                        headerStream,
                        _head.SingleDiffStart,
                        _head.SingleDiffEnd
                    );
            if (!singleInfo.IsHdiffNestedSupported)
                throw new DiffPatchException(
                    DiffErrorCode.DirDiffInfoError,
                    $"HDIFF19 nested diff format '{singleInfo.Format}' is not supported."
                );
            if (
                singleInfo.OldSize != _head.OldRefSize
                || singleInfo.NewSize != _head.NewRefSize
                || (
                    singleInfo.Compression.Length != 0
                    && singleInfo.Compression != _head.CompressType
                )
            )
                throw new DiffPatchException(
                    DiffErrorCode.DirDiffInfoError,
                    "Nested diff sizes or compression differ from the directory header."
                );

            var unchangedOutputs = new bool[_dir.NewPaths.Length];
            var refSpecs = new (string Path, string Relative, ulong Size, ulong Hash)[_dir.NewRefList.Length];
            for (int i = 0; i < refSpecs.Length; i++)
            {
                string relative = _dir.NewPaths[(int)_dir.NewRefList[i]];
                refSpecs[i] = (
                    ResolveOutputPath(_writeRoot, relative),
                    relative,
                    _dir.NewRefSizeList[i],
                    _dir.NewRefHashList[i]
                );
            }

            var fileNodes = new bool[_dir.NewPaths.Length];
            foreach (var idx in _dir.NewRefList)
                fileNodes[(int)idx] = true;
            foreach (var (ni, _) in _dir.SamePairs)
            {
                if (fileNodes[(int)ni])
                    throw new DiffPatchException(
                        DiffErrorCode.LoadDirDataError,
                        "Duplicate output index in newRef and samePair."
                    );
                fileNodes[(int)ni] = true;
            }
            var tracker = new ProgressTracker(
                (ulong)(_dir.NewRefList.Length + _dir.SamePairs.Length),
                _head.NewRefSize + _head.CopySize,
                _onProgress
            );

            var oldRefSet = new HashSet<string>(PathComparer);
            for (int i = 0; i < oldRefPaths.Length; i++)
                if (!missingOldRefs[i])
                    oldRefSet.Add(oldRefPaths[i]);
            foreach (var (_, oi) in _dir.SamePairs)
                oldRefSet.Add(ResolveOldPath(_dir.OldPaths[(int)oi]));

            if (_head.NewPathIsDir)
                Directory.CreateDirectory(_writeRoot);
            else
            {
                string? parent = Path.GetDirectoryName(_writeRoot);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);
            }

            for (int i = 0; i < _dir.NewPaths.Length; i++)
            {
                _ct.ThrowIfCancellationRequested();
                string relative = _dir.NewPaths[i];
                string full = ResolveOutputPath(_writeRoot, relative);
                bool isDirectory =
                    _head.NewPathIsDir && (relative.EndsWith(Path.DirectorySeparatorChar) || relative.Length == 0);
                if (fileNodes[i])
                {
                    if (isDirectory)
                        throw new DiffPatchException(DiffErrorCode.LoadDirDataError, "File index refers to a directory path.");
                    string? parent = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);
                }
                else if (isDirectory)
                {
                    Directory.CreateDirectory(full);
                }
                else
                {
                    // sub_140005090：未被引用的且不以分隔符结尾的路径视为空文件。
                    string? parent = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(parent))
                        Directory.CreateDirectory(parent);
                    string writePath = oldRefSet.Contains(full) ? TemporaryPath(full) : full;
                    if (writePath != full)
                        pendingRenames.Add((writePath, full));
                    using var empty = OpenWrite(writePath, asyncIo);
                }
            }

            using var copyChecksum = _checksumProto.New();
            ulong copiedBytes = 0;
            bool skippedAnySamePair = false;
            foreach (var (ni, oi) in _dir.SamePairs)
            {
                _ct.ThrowIfCancellationRequested();
                string oldRel = _dir.OldPaths[(int)oi];
                string newRel = _dir.NewPaths[(int)ni];
                string src = ResolveOldPath(oldRel);
                string dst = ResolveOutputPath(_writeRoot, newRel);
                if (!File.Exists(src))
                {
                    if (_options.SkipMissingSamePairSources)
                    {
                        skippedAnySamePair = true;
                        tracker.BeginFile(0, newRel);
                        tracker.EndFile();
                        continue;
                    }
                    throw new FileNotFoundException($"{_diffFile}：samePair 旧文件缺失：{src}", src);
                }

                using var input = OpenRead(src, asyncIo);
                long remain = input.Length;
                tracker.BeginFile((ulong)remain, newRel);
                string? writePath = null;
                FileStream? output = null;
                try
                {
                    bool unchanged = PathComparer.Equals(
                        src,
                        ResolveOutputPath(_newRoot, newRel)
                    );
                    unchangedOutputs[(int)ni] = unchanged;
                    if (!unchanged)
                    {
                        writePath = oldRefSet.Contains(dst) ? TemporaryPath(dst) : dst;
                        if (writePath != dst)
                            pendingRenames.Add((writePath, dst));
                        output = OpenWrite(writePath, asyncIo);
                    }
                    while (remain > 0)
                    {
                        _ct.ThrowIfCancellationRequested();
                        int n = (int)Math.Min(buffer.Length, remain);
                        if (asyncIo)
                            await input
                                .ReadExactlyAsync(buffer.AsMemory(0, n), _ct)
                                .ConfigureAwait(false);
                        else
                            input.ReadExactly(buffer.AsSpan(0, n));
                        if (ShouldValidate(DiffChecksumValidation.Copy))
                            copyChecksum.Update(buffer.AsSpan(0, n));
                        if (output != null)
                        {
                            if (asyncIo)
                                await output
                                    .WriteAsync(buffer.AsMemory(0, n), _ct)
                                    .ConfigureAwait(false);
                            else
                                output.Write(buffer, 0, n);
                        }
                        remain -= n;
                        copiedBytes = checked(copiedBytes + (ulong)n);
                        tracker.Chunk((ulong)n);
                    }
                }
                finally
                {
                    if (output != null)
                    {
                        if (asyncIo)
                            await output.DisposeAsync().ConfigureAwait(false);
                        else
                            output.Dispose();
                    }
                }
                tracker.EndFile();
            }
            if (!skippedAnySamePair && copiedBytes != _head.CopySize)
                throw new DiffPatchException(DiffErrorCode.DataSizeMismatch, $"{_diffFile}：samePair 总长度与声明不符。");
            if (ShouldValidate(DiffChecksumValidation.Copy))
                VerifyChecksum(
                    copyChecksum.Finish(),
                    _head.Checksums[2],
                    DiffErrorCode.CopyChecksumError,
                    "copyData(samePair) 校验失败"
                );

            using (
                var oldStream = new ConcatFileStream(
                    oldRefPaths,
                    _dir.OldRefSizeList.Select(s => checked((long)s)).ToArray(),
                    asyncIo,
                    _options.MaxOpenOldFiles,
                    missingOldRefs
                )
            )
            using (var diffStream = OpenRead(_diffFile, asyncIo))
            {
                using var newWriter = new MultiFileStreamWriter(
                    refSpecs,
                    _checksumProto.New(),
                    tracker,
                    _diffFile,
                    oldRefSet,
                    pendingRenames,
                    asyncIo,
                    _ct,
                    validateFiles: (_options.Checksums & DiffChecksumValidation.New) != 0,
                    validateGlobal: ShouldValidate(DiffChecksumValidation.New),
                    resumePartialOutputs: _options.ResumePartialOutputs && _stagingRoot == null,
                    continueOnHashMismatch: _options.ContinueOnPerFileHashMismatch
                );
                if (asyncIo)
                    await SingleDiffDispatcher
                        .PatchAsync(
                            singleInfo,
                            diffStream,
                            _diffFile,
                            _head.SingleDiffStart,
                            _head.SingleDiffEnd,
                            oldStream,
                            newWriter,
                            null,
                            _ct
                        )
                        .ConfigureAwait(false);
                else
                    SingleDiffDispatcher.Patch(
                        singleInfo,
                        diffStream,
                        _diffFile,
                        _head.SingleDiffStart,
                        _head.SingleDiffEnd,
                        oldStream,
                        newWriter,
                        null,
                        _ct
                    );
                newWriter.Finish();
                anyHashMismatch = newWriter.HasPerFileHashMismatch;
                firstMismatchMessage = newWriter.FirstMismatchMessage;
                if (ShouldValidate(DiffChecksumValidation.New))
                    VerifyChecksum(
                        newWriter.AggregateChecksum(),
                        _head.Checksums[1],
                        DiffErrorCode.NewRefChecksumError,
                        "newRefData 校验失败"
                    );
            }

            if (anyHashMismatch)
                throw new DiffPatchException(
                    DiffErrorCode.NewRefChecksumError,
                    firstMismatchMessage ?? $"{_diffFile}：新引用文件校验失败。"
                );

            _ct.ThrowIfCancellationRequested();
            tracker.Committing();
            _ct.ThrowIfCancellationRequested();
            foreach (var (temp, final) in pendingRenames)
                File.Move(temp, final, true);
            CommitStagedOutput(unchangedOutputs);
            DeleteObsoleteOldFilesIfRequested();
            ApplyExecuteBits();
            tracker.Complete();
        }
        finally
        {
            _checksumProto.Dispose();
            ArrayPool<byte>.Shared.Return(buffer);
            CleanupStaging();
            foreach (var (temp, _) in pendingRenames)
                TryDeleteFile(temp);
        }
    }

    private bool ShouldValidate(DiffChecksumValidation flag) =>
        _checksumProto.Size != 0 && (_options.Checksums & flag) != 0;

    private void CommitStagedOutput(bool[] unchangedOutputs)
    {
        if (_stagingRoot == null)
            return;
        if (_inPlaceFile)
        {
            File.Move(_stagingRoot, _newRoot, overwrite: true);
            return;
        }
        for (int i = 0; i < _dir.NewPaths.Length; i++)
        {
            string relative = _dir.NewPaths[i];
            string target = ResolveOutputPath(_newRoot, relative);
            if (relative.Length == 0 || relative.EndsWith(Path.DirectorySeparatorChar))
                Directory.CreateDirectory(target);
            else if (!unchangedOutputs[i])
            {
                string? parent = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(parent))
                    Directory.CreateDirectory(parent);
                File.Move(ResolveOutputPath(_stagingRoot, relative), target, true);
            }
        }
    }

    private void DeleteObsoleteOldFilesIfRequested()
    {
        if (!_options.DeleteObsoleteOldFiles || _stagingRoot == null || _inPlaceFile
            || !_head.OldPathIsDir || !_head.NewPathIsDir)
            return;

        var newSet = new HashSet<string>(_dir.NewPaths, PathComparer);
        for (int i = _dir.OldPaths.Length - 1; i >= 0; i--)
        {
            string relative = _dir.OldPaths[i];
            if (relative.Length == 0 || newSet.Contains(relative))
                continue;
            string full = Path.Combine(_newRoot, relative);
            if (relative.EndsWith(Path.DirectorySeparatorChar))
            {
                if (Directory.Exists(full) && !Directory.EnumerateFileSystemEntries(full).Any())
                    TryDeleteDirectory(full, recursive: false);
            }
            else if (File.Exists(full))
            {
                TryDeleteFile(full);
            }
        }
    }

    private void CleanupStaging()
    {
        if (_stagingRoot == null)
            return;
        if (_inPlaceFile)
        {
            if (File.Exists(_stagingRoot))
                TryDeleteFile(_stagingRoot);
            return;
        }
        ValidateStagingPath(_stagingRoot, _newRoot);
        if (Directory.Exists(_stagingRoot))
            TryDeleteDirectory(_stagingRoot, recursive: true);
    }

    internal static void ValidateStagingPath(string stagingRoot, string newRoot)
    {
        if (
            !PathComparer.Equals(
                Path.GetDirectoryName(stagingRoot),
                Path.GetDirectoryName(newRoot)
            )
            || !stagingRoot.StartsWith(
                Path.Combine(
                    Path.GetDirectoryName(newRoot)!,
                    "." + Path.GetFileName(newRoot) + ".hdiff."
                ),
                OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal
            )
        )
            throw new InvalidOperationException("Unexpected staging directory.");
    }

    internal static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void TryDeleteDirectory(string path, bool recursive)
    {
        try
        {
            Directory.Delete(path, recursive);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private (string[] Paths, bool[] Missing) ResolveOldRefPaths()
    {
        var paths = new string[_dir.OldRefList.Length];
        var missing = new bool[_dir.OldRefList.Length];
        for (int i = 0; i < paths.Length; i++)
        {
            _ct.ThrowIfCancellationRequested();
            string p = ResolveOldPath(_dir.OldPaths[(int)_dir.OldRefList[i]]);
            var info = new FileInfo(p);
            if (!info.Exists)
            {
                if (_options.AllowMissingOldRefFiles)
                {
                    paths[i] = p;
                    missing[i] = true;
                    continue;
                }
                throw new FileNotFoundException($"{_diffFile}：旧引用文件缺失：{p}", p);
            }
            if (info.Length != (long)_dir.OldRefSizeList[i])
                throw new DiffPatchException(
                    DiffErrorCode.DataSizeMismatch,
                    $"{_diffFile}：旧引用文件 {p} 大小 {info.Length} != 差分声明 {_dir.OldRefSizeList[i]}。",
                    p
                );
            paths[i] = p;
        }
        return (paths, missing);
    }

    /// <summary>checksum[3]：整个差分文件去掉 checksum[3] 自身槽位的校验（sub_140003480 语义）。</summary>
    private async ValueTask VerifyDiffSelfChecksumAsync(byte[] buffer, bool asyncIo)
    {
        using var cs = _checksumProto.New();
        int size = (int)_head.ChecksumByteSize;
        long skipStart = _head.ChecksumAreaStart + 3L * size;
        long skipEnd = _head.ChecksumAreaStart + 4L * size;
        using var fs = OpenRead(_diffFile, asyncIo);
        for (int region = 0; region < 2; region++)
        {
            fs.Position = region == 0 ? 0 : skipEnd;
            long remain = region == 0 ? skipStart : fs.Length - skipEnd;
            while (remain > 0)
            {
                _ct.ThrowIfCancellationRequested();
                int n = (int)Math.Min(buffer.Length, remain);
                if (asyncIo)
                    await fs.ReadExactlyAsync(buffer.AsMemory(0, n), _ct).ConfigureAwait(false);
                else
                    fs.ReadExactly(buffer.AsSpan(0, n));
                cs.Update(buffer.AsSpan(0, n));
                remain -= n;
            }
        }
        VerifyChecksum(cs.Finish(), _head.Checksums[3], DiffErrorCode.DiffChecksumError, "差分文件自校验失败");
    }

    /// <summary>checksum[0]：旧引用数据拼接流整体校验。</summary>
    private async ValueTask VerifyOldRefChecksumAsync(
        string[] oldRefPaths,
        bool[] missingOldRefs,
        byte[] buffer,
        bool asyncIo
    )
    {
        using var cs = _checksumProto.New();
        for (int i = 0; i < oldRefPaths.Length; i++)
        {
            _ct.ThrowIfCancellationRequested();
            if (missingOldRefs[i])
            {
                long remain = (long)_dir.OldRefSizeList[i];
                Array.Clear(buffer);
                while (remain > 0)
                {
                    int chunk = (int)Math.Min(buffer.Length, remain);
                    cs.Update(buffer.AsSpan(0, chunk));
                    remain -= chunk;
                }
                continue;
            }
            using var fs = OpenRead(oldRefPaths[i], asyncIo);
            while (true)
            {
                _ct.ThrowIfCancellationRequested();
                int n = asyncIo
                    ? await fs.ReadAsync(buffer.AsMemory(), _ct).ConfigureAwait(false)
                    : fs.Read(buffer, 0, buffer.Length);
                if (n == 0)
                    break;
                cs.Update(buffer.AsSpan(0, n));
            }
        }
        VerifyChecksum(cs.Finish(), _head.Checksums[0], DiffErrorCode.OldRefChecksumError, "oldRefData(旧文件) 校验失败");
    }

    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage(Justification = "仅 Unix 生效的 File.SetUnixFileMode 无法在 Windows 上执行")]
    private void ApplyExecuteBits()
    {
        if (!OperatingSystem.IsWindows())
        {
            foreach (var idx in _dir.NewExecuteList)
                File.SetUnixFileMode(
                    ResolveOutputPath(_newRoot, _dir.NewPaths[(int)idx]),
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                );
        }
    }

    private void VerifyChecksum(byte[] actual, byte[] expected, DiffErrorCode errorCode, string what)
    {
        if (!actual.AsSpan().SequenceEqual(expected))
            throw new DiffPatchException(
                errorCode,
                $"{_diffFile}：{what}（实际 {Convert.ToHexString(actual)} != 期望 {Convert.ToHexString(expected)}）。"
            );
    }

    /// <summary>按 newRefSizeList 切分写出 newRef 流；支持断点续写与单文件校验失败继续语义。</summary>
    internal sealed class MultiFileStreamWriter : Stream
    {
        private readonly (string Path, string Relative, ulong Size, ulong Hash)[] _specs;
        private readonly IChecksum _global;
        private readonly IChecksum _perFile;
        private readonly bool _validateFiles;
        private readonly bool _validateGlobal;
        private readonly bool _combineFadler;
        private readonly bool _resumePartialOutputs;
        private readonly bool _continueOnHashMismatch;
        private readonly ProgressTracker _tracker;
        private readonly string _diffName;
        private readonly HashSet<string> _oldRefSet;
        private readonly List<(string Temp, string Final)> _pendingRenames;
        private FileStream? _current;
        private int _index;
        private long _writtenInFile;
        private long _existingLength;
        private bool _positionedForWrite;
        private readonly bool _asyncIo;
        private readonly CancellationToken _ct;

        public bool HasPerFileHashMismatch { get; private set; }
        public string? FirstMismatchMessage { get; private set; }

        public MultiFileStreamWriter(
            (string Path, string Relative, ulong Size, ulong Hash)[] specs,
            IChecksum checksum,
            ProgressTracker tracker,
            string diffName,
            HashSet<string> oldRefSet,
            List<(string Temp, string Final)> pendingRenames,
            bool asyncIo,
            CancellationToken ct,
            bool validateFiles,
            bool validateGlobal,
            bool resumePartialOutputs,
            bool continueOnHashMismatch
        )
        {
            _validateFiles = validateFiles;
            _validateGlobal = validateGlobal;
            _resumePartialOutputs = resumePartialOutputs;
            _continueOnHashMismatch = continueOnHashMismatch;
            _specs = specs;
            _asyncIo = asyncIo;
            _ct = ct;
            _global = checksum;
            _perFile = new Fadler64();
            _combineFadler = validateFiles && validateGlobal && checksum is Fadler64;
            _tracker = tracker;
            _diffName = diffName;
            _oldRefSet = oldRefSet;
            _pendingRenames = pendingRenames;
        }

        public byte[] AggregateChecksum() => _global.Finish();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        private void OpenCurrentFile()
        {
            if (_index >= _specs.Length)
                throw new DiffPatchException(DiffErrorCode.DataSizeMismatch, $"{_diffName}：newRef 流超出 newRefSizeList 总量。");
            var (path, relative, size, _) = _specs[_index];
            if (size > long.MaxValue)
                throw new DiffPatchException(DiffErrorCode.DataSizeMismatch, $"{_diffName}：newRef 文件尺寸越界。");
            string? parent = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            _existingLength = 0;
            _positionedForWrite = true;
            string openPath = path;
            bool isTemp = _oldRefSet.Contains(path);
            if (isTemp)
            {
                openPath = TemporaryPath(path);
                _pendingRenames.Add((openPath, path));
            }

            if (_resumePartialOutputs && !isTemp && File.Exists(path))
            {
                long existing = new FileInfo(path).Length;
                if (existing <= (long)size)
                {
                    _current = OpenResume(path, _asyncIo);
                    _existingLength = existing;
                    _positionedForWrite = existing == 0;
                }
                else
                {
                    _current = OpenWrite(path, _asyncIo);
                }
            }
            else
            {
                _current = OpenWrite(openPath, _asyncIo);
            }

            _perFile.Reset();
            _writtenInFile = 0;
            _tracker.BeginFile(size, relative);
        }

        private void FinishEmptyFiles()
        {
            while (_current == null && _index < _specs.Length && _specs[_index].Size == 0)
            {
                _ct.ThrowIfCancellationRequested();
                OpenCurrentFile();
                CloseCurrentFile();
            }
        }

        public override void Write(byte[] buffer, int offset, int count) =>
            Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                _ct.ThrowIfCancellationRequested();
                FinishEmptyFiles();
                if (_current == null)
                    OpenCurrentFile();
                int n = (int)Math.Min(buffer.Length, (long)_specs[_index].Size - _writtenInFile);
                if (_writtenInFile < _existingLength)
                {
                    int skipLen = (int)Math.Min(n, _existingLength - _writtenInFile);
                    ReadAndAccountExisting(skipLen);
                    buffer = buffer[skipLen..];
                    continue;
                }
                if (!_positionedForWrite)
                {
                    _current!.Position = _writtenInFile;
                    _positionedForWrite = true;
                }
                _current!.Write(buffer[..n]);
                AccountWrite(buffer[..n]);
                buffer = buffer[n..];
            }
        }

        public override Task WriteAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken
        ) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask WriteAsync(
            ReadOnlyMemory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            while (!buffer.IsEmpty)
            {
                _ct.ThrowIfCancellationRequested();
                cancellationToken.ThrowIfCancellationRequested();
                FinishEmptyFiles();
                if (_current == null)
                    OpenCurrentFile();
                int n = (int)Math.Min(buffer.Length, (long)_specs[_index].Size - _writtenInFile);
                if (_writtenInFile < _existingLength)
                {
                    int skipLen = (int)Math.Min(n, _existingLength - _writtenInFile);
                    await ReadAndAccountExistingAsync(skipLen, cancellationToken).ConfigureAwait(false);
                    buffer = buffer[skipLen..];
                    continue;
                }
                if (!_positionedForWrite)
                {
                    _current!.Position = _writtenInFile;
                    _positionedForWrite = true;
                }
                await _current!.WriteAsync(buffer[..n], cancellationToken).ConfigureAwait(false);
                AccountWrite(buffer.Span[..n]);
                buffer = buffer[n..];
            }
        }

        private void ReadAndAccountExisting(int count)
        {
            byte[] tmp = ArrayPool<byte>.Shared.Rent(Math.Min(count, 64 * 1024));
            try
            {
                _current!.Position = _writtenInFile;
                int left = count;
                while (left > 0)
                {
                    int want = Math.Min(tmp.Length, left);
                    _current.ReadExactly(tmp.AsSpan(0, want));
                    AccountWrite(tmp.AsSpan(0, want));
                    left -= want;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(tmp);
            }
        }

        private async ValueTask ReadAndAccountExistingAsync(int count, CancellationToken ct)
        {
            byte[] tmp = ArrayPool<byte>.Shared.Rent(Math.Min(count, 64 * 1024));
            try
            {
                _current!.Position = _writtenInFile;
                int left = count;
                while (left > 0)
                {
                    int want = Math.Min(tmp.Length, left);
                    await _current.ReadExactlyAsync(tmp.AsMemory(0, want), ct).ConfigureAwait(false);
                    AccountWrite(tmp.AsSpan(0, want));
                    left -= want;
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(tmp);
            }
        }

        private void AccountWrite(ReadOnlySpan<byte> data)
        {
            if (_validateFiles)
                _perFile.Update(data);
            if (_validateGlobal && !_combineFadler)
                _global.Update(data);
            _writtenInFile += data.Length;
            _tracker.Chunk((ulong)data.Length);
            if (_writtenInFile == (long)_specs[_index].Size)
                CloseCurrentFile();
        }

        private void CloseCurrentFile()
        {
            _current!.Dispose();
            _current = null;
            var expected = _specs[_index].Hash;
            Span<byte> hash = stackalloc byte[8];
            if (_validateFiles)
                _perFile.Finish(hash);
            if (_validateFiles && BinaryPrimitives.ReadUInt64LittleEndian(hash) != expected)
            {
                string message =
                    $"{_diffName}：新引用文件 {_specs[_index].Path} 校验失败"
                    + $"（实际 {Convert.ToHexString(hash)} != 期望 0x{expected:X16}）。";
                if (_continueOnHashMismatch)
                {
                    HasPerFileHashMismatch = true;
                    FirstMismatchMessage ??= message;
                }
                else
                {
                    throw new DiffPatchException(
                        DiffErrorCode.NewRefChecksumError,
                        message,
                        _specs[_index].Path
                    );
                }
            }
            if (_combineFadler)
                ((Fadler64)_global).Append((Fadler64)_perFile, (ulong)_writtenInFile);
            _index++;
            _tracker.EndFile();
        }

        public void Finish()
        {
            FinishEmptyFiles();
            if (_current != null || _index != _specs.Length)
                throw new DiffPatchException(
                    DiffErrorCode.DataSizeMismatch,
                    $"{_diffName}：newRef 流未写满 newRefSizeList 总量。"
                );
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _current?.Dispose();
                _global.Dispose();
                _perFile.Dispose();
            }
            base.Dispose(disposing);
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>六字段进度聚合与节流上报（对齐 hpatchz 共享内存写入时机）。</summary>
    internal sealed class ProgressTracker
    {
        private readonly Action<DiffProgress>? _onProgress;
        private readonly ulong _fileTotal;
        private readonly ulong _totalBytes;
        private ulong _patchedFiles;
        private ulong _fileSize;
        private ulong _fileDone;
        private ulong _globalDone;
        private ulong _sinceLastReport;
        private string? _currentFilePath;
        private DiffPatchStage _stage;
        private readonly DiffSpeedMeter? _speed;
        private const ulong ReportThreshold = 1 << 20;

        public ProgressTracker(ulong fileTotal, ulong totalBytes, Action<DiffProgress>? onProgress)
        {
            _fileTotal = fileTotal;
            _totalBytes = totalBytes;
            _onProgress = onProgress;
            _speed = onProgress is null ? null : new DiffSpeedMeter();
        }

        public void BeginFile(ulong size, string? relativePath = null)
        {
            _fileSize = size;
            _fileDone = 0;
            _currentFilePath = relativePath;
            Report();
        }

        public void Chunk(ulong bytes)
        {
            _fileDone += bytes;
            _globalDone += bytes;
            _sinceLastReport += bytes;
            if (_sinceLastReport >= ReportThreshold)
                Report();
        }

        public void EndFile()
        {
            _patchedFiles++;
            Report();
        }

        public void Committing()
        {
            _stage = DiffPatchStage.Committing;
            Report();
        }

        public void Complete()
        {
            _stage = DiffPatchStage.Completed;
            Report();
        }

        private void Report()
        {
            _sinceLastReport = 0;
            _onProgress?.Invoke(
                new DiffProgress
                {
                    Stage = _stage,
                    PatchedFileCount = _patchedFiles,
                    FileTotalCount = _fileTotal,
                    PatchingFileCurrentSize = _fileDone,
                    PatchingFileTotalSize = _fileSize,
                    PatchedCurrentBytes = _globalDone,
                    PatchTotalBytes = _totalBytes,
                    SpeedValue = _speed?.Sample(
                        _globalDone,
                        _stage == DiffPatchStage.Completed
                    ) ?? 0,
                    CurrentFilePath = _currentFilePath,
                }
            );
        }
    }
}
