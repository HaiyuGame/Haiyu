using System.Buffers;
using System.Buffers.Binary;
using Waves.Diff.Checksums;
using Waves.Diff.Codecs;

namespace Waves.Diff;

/// <summary>
/// RFC 3284 / open-vcdiff（'S'）/ $hdiffz-VCDIFF& 解码器，对齐 hpatchz.exe
/// （sub_140013610、sub_140013990、sub_140013E30、sub_140014C80）。
/// 支持原始与 7zXZ（compressID=2）分段、VCD_SOURCE / VCD_TARGET、NEAR/SAME 缓存、
/// 重叠自复制、Google 交错格式以及 VCD_ADLER32 窗口校验。
/// </summary>
internal static class VcdiffPatcher
{
    private const byte HdrDecompress = 0x01;
    private const byte HdrCodeTable = 0x02;
    private const byte HdrAppHeader = 0x04;

    private const byte WinSource = 0x01;
    private const byte WinTarget = 0x02;
    private const byte WinAdler32 = 0x04;

    private const byte OpNoop = 0;
    private const byte OpAdd = 1;
    private const byte OpRun = 2;
    private const byte OpCopyBase = 3; // 地址模式 = op - 3（0..8）

    private readonly record struct Inst(byte Op, byte Size, byte Mode);
    private readonly record struct CodeEntry(Inst First, Inst Second);

    private static readonly CodeEntry[] DefaultCodeTable = BuildDefaultCodeTable();

    internal readonly record struct Head(
        bool IsGoogleVersion,
        bool IsHdiffzTag,
        int CompressId,
        long WindowsStart,
        long NewSize,
        long MaxSourceWindowSize,
        long MaxTargetWindowSize
    );

    public static bool IsVcdiffMagic(ReadOnlySpan<byte> header) =>
        header.Length >= 4
        && header[0] == 0xD6
        && header[1] == 0xC3
        && header[2] == 0xC4
        && (header[3] == 0x00 || header[3] == (byte)'S');

    public static Head ParseHead(Stream diff, long start, long end)
    {
        if (start < 0 || end < start || end > diff.Length || end - start < 5)
            throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: invalid region or header too short.");

        diff.Position = start;
        Span<byte> hdr = stackalloc byte[5];
        diff.ReadExactly(hdr);
        if (hdr[0] != 0xD6 || hdr[1] != 0xC3 || hdr[2] != 0xC4)
            throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: invalid magic bytes.");

        bool isGoogle = hdr[3] switch
        {
            0x00 => false,
            (byte)'S' => true,
            _ => throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, $"VCDIFF: unsupported version byte 0x{hdr[3]:X2}."),
        };

        byte indicator = hdr[4];
        long pos = start + 5;
        int compressId = 0;
        if ((indicator & HdrDecompress) != 0)
        {
            if (pos >= end)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: truncated secondary compressor ID.");
            compressId = diff.ReadByte();
            pos++;
            if (compressId is not (0 or 2))
                throw new DiffPatchException(DiffErrorCode.UnsupportedCompression, $"VCDIFF: unsupported secondary compressor ID {compressId}.");
        }
        if ((indicator & HdrCodeTable) != 0)
            throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: custom code tables are not supported.");

        bool isHdiffz = false;
        if ((indicator & HdrAppHeader) != 0)
        {
            ulong appLen = ReadVarint(diff, ref pos, end);
            if (appLen > (ulong)(end - pos))
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: app header exceeds patch bounds.");
            if (appLen is >= 17 and <= 276)
            {
                byte[] appBuf = new byte[(int)appLen];
                diff.Position = pos;
                diff.ReadExactly(appBuf);
                // 对齐 sub_140013610:5072（$hdiffz-VCDIFF& ... 小端 0x6123）
                if (appBuf.AsSpan().StartsWith("$hdiffz-VCDIFF&"u8)
                    && appBuf[^2] == 0x23
                    && appBuf[^1] == 0x61)
                {
                    isHdiffz = true;
                }
            }
            pos += (long)appLen;
        }

        long windowsStart = pos;
        long totalNew = 0;
        long maxSrc = 0;
        long maxTarget = 0;

        while (pos < end)
        {
            diff.Position = pos;
            int wi = diff.ReadByte();
            pos++;
            if (wi < 0)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: truncated window indicator.");
            bool hasAdler = (wi & WinAdler32) != 0;
            int srcType = wi & 0x03;
            if (srcType == 3)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: invalid window source indicator.");

            if (srcType != 0)
            {
                ulong srcLen = ReadVarint(diff, ref pos, end);
                _ = ReadVarint(diff, ref pos, end);
                if (srcLen > long.MaxValue)
                    throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: source window length overflow.");
                if ((long)srcLen > maxSrc)
                    maxSrc = (long)srcLen;
            }

            ulong deltaLen = ReadVarint(diff, ref pos, end);
            long deltaStart = pos;
            if (deltaLen > (ulong)(end - deltaStart))
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: delta encoding exceeds patch bounds.");

            ulong targetLen = ReadVarint(diff, ref pos, end);
            if (pos >= end)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: truncated delta indicator.");
            diff.Position = pos++;
            _ = diff.ReadByte();

            ulong dataLen = ReadVarint(diff, ref pos, end);
            ulong instLen = ReadVarint(diff, ref pos, end);
            ulong addrLen = ReadVarint(diff, ref pos, end);

            if (hasAdler)
            {
                if (isGoogle)
                {
                    ulong adler = ReadVarint(diff, ref pos, end);
                    if (adler > uint.MaxValue)
                        throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: Google Adler32 varint overflow.");
                }
                else
                {
                    if (end - pos < 4)
                        throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: truncated Adler32 checksum.");
                    pos += 4;
                }
            }

            long headerSubLen = pos - deltaStart;
            if (dataLen > deltaLen || instLen > deltaLen || addrLen > deltaLen
                || (ulong)headerSubLen > deltaLen
                || dataLen + instLen + addrLen != deltaLen - (ulong)headerSubLen)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: inconsistent window section lengths.");

            if (targetLen > long.MaxValue || (long)targetLen > long.MaxValue - totalNew)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: target size overflow.");
            totalNew += (long)targetLen;
            if ((long)targetLen > maxTarget)
                maxTarget = (long)targetLen;

            pos = deltaStart + (long)deltaLen;
        }

        return new Head(isGoogle, isHdiffz, compressId, windowsStart, totalNew, maxSrc, maxTarget);
    }

    public static void Patch(
        Stream diffFile,
        string diffName,
        long start,
        long end,
        Stream oldStream,
        Stream outStream,
        bool verifyChecksum,
        Action<ulong>? onProgress,
        CancellationToken ct
    ) => RunAsync(diffFile, diffName, start, end, oldStream, outStream, verifyChecksum, onProgress, ct, false)
        .GetAwaiter()
        .GetResult();

    public static Task PatchAsync(
        Stream diffFile,
        string diffName,
        long start,
        long end,
        Stream oldStream,
        Stream outStream,
        bool verifyChecksum,
        Action<ulong>? onProgress,
        CancellationToken ct
    ) => RunAsync(diffFile, diffName, start, end, oldStream, outStream, verifyChecksum, onProgress, ct, true);

    private static async Task RunAsync(
        Stream diffFile,
        string diffName,
        long start,
        long end,
        Stream oldStream,
        Stream outStream,
        bool verifyChecksum,
        Action<ulong>? onProgress,
        CancellationToken ct,
        bool asynchronous
    )
    {
        ct.ThrowIfCancellationRequested();
        Head head = ParseHead(diffFile, start, end);
        long pos = head.WindowsStart;
        long totalWritten = 0;
        long[] near = new long[4];
        long[] same = ArrayPool<long>.Shared.Rent(3 * 256);

        byte[] adlerBuf = new byte[4];
        try
        {
        while (pos < end)
        {
            ct.ThrowIfCancellationRequested();
            diffFile.Position = pos;
            int wi = diffFile.ReadByte();
            pos++;
            bool hasAdler = (wi & WinAdler32) != 0;
            int srcType = wi & 0x03;

            long srcLen = 0;
            long srcPos = 0;
            if (srcType != 0)
            {
                srcLen = checked((long)ReadVarint(diffFile, ref pos, end));
                srcPos = checked((long)ReadVarint(diffFile, ref pos, end));
                Stream checkSrc = srcType == WinSource ? oldStream : outStream;
                if (!checkSrc.CanRead || !checkSrc.CanSeek)
                    throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: VCDIFF source stream must be seekable and readable.");
                long srcLimit = srcType == WinSource ? oldStream.Length : totalWritten;
                if (srcPos < 0 || srcLen < 0 || srcPos > srcLimit || srcLen > srcLimit - srcPos)
                    throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: VCDIFF source window out of range.");
            }

            long deltaLen = checked((long)ReadVarint(diffFile, ref pos, end));
            long deltaStart = pos;
            long targetLen = checked((long)ReadVarint(diffFile, ref pos, end));
            diffFile.Position = pos++;
            int delIndicator = diffFile.ReadByte();

            long dataLen = checked((long)ReadVarint(diffFile, ref pos, end));
            long instLen = checked((long)ReadVarint(diffFile, ref pos, end));
            long addrLen = checked((long)ReadVarint(diffFile, ref pos, end));

            uint expectedAdler = 0;
            if (hasAdler)
            {
                if (head.IsGoogleVersion)
                    expectedAdler = (uint)ReadVarint(diffFile, ref pos, end);
                else
                {
                    diffFile.Position = pos;
                    diffFile.ReadExactly(adlerBuf);
                    expectedAdler = BinaryPrimitives.ReadUInt32BigEndian(adlerBuf);
                    pos += 4;
                }
            }

            long dataStart = pos;
            long instStart = dataStart + dataLen;
            long addrStart = instStart + instLen;
            bool interleaved = dataLen == 0 && addrLen == 0;

            Stream dataStream;
            Stream instStream;
            Stream addrStream;
            if (interleaved)
            {
                instStream = OpenSection(diffFile, instStart, instLen, head.CompressId, (delIndicator & 0x01) != 0);
                dataStream = instStream;
                addrStream = instStream;
            }
            else
            {
                dataStream = OpenSection(diffFile, dataStart, dataLen, head.CompressId, (delIndicator & 0x01) != 0);
                instStream = OpenSection(diffFile, instStart, instLen, head.CompressId, (delIndicator & 0x02) != 0);
                addrStream = OpenSection(diffFile, addrStart, addrLen, head.CompressId, (delIndicator & 0x04) != 0);
            }

            byte[]? srcBuf = srcLen > 0 ? ArrayPool<byte>.Shared.Rent((int)srcLen) : null;
            byte[] targetBuf = ArrayPool<byte>.Shared.Rent(Math.Max(1, (int)targetLen));
            try
            {
                if (srcLen > 0)
                {
                    Stream srcStream = srcType == WinSource ? oldStream : outStream;
                    long savedOutPos = srcType == WinTarget ? outStream.Position : 0;
                    srcStream.Position = srcPos;
                    if (asynchronous)
                        await srcStream.ReadExactlyAsync(srcBuf.AsMemory(0, (int)srcLen), ct).ConfigureAwait(false);
                    else
                        srcStream.ReadExactly(srcBuf.AsSpan(0, (int)srcLen));
                    if (srcType == WinTarget)
                        outStream.Position = savedOutPos;
                }

                Array.Clear(near);
                Array.Clear(same, 0, 3 * 256);
                int nextNear = 0;
                int winPos = 0;

                while (winPos < targetLen)
                {
                    ct.ThrowIfCancellationRequested();
                    int code = instStream.ReadByte();
                    if (code < 0)
                        throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: VCDIFF instruction stream truncated.");
                    var entry = DefaultCodeTable[code];
                    ExecuteInst(entry.First, ref winPos, targetLen, srcBuf, srcLen, targetBuf, dataStream, instStream, addrStream, near, same, ref nextNear, diffName);
                    if (entry.Second.Op != OpNoop)
                        ExecuteInst(entry.Second, ref winPos, targetLen, srcBuf, srcLen, targetBuf, dataStream, instStream, addrStream, near, same, ref nextNear, diffName);
                }

                if (hasAdler && verifyChecksum)
                {
                    uint initial = head.IsGoogleVersion ? 0u : 1u;
                    uint actual = Adler32.Compute(targetBuf.AsSpan(0, (int)targetLen), initial);
                    if (actual != expectedAdler)
                        throw new DiffPatchException(
                            DiffErrorCode.VcdiffPatchError,
                            $"{diffName}: VCDIFF Adler32 checksum mismatch (actual 0x{actual:X8} != expected 0x{expectedAdler:X8})."
                        );
                }

                if (targetLen > 0)
                {
                    if (outStream.CanSeek && outStream.Position != totalWritten)
                        outStream.Position = totalWritten;
                    if (asynchronous)
                        await outStream.WriteAsync(targetBuf.AsMemory(0, (int)targetLen), ct).ConfigureAwait(false);
                    else
                        outStream.Write(targetBuf.AsSpan(0, (int)targetLen));
                    totalWritten += targetLen;
                    onProgress?.Invoke((ulong)totalWritten);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(targetBuf);
                if (srcBuf is not null)
                    ArrayPool<byte>.Shared.Return(srcBuf);
                if (interleaved)
                {
                    instStream.Dispose();
                }
                else
                {
                    dataStream.Dispose();
                    instStream.Dispose();
                    addrStream.Dispose();
                }
            }

            pos = deltaStart + deltaLen;
        }
        }
        finally
        {
            ArrayPool<long>.Shared.Return(same);
        }
    }

    private static void ExecuteInst(
        Inst inst,
        ref int winPos,
        long targetLen,
        byte[]? srcBuf,
        long srcLen,
        byte[] targetBuf,
        Stream dataStream,
        Stream instStream,
        Stream addrStream,
        long[] near,
        long[] same,
        ref int nextNear,
        string diffName
    )
    {
        long size = inst.Size != 0 ? inst.Size : checked((long)ReadSectionVarint(instStream));
        if (size < 0 || size > targetLen - winPos)
            throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: VCDIFF instruction exceeds target window.");

        switch (inst.Op)
        {
            case OpAdd:
                ReadFully(dataStream, targetBuf, winPos, (int)size, diffName);
                winPos += (int)size;
                break;

            case OpRun:
            {
                int b = dataStream.ReadByte();
                if (b < 0)
                    throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: VCDIFF RUN data truncated.");
                targetBuf.AsSpan(winPos, (int)size).Fill((byte)b);
                winPos += (int)size;
                break;
            }

            default:
            {
                int mode = inst.Mode;
                long addr = DecodeCopyAddress(mode, srcLen, winPos, addrStream, near, same, diffName);
                if (addr < 0 || addr >= srcLen + winPos)
                    throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: VCDIFF COPY address out of bounds.");

                near[nextNear & 3] = addr;
                nextNear++;
                same[addr % (3 * 256)] = addr;

                int remaining = (int)size;
                if (addr < srcLen)
                {
                    int fromSrc = (int)Math.Min(remaining, srcLen - addr);
                    srcBuf.AsSpan((int)addr, fromSrc).CopyTo(targetBuf.AsSpan(winPos, fromSrc));
                    addr += fromSrc;
                    winPos += fromSrc;
                    remaining -= fromSrc;
                }
                if (remaining > 0)
                {
                    int targetSrc = (int)(addr - srcLen);
                    // 逐字节复制以支持重叠自复制（RFC 3284 / sub_140013990）。
                    for (int i = 0; i < remaining; i++)
                        targetBuf[winPos + i] = targetBuf[targetSrc + i];
                    winPos += remaining;
                }
                break;
            }
        }
    }

    private static Stream OpenSection(Stream diffFile, long start, long length, int compressId, bool compressed)
    {
        if (length == 0)
            return new RegionStream(diffFile, start, 0);
        if (compressed && compressId == 2)
        {
            long pos = start;
            long end = start + length;
            ulong rawLen = ReadVarint(diffFile, ref pos, end);
            if (rawLen > long.MaxValue)
                throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, "VCDIFF compressed section raw length overflow.");
            return DecompressorFactory.CreateVcdiffXz(new RegionStream(diffFile, pos, end - pos), (long)rawLen);
        }
        return new RegionStream(diffFile, start, length);
    }

    private static void ReadFully(Stream stream, byte[] buffer, int offset, int count, string diffName)
    {
        while (count > 0)
        {
            int got = stream.Read(buffer, offset, count);
            if (got <= 0)
                throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: VCDIFF data stream truncated.");
            offset += got;
            count -= got;
        }
    }

    private static int ReadRequiredByte(Stream stream, string diffName)
    {
        int b = stream.ReadByte();
        if (b < 0)
            throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: VCDIFF addr stream truncated.");
        return b;
    }

    private static ulong ReadSectionVarint(Stream stream)
    {
        ulong value = 0;
        while (true)
        {
            int b = stream.ReadByte();
            if (b < 0)
                throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, "VCDIFF: truncated varint in section stream.");
            if (value > (ulong.MaxValue >> 7))
                throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, "VCDIFF: varint overflow.");
            value = (value << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) == 0)
                return value;
        }
    }

    private static ulong ReadVarint(Stream stream, ref long pos, long end)
    {
        stream.Position = pos;
        ulong value = 0;
        while (true)
        {
            if (pos >= end)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: truncated header varint.");
            int b = stream.ReadByte();
            if (b < 0)
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: unexpected EOF in header varint.");
            pos++;
            if (value > (ulong.MaxValue >> 7))
                throw new DiffPatchException(DiffErrorCode.InvalidDiffHeader, "VCDIFF: header varint overflow.");
            value = (value << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) == 0)
                return value;
        }
    }

    internal static long DecodeCopyAddress(
        int mode,
        long srcLen,
        int winPos,
        Stream addrStream,
        long[] near,
        long[] same,
        string diffName
    ) => mode switch
    {
        0 => checked((long)ReadSectionVarint(addrStream)),
        1 => checked(srcLen + winPos - (long)ReadSectionVarint(addrStream)),
        >= 2 and <= 5 => checked(near[mode - 2] + (long)ReadSectionVarint(addrStream)),
        >= 6 and <= 8 => same[(mode - 6) * 256 + ReadRequiredByte(addrStream, diffName)],
        _ => throw new DiffPatchException(DiffErrorCode.VcdiffPatchError, $"{diffName}: invalid COPY address mode {mode}."),
    };

    /// <summary>构造 RFC 3284 第 5.6 节默认的 256 项指令码表。</summary>
    private static CodeEntry[] BuildDefaultCodeTable()
    {
        var table = new CodeEntry[256];
        var noop = new Inst(OpNoop, 0, 0);
        int idx = 0;

        // 0：RUN(0)
        table[idx++] = new(new Inst(OpRun, 0, 0), noop);
        // 1..18：ADD(0..17)
        for (int s = 0; s < 18; s++)
            table[idx++] = new(new Inst(OpAdd, (byte)s, 0), noop);
        // 19..162：COPY（长度 0 或 4..18，模式 0..8）
        for (int m = 0; m < 9; m++)
        {
            table[idx++] = new(new Inst((byte)(OpCopyBase + m), 0, (byte)m), noop);
            for (int s = 4; s <= 18; s++)
                table[idx++] = new(new Inst((byte)(OpCopyBase + m), (byte)s, (byte)m), noop);
        }
        // 163..234：ADD(1..4) + COPY(4..6，模式 0..5)
        for (int m = 0; m < 6; m++)
            for (int a = 1; a <= 4; a++)
                for (int c = 4; c <= 6; c++)
                    table[idx++] = new(new Inst(OpAdd, (byte)a, 0), new Inst((byte)(OpCopyBase + m), (byte)c, (byte)m));
        // 235..246：ADD(1..4) + COPY(4，模式 6..8)
        for (int m = 6; m < 9; m++)
            for (int a = 1; a <= 4; a++)
                table[idx++] = new(new Inst(OpAdd, (byte)a, 0), new Inst((byte)(OpCopyBase + m), 4, (byte)m));
        // 247..255：COPY(4，模式 0..8) + ADD(1)
        for (int m = 0; m < 9; m++)
            table[idx++] = new(new Inst((byte)(OpCopyBase + m), 4, (byte)m), new Inst(OpAdd, 1, 0));

        return table;
    }
}
