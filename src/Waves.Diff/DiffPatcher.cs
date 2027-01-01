using System.Text;

namespace Waves.Diff;

public static class DiffPatcher
{
    public static DiffPatchInfo Inspect(string diffFile)
    {
        using var stream = OpenRead(diffFile, false);
        string magic = ReadMagic(stream);
        if (magic == "HDIFF19&")
        {
            var head = Hdiff19Head.Parse(stream, diffFile);
            var nested = SingleDiffDispatcher.Inspect(stream, head.SingleDiffStart, head.SingleDiffEnd);
            return BuildHdiff19Info(head, nested);
        }
        var single = SingleDiffDispatcher.Inspect(stream, 0, stream.Length);
        return BuildSingleInfo(single);
    }

    public static async Task<DiffPatchInfo> InspectAsync(
        string diffFile,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = OpenRead(diffFile, true);
        string magic = await ReadMagicAsync(stream, cancellationToken).ConfigureAwait(false);
        if (magic == "HDIFF19&")
        {
            var head = await Hdiff19Head.ParseAsync(diffFile, cancellationToken).ConfigureAwait(false);
            var nested = await SingleDiffDispatcher
                .InspectAsync(stream, head.SingleDiffStart, head.SingleDiffEnd, cancellationToken)
                .ConfigureAwait(false);
            return BuildHdiff19Info(head, nested);
        }
        var single = await SingleDiffDispatcher
            .InspectAsync(stream, 0, stream.Length, cancellationToken)
            .ConfigureAwait(false);
        return BuildSingleInfo(single);
    }

    public static void Patch(
        string? oldPath,
        string diffFile,
        string newPath,
        DiffPatchOptions? options = null,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var opts = options ?? DiffPatchOptions.Default;
        opts.Validate();
        string magic = ReadMagic(diffFile);
        if (magic == "HDIFF19&")
            Hdiff19Patcher.Patch(oldPath ?? "", diffFile, newPath, onProgress, cancellationToken, opts);
        else
            PatchFile(oldPath ?? "", diffFile, newPath, opts, onProgress, cancellationToken);
    }

    public static async Task PatchAsync(
        string? oldPath,
        string diffFile,
        string newPath,
        DiffPatchOptions? options = null,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var opts = options ?? DiffPatchOptions.Default;
        opts.Validate();
        string magic = await ReadMagicAsync(diffFile, cancellationToken).ConfigureAwait(false);
        if (magic == "HDIFF19&")
            await Hdiff19Patcher
                .PatchAsync(oldPath ?? "", diffFile, newPath, onProgress, cancellationToken, opts)
                .ConfigureAwait(false);
        else
            await PatchFileAsync(oldPath ?? "", diffFile, newPath, opts, onProgress, cancellationToken)
                .ConfigureAwait(false);
    }

    public static void PatchDirectory(
        string oldPath,
        string diffFile,
        string newPath,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    ) =>
        PatchDirectory(
            oldPath,
            diffFile,
            newPath,
            DiffPatchOptions.Default,
            onProgress,
            cancellationToken
        );

    public static void PatchDirectory(
        string oldPath,
        string diffFile,
        string newPath,
        DiffPatchOptions options,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        ValidateDirectoryMagic(ReadMagic(diffFile));
        Hdiff19Patcher.Patch(oldPath, diffFile, newPath, onProgress, cancellationToken, options);
    }

    public static Task PatchDirectoryAsync(
        string oldPath,
        string diffFile,
        string newPath,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    ) =>
        PatchDirectoryAsync(
            oldPath,
            diffFile,
            newPath,
            DiffPatchOptions.Default,
            onProgress,
            cancellationToken
        );

    public static async Task PatchDirectoryAsync(
        string oldPath,
        string diffFile,
        string newPath,
        DiffPatchOptions options,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        ValidateDirectoryMagic(
            await ReadMagicAsync(diffFile, cancellationToken).ConfigureAwait(false)
        );
        await Hdiff19Patcher
            .PatchAsync(oldPath, diffFile, newPath, onProgress, cancellationToken, options)
            .ConfigureAwait(false);
    }

    public static void PatchFile(
        string oldFile,
        string diffFile,
        string newFile,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    ) =>
        PatchFile(oldFile, diffFile, newFile, DiffPatchOptions.Default, onProgress, cancellationToken);

    public static void PatchFile(
        string oldFile,
        string diffFile,
        string newFile,
        DiffPatchOptions options,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        bool inPlace = PrepareSingleFileTarget(oldFile, diffFile, newFile, options, out string writePath);
        try
        {
            DiffSpeedMeter? speed = onProgress is null ? null : new();
            SingleDiffDispatcher.Info info;
            using (Stream oldStream = string.IsNullOrEmpty(oldFile) ? Stream.Null : OpenRead(oldFile, false))
            using (var diffStream = OpenRead(diffFile, false))
            {
                info = SingleDiffDispatcher.Inspect(diffStream, 0, diffStream.Length);
                ValidateOldSize(info, oldStream);
                using var output = OpenWrite(writePath, false, info.IsVcdiff, info.NewSize);
                SingleDiffDispatcher.Patch(
                    info,
                    diffStream,
                    diffFile,
                    0,
                    diffStream.Length,
                    oldStream,
                    output,
                    onProgress == null
                        ? null
                        : bytes => onProgress(FileProgress(info.NewSize, bytes, false, speed!, newFile)),
                    cancellationToken,
                    verifyChecksum: (options.Checksums & DiffChecksumValidation.New) != 0
                );
                cancellationToken.ThrowIfCancellationRequested();
                output.Flush();
            }
            if (inPlace)
                File.Move(writePath, Path.GetFullPath(newFile), overwrite: true);
            if (onProgress is not null)
                onProgress(FileProgress(info.NewSize, info.NewSize, true, speed!, newFile));
        }
        catch
        {
            if (inPlace)
                TryDeleteFile(writePath);
            throw;
        }
    }

    /// <summary>异步文件 I/O 并支持协作式取消；解压与差分变换在 CPU 上执行。</summary>
    public static Task PatchFileAsync(
        string oldFile,
        string diffFile,
        string newFile,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    ) =>
        PatchFileAsync(oldFile, diffFile, newFile, DiffPatchOptions.Default, onProgress, cancellationToken);

    public static async Task PatchFileAsync(
        string oldFile,
        string diffFile,
        string newFile,
        DiffPatchOptions options,
        Action<DiffProgress>? onProgress = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        options.Validate();
        bool inPlace = PrepareSingleFileTarget(oldFile, diffFile, newFile, options, out string writePath);
        try
        {
            DiffSpeedMeter? speed = onProgress is null ? null : new();
            SingleDiffDispatcher.Info info;
            await using (Stream oldStream = string.IsNullOrEmpty(oldFile) ? Stream.Null : OpenRead(oldFile, true))
            await using (var diffStream = OpenRead(diffFile, true))
            {
                info = await SingleDiffDispatcher
                    .InspectAsync(diffStream, 0, diffStream.Length, cancellationToken)
                    .ConfigureAwait(false);
                ValidateOldSize(info, oldStream);
                await using var output = OpenWrite(writePath, true, info.IsVcdiff, info.NewSize);
                await SingleDiffDispatcher
                    .PatchAsync(
                        info,
                        diffStream,
                        diffFile,
                        0,
                        diffStream.Length,
                        oldStream,
                        output,
                        onProgress == null
                            ? null
                            : bytes => onProgress(FileProgress(info.NewSize, bytes, false, speed!, newFile)),
                        cancellationToken,
                        verifyChecksum: (options.Checksums & DiffChecksumValidation.New) != 0
                    )
                    .ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            if (inPlace)
                File.Move(writePath, Path.GetFullPath(newFile), overwrite: true);
            if (onProgress is not null)
                onProgress(FileProgress(info.NewSize, info.NewSize, true, speed!, newFile));
        }
        catch
        {
            if (inPlace)
                TryDeleteFile(writePath);
            throw;
        }
    }

    private static DiffPatchInfo BuildHdiff19Info(Hdiff19Head head, SingleDiffDispatcher.Info nested) =>
        new()
        {
            Format = DiffPatchFormat.Hdiff19,
            NestedFormat = nested.Format,
            CompressType = head.CompressType,
            ChecksumType = head.ChecksumType,
            OldSize = head.OldRefSize,
            NewSize = head.NewRefSize,
            OldPathIsDir = head.OldPathIsDir,
            NewPathIsDir = head.NewPathIsDir,
            OldPathCount = head.OldPathCount,
            NewPathCount = head.NewPathCount,
            OldRefFileCount = head.OldRefFileCount,
            NewRefFileCount = head.NewRefFileCount,
            SamePairCount = head.SamePairCount,
            CopySize = head.CopySize,
            OldRefSize = head.OldRefSize,
            NewRefSize = head.NewRefSize,
            StepMemSize = nested.StepMemSize,
        };

    private static DiffPatchInfo BuildSingleInfo(SingleDiffDispatcher.Info info) =>
        new()
        {
            Format = info.Format,
            CompressType = info.Compression,
            OldSize = info.OldSize,
            NewSize = info.NewSize,
            OldPathIsDir = false,
            NewPathIsDir = false,
            StepMemSize = info.StepMemSize,
            MaxSourceWindowSize = info.MaxSourceWindowSize,
            MaxTargetWindowSize = info.MaxTargetWindowSize,
            IsGoogleVcdiff = info.IsGoogleVcdiff,
            IsHdiffzVcdiff = info.IsHdiffzVcdiff,
        };

    private static DiffProgress FileProgress(
        ulong total,
        ulong done,
        bool completed,
        DiffSpeedMeter speed,
        string? filePath
    ) =>
        new()
        {
            Stage = completed ? DiffPatchStage.Completed : DiffPatchStage.Patching,
            FileTotalCount = 1,
            PatchedFileCount = completed ? 1UL : 0,
            PatchingFileCurrentSize = done,
            PatchingFileTotalSize = total,
            PatchedCurrentBytes = done,
            PatchTotalBytes = total,
            SpeedValue = speed.Sample(done, completed),
            CurrentFilePath = filePath,
        };

    private static void ValidateOldSize(SingleDiffDispatcher.Info info, Stream old)
    {
        if (info.OldSize.HasValue && (ulong)old.Length != info.OldSize.Value)
            throw new DiffPatchException(DiffErrorCode.DataSizeMismatch, "Old file length differs from the patch header.");
    }

    private static bool PrepareSingleFileTarget(
        string oldFile,
        string diffFile,
        string newFile,
        DiffPatchOptions options,
        out string writePath
    )
    {
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        string fullDiff = Path.GetFullPath(diffFile);
        string fullNew = Path.GetFullPath(newFile);

        if (string.Equals(fullNew, fullDiff, comparison))
            throw new DiffPatchException(DiffErrorCode.PathError, "The file output must differ from the patch file.", newFile);

        if (!string.IsNullOrEmpty(oldFile))
        {
            string fullOld = Path.GetFullPath(oldFile);
            if (string.Equals(fullOld, fullDiff, comparison))
                throw new DiffPatchException(DiffErrorCode.PathError, "The old file must differ from the patch file.", oldFile);

            if (string.Equals(fullNew, fullOld, comparison))
            {
                if (!options.Overwrite)
                    throw new DiffPatchException(DiffErrorCode.PathError, "Output path already exists and overwrite is disabled.", newFile);
                if (Directory.Exists(fullNew))
                    throw new DiffPatchException(DiffErrorCode.PathError, "Cannot overwrite a directory with a single-file patch.", newFile);
                writePath = fullNew + ".hdiff." + Guid.NewGuid().ToString("N") + ".tmp";
                return true;
            }
        }

        if (Directory.Exists(fullNew))
            throw new DiffPatchException(DiffErrorCode.PathError, "Cannot overwrite a directory with a single-file patch.", newFile);

        if (!options.Overwrite && File.Exists(fullNew))
            throw new DiffPatchException(DiffErrorCode.PathError, "Output file already exists and overwrite is disabled.", newFile);

        string? parent = Path.GetDirectoryName(fullNew);
        if (!string.IsNullOrEmpty(parent))
            Directory.CreateDirectory(parent);

        writePath = fullNew;
        return false;
    }

    internal static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static FileStream OpenRead(string path, bool asyncIo) =>
        new(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            4096,
            FileOptions.RandomAccess | (asyncIo ? FileOptions.Asynchronous : FileOptions.None)
        );

    private static FileStream OpenWrite(string path, bool asyncIo, bool allowRead, ulong expectedSize = 64 * 1024) =>
        new(
            path,
            FileMode.Create,
            allowRead ? FileAccess.ReadWrite : FileAccess.Write,
            FileShare.None,
            (int)Math.Clamp(expectedSize, 1UL, 64UL * 1024),
            (allowRead ? FileOptions.RandomAccess : FileOptions.SequentialScan)
                | (asyncIo ? FileOptions.Asynchronous : FileOptions.None)
        );

    private static void ValidateDirectoryMagic(string magic)
    {
        if (magic == "HDIFF19&")
            return;
        if (magic is "HDIFF13&" or "HDIFFSF2" or "BSDIFF40" or "ENDSLEY/"
            || (magic.Length >= 4 && magic[0] == '\xD6' && magic[1] == '\xC3' && magic[2] == '\xC4'))
            throw new NotSupportedException("Use PatchFile for a standalone file patch.");
        throw new DiffPatchException(DiffErrorCode.DirDiffInfoError, "Expected an HDIFF19 directory patch.");
    }

    private static async Task<string> ReadMagicAsync(Stream stream, CancellationToken ct)
    {
        long saved = stream.Position;
        var buffer = new byte[8];
        int read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        stream.Position = saved;
        return Encoding.Latin1.GetString(buffer, 0, read);
    }

    private static string ReadMagic(Stream stream)
    {
        long saved = stream.Position;
        Span<byte> buffer = stackalloc byte[8];
        int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        stream.Position = saved;
        return Encoding.Latin1.GetString(buffer[..read]);
    }

    private static async Task<string> ReadMagicAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            1,
            FileOptions.Asynchronous
        );
        return await ReadMagicAsync(stream, ct).ConfigureAwait(false);
    }

    private static string ReadMagic(string path)
    {
        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            4096
        );
        return ReadMagic(stream);
    }
}
