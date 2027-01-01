using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using Waves.Diff.Codecs;

namespace Waves.Diff;

/// <summary>
/// BSDIFF40 与 ENDSLEY/BSDIFF43 解码器，行为对齐 hpatchz.exe（sub_140001B90 / sub_140001DD0 / sub_140002210）。
/// 使用 64 位小端符号-幅值整数与 bzip2 流，并在提前 EOF 时按需补零。
/// </summary>
internal static class BsdiffPatcher
{
    private const int ChunkSize = 64 * 1024;

    internal readonly record struct Head(
        bool IsEndsley,
        long HeaderSize,
        long CtrlSize,
        long DiffSize,
        long NewSize
    );

    public static bool IsBsdiffMagic(ReadOnlySpan<byte> header) =>
        (header.Length >= 8 && header[..8].SequenceEqual("BSDIFF40"u8))
        || (header.Length >= 16 && header[..16].SequenceEqual("ENDSLEY/BSDIFF43"u8));

    public static Head ParseHead(Stream diff, long start, long end)
    {
        long regionSize = end - start;
        if (start < 0 || regionSize < 32 || end > diff.Length)
            throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "BSDIFF: invalid region or header too short.");

        Span<byte> buf = stackalloc byte[32];
        diff.Position = start;
        diff.ReadExactly(buf);

        if (buf[..8].SequenceEqual("BSDIFF40"u8))
        {
            long ctrlSize = ReadOfftIn(buf[8..16]);
            long diffSize = ReadOfftIn(buf[16..24]);
            long newSize = ReadOfftIn(buf[24..32]);
            if (ctrlSize < 0 || diffSize < 0 || newSize < 0
                || ctrlSize > regionSize - 32
                || diffSize > regionSize - 32 - ctrlSize)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "BSDIFF40: header sizes out of bounds.");
            return new Head(false, 32, ctrlSize, diffSize, newSize);
        }

        if (buf[..16].SequenceEqual("ENDSLEY/BSDIFF43"u8))
        {
            long newSize = ReadOfftIn(buf[16..24]);
            if (newSize < 0)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "ENDSLEY/BSDIFF43: negative new size.");
            return new Head(true, 24, 0, 0, newSize);
        }

        throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "BSDIFF: unrecognized magic header.");
    }

    public static void Patch(
        Stream diffFile,
        string diffName,
        long start,
        long end,
        Stream oldStream,
        Stream outStream,
        Action<ulong>? onProgress,
        CancellationToken ct
    ) => RunAsync(diffFile, diffName, start, end, oldStream, outStream, onProgress, ct, false)
        .GetAwaiter()
        .GetResult();

    public static Task PatchAsync(
        Stream diffFile,
        string diffName,
        long start,
        long end,
        Stream oldStream,
        Stream outStream,
        Action<ulong>? onProgress,
        CancellationToken ct
    ) => RunAsync(diffFile, diffName, start, end, oldStream, outStream, onProgress, ct, true);

    private static async Task RunAsync(
        Stream diffFile,
        string diffName,
        long start,
        long end,
        Stream oldStream,
        Stream outStream,
        Action<ulong>? onProgress,
        CancellationToken ct,
        bool asynchronous
    )
    {
        ct.ThrowIfCancellationRequested();
        Head head = ParseHead(diffFile, start, end);
        long oldSize = oldStream.Length;

        Stream ctrlStream;
        Stream diffStream;
        Stream extraStream;
        if (head.IsEndsley)
        {
            long bodyStart = start + head.HeaderSize;
            long bodyLen = end - bodyStart;
            ctrlStream = new Bzip2HdiffStream(new RegionStream(diffFile, bodyStart, bodyLen), padZeroOnEof: true);
            diffStream = ctrlStream;
            extraStream = ctrlStream;
        }
        else
        {
            long ctrlStart = start + head.HeaderSize;
            long diffStart = ctrlStart + head.CtrlSize;
            long extraStart = diffStart + head.DiffSize;
            long extraLen = end - extraStart;
            ctrlStream = new Bzip2HdiffStream(new RegionStream(diffFile, ctrlStart, head.CtrlSize), padZeroOnEof: false);
            diffStream = new Bzip2HdiffStream(new RegionStream(diffFile, diffStart, head.DiffSize), padZeroOnEof: true);
            extraStream = new Bzip2HdiffStream(new RegionStream(diffFile, extraStart, extraLen), padZeroOnEof: true);
        }

        int chunkSize = (int)Math.Clamp(head.NewSize, 4096L, ChunkSize);
        byte[] oldBuf = ArrayPool<byte>.Shared.Rent(chunkSize);
        byte[] diffBuf = ArrayPool<byte>.Shared.Rent(chunkSize);
        byte[] ctrlBuf = new byte[24];
        try
        {
            long oldPos = 0;
            long newPos = 0;
            while (newPos < head.NewSize)
            {
                ct.ThrowIfCancellationRequested();
                ReadFully(ctrlStream, ctrlBuf, 24);
                long addLen = ReadOfftIn(ctrlBuf.AsSpan(0, 8));
                long extraLen = ReadOfftIn(ctrlBuf.AsSpan(8, 8));
                long oldSeek = ReadOfftIn(ctrlBuf.AsSpan(16, 8));

                if (addLen < 0 || extraLen < 0)
                    throw new DiffPatchException(DiffErrorCode.BsdiffPatchError, $"{diffName}: negative BSDIFF block length.");
                if (addLen > head.NewSize - newPos)
                    throw new DiffPatchException(DiffErrorCode.BsdiffPatchError, $"{diffName}: BSDIFF add block exceeds newSize.");
                if (addLen > 0 && (oldPos < 0 || oldPos > oldSize || addLen > oldSize - oldPos))
                    throw new DiffPatchException(DiffErrorCode.BsdiffPatchError, $"{diffName}: BSDIFF add block exceeds oldSize.");

                long remain = addLen;
                while (remain > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    int n = (int)Math.Min(chunkSize, remain);
                    oldStream.Position = oldPos;
                    if (asynchronous)
                        await oldStream.ReadExactlyAsync(oldBuf.AsMemory(0, n), ct).ConfigureAwait(false);
                    else
                        oldStream.ReadExactly(oldBuf.AsSpan(0, n));

                    ReadFully(diffStream, diffBuf, n);
                    AddInPlace(oldBuf.AsSpan(0, n), diffBuf.AsSpan(0, n));

                    if (asynchronous)
                        await outStream.WriteAsync(oldBuf.AsMemory(0, n), ct).ConfigureAwait(false);
                    else
                        outStream.Write(oldBuf.AsSpan(0, n));

                    oldPos += n;
                    newPos += n;
                    remain -= n;
                    onProgress?.Invoke((ulong)newPos);
                }

                oldPos = checked(oldPos + oldSeek);

                if (extraLen > head.NewSize - newPos)
                    throw new DiffPatchException(DiffErrorCode.BsdiffPatchError, $"{diffName}: BSDIFF extra block exceeds newSize.");

                remain = extraLen;
                while (remain > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    int n = (int)Math.Min(chunkSize, remain);
                    ReadFully(extraStream, diffBuf, n);
                    if (asynchronous)
                        await outStream.WriteAsync(diffBuf.AsMemory(0, n), ct).ConfigureAwait(false);
                    else
                        outStream.Write(diffBuf.AsSpan(0, n));
                    newPos += n;
                    remain -= n;
                    onProgress?.Invoke((ulong)newPos);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(oldBuf);
            ArrayPool<byte>.Shared.Return(diffBuf);
            if (head.IsEndsley)
            {
                ctrlStream.Dispose();
            }
            else
            {
                ctrlStream.Dispose();
                diffStream.Dispose();
                extraStream.Dispose();
            }
        }
    }

    private static void ReadFully(Stream stream, byte[] buffer, int count)
    {
        int offset = 0;
        while (offset < count)
        {
            int got = stream.Read(buffer, offset, count - offset);
            if (got <= 0)
                throw new DiffPatchException(DiffErrorCode.BsdiffPatchError, "BSDIFF: unexpected end of compressed stream.");
            offset += got;
        }
    }

    private static void AddInPlace(Span<byte> target, ReadOnlySpan<byte> delta)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= target.Length - Vector<byte>.Count; i += Vector<byte>.Count)
                (new Vector<byte>(target[i..]) + new Vector<byte>(delta[i..])).CopyTo(target[i..]);
        }
        for (; i < target.Length; i++)
            target[i] = unchecked((byte)(target[i] + delta[i]));
    }

    /// <summary>64 位小端符号-幅值整数解码（sub_140001DD0:104）。</summary>
    internal static long ReadOfftIn(ReadOnlySpan<byte> bytes)
    {
        ulong raw = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
        long magnitude = (long)(raw & 0x7FFF_FFFF_FFFF_FFFFUL);
        return (raw & 0x8000_0000_0000_0000UL) != 0 ? -magnitude : magnitude;
    }
}
