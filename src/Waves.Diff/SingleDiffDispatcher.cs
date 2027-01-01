using System.Buffers;

namespace Waves.Diff;

internal static class SingleDiffDispatcher
{
    internal readonly record struct Info(
        DiffPatchFormat Format,
        ulong NewSize,
        ulong? OldSize,
        string Compression,
        ulong? StepMemSize = null,
        ulong? MaxSourceWindowSize = null,
        ulong? MaxTargetWindowSize = null,
        bool IsGoogleVcdiff = false,
        bool IsHdiffzVcdiff = false
    )
    {
        public bool IsSingleStream => Format == DiffPatchFormat.HdiffSf20;
        public bool IsVcdiff => Format == DiffPatchFormat.Vcdiff;
        public bool IsHdiffNestedSupported => Format is DiffPatchFormat.Hdiff13 or DiffPatchFormat.HdiffSf20;
    }

    public static Info Inspect(Stream diff, long start, long end)
    {
        ValidateRegion(diff, start, end);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(1024);
        try
        {
            diff.Position = start;
            int count = (int)Math.Min(1024, end - start);
            diff.ReadExactly(buffer.AsSpan(0, count));
            return Parse(diff, start, end, buffer, count);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    public static async Task<Info> InspectAsync(Stream diff, long start, long end, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ValidateRegion(diff, start, end);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(1024);
        try
        {
            diff.Position = start;
            int count = (int)Math.Min(1024, end - start);
            await diff.ReadExactlyAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
            return Parse(diff, start, end, buffer, count);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static void ValidateRegion(Stream diff, long start, long end)
    {
        if (start < 0 || end < start || end > diff.Length)
            throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "Single diff region is outside the patch file.");
    }

    private static Info Parse(Stream diff, long start, long end, byte[] buffer, int count)
    {
        var span = buffer.AsSpan(0, count);

        if (BsdiffPatcher.IsBsdiffMagic(span))
        {
            var head = BsdiffPatcher.ParseHead(diff, start, end);
            return new Info(
                head.IsEndsley ? DiffPatchFormat.EndsleyBsdiff43 : DiffPatchFormat.Bsdiff40,
                (ulong)head.NewSize,
                OldSize: null,
                Compression: "bz2"
            );
        }

        if (VcdiffPatcher.IsVcdiffMagic(span))
        {
            var head = VcdiffPatcher.ParseHead(diff, start, end);
            return new Info(
                DiffPatchFormat.Vcdiff,
                (ulong)head.NewSize,
                OldSize: null,
                Compression: head.CompressId == 2 ? "7zXZ" : "",
                MaxSourceWindowSize: (ulong)head.MaxSourceWindowSize,
                MaxTargetWindowSize: (ulong)head.MaxTargetWindowSize,
                IsGoogleVcdiff: head.IsGoogleVersion,
                IsHdiffzVcdiff: head.IsHdiffzTag
            );
        }

        var cursor = new ByteCursor(buffer, 0, count);
        string format;
        try
        {
            format = cursor.ReadUntil((byte)'&');
        }
        catch (InvalidDataException ex)
        {
            throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "Unrecognized single diff format header.", innerException: ex);
        }

        if (format is not ("HDIFF13" or "HDIFFSF20"))
            throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, $"Single diff format '{format}' is not supported.");

        string compression = cursor.ReadUntil(0);
        ulong newSize = cursor.Unpack(0).Value;
        ulong oldSize = cursor.Unpack(0).Value;
        if (newSize > long.MaxValue || oldSize > long.MaxValue)
            throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "Single diff sizes exceed the stream position range.");

        if (format == "HDIFFSF20")
        {
            _ = cursor.Unpack(0); // 覆盖区计数
            ulong stepMemSize = cursor.Unpack(0).Value;
            return new Info(DiffPatchFormat.HdiffSf20, newSize, oldSize, compression, StepMemSize: stepMemSize);
        }
        return new Info(DiffPatchFormat.Hdiff13, newSize, oldSize, compression);
    }

    public static void Patch(
        Info info,
        Stream diff,
        string name,
        long start,
        long end,
        Stream old,
        Stream output,
        Action<ulong>? progress,
        CancellationToken ct,
        bool verifyChecksum = true
    )
    {
        switch (info.Format)
        {
            case DiffPatchFormat.HdiffSf20:
                HdiffSf20Patcher.Patch(diff, name, start, end, old, output, progress, ct);
                break;
            case DiffPatchFormat.Hdiff13:
                Hdiff13Patcher.Patch(diff, name, start, end, old, output, progress, ct);
                break;
            case DiffPatchFormat.Bsdiff40:
            case DiffPatchFormat.EndsleyBsdiff43:
                BsdiffPatcher.Patch(diff, name, start, end, old, output, progress, ct);
                break;
            case DiffPatchFormat.Vcdiff:
                VcdiffPatcher.Patch(diff, name, start, end, old, output, verifyChecksum, progress, ct);
                break;
            default:
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, $"Unsupported diff format: {info.Format}.");
        }
    }

    public static Task PatchAsync(
        Info info,
        Stream diff,
        string name,
        long start,
        long end,
        Stream old,
        Stream output,
        Action<ulong>? progress,
        CancellationToken ct,
        bool verifyChecksum = true
    ) => info.Format switch
    {
        DiffPatchFormat.HdiffSf20 => HdiffSf20Patcher.PatchAsync(diff, name, start, end, old, output, progress, ct),
        DiffPatchFormat.Hdiff13 => Hdiff13Patcher.PatchAsync(diff, name, start, end, old, output, progress, ct),
        DiffPatchFormat.Bsdiff40 or DiffPatchFormat.EndsleyBsdiff43 => BsdiffPatcher.PatchAsync(diff, name, start, end, old, output, progress, ct),
        DiffPatchFormat.Vcdiff => VcdiffPatcher.PatchAsync(diff, name, start, end, old, output, verifyChecksum, progress, ct),
        _ => throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, $"Unsupported diff format: {info.Format}."),
    };
}
