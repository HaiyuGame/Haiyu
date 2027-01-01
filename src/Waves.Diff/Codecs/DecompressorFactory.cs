using SharpCompress.Compressors.LZMA;
using SharpCompress.Compressors.Xz;
using ZstdNet;

namespace Waves.Diff.Codecs;

/// <summary>
/// 可插拔解压器工厂，对齐 HDiffPatch hpatchz v4.8.0（sub_14000C7C0 / sub_14000C8A0）。
/// 支持类型：""、"zstd"、"zlib"/"pzlib"、"bz2"/"bzip2"/"pbz2"/"pbzip2"、"lzma"、"lzma2"，以及 VCDIFF "7zXZ"。
/// </summary>
internal static class DecompressorFactory
{
    public static bool IsSupported(string compressType) => compressType is
        ""
        or "zstd"
        or "zlib"
        or "pzlib"
        or "bz2"
        or "bzip2"
        or "pbz2"
        or "pbzip2"
        or "lzma"
        or "lzma2";

    public static Stream Create(string compressType, Stream compressedRegion, long rawSize, bool padZeroOnEof = false)
    {
        try
        {
            return compressType switch
            {
                "" => compressedRegion,
                "zstd" => new DecompressionStream(compressedRegion, ComputeZstdInputBufferSize(compressedRegion)),
                "zlib" or "pzlib" => new ZlibHdiffStream(compressedRegion),
                "bz2" or "bzip2" or "pbz2" or "pbzip2" => new Bzip2HdiffStream(compressedRegion, padZeroOnEof),
                "lzma" => CreateLzmaStream(compressedRegion, rawSize),
                "lzma2" => CreateLzma2Stream(compressedRegion, rawSize),
                _ => throw new DiffPatchException(DiffErrorCode.UnsupportedCompression, $"Compression type '{compressType}' is not supported."),
            };
        }
        catch (DiffPatchException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, $"Failed to initialize '{compressType}' decompressor.", innerException: ex);
        }
    }

    /// <summary>计算 zstd 解压输入缓冲大小，限制在 [1 KB, 64 KB] 以避免落入大对象堆（LOH）。</summary>
    internal static int ComputeZstdInputBufferSize(Stream stream) =>
        stream.CanSeek
            ? (int)Math.Clamp(stream.Length - stream.Position, 1024L, 64L * 1024)
            : 64 * 1024;

    /// <summary>对齐 hpatchz sub_140009A20：1 字节 propsSize + propsSize 字节（前 5 字节为 LZMA 属性）。</summary>
    private static Stream CreateLzmaStream(Stream compressedRegion, long rawSize)
    {
        long available = compressedRegion.Length - compressedRegion.Position;
        if (available < 1)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, "LZMA stream missing propsSize byte.");
        int propsSize = compressedRegion.ReadByte();
        if (propsSize < 5 || propsSize > available - 1)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, $"LZMA propsSize {propsSize} out of range.");
        byte[] props = new byte[propsSize];
        compressedRegion.ReadExactly(props);
        if (props[0] >= 225)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, $"LZMA lc/lp/pb property {props[0]} is invalid.");
        byte[] props5 = props.Length == 5 ? props : props[..5];
        long inputSize = available - 1 - propsSize;
        return new LzmaStream(props5, compressedRegion, inputSize, rawSize);
    }

    /// <summary>对齐 hpatchz sub_14000A030：1 字节 dictProp（&lt;= 40）。</summary>
    private static Stream CreateLzma2Stream(Stream compressedRegion, long rawSize)
    {
        long available = compressedRegion.Length - compressedRegion.Position;
        if (available < 1)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, "LZMA2 stream missing dictionary property byte.");
        int dictProp = compressedRegion.ReadByte();
        if (dictProp > 40)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, $"LZMA2 dictionary property {dictProp} is invalid.");
        long inputSize = available - 1;
        return new LzmaStream([(byte)dictProp], compressedRegion, inputSize, rawSize, presetDictionary: null, isLzma2: true);
    }

    /// <summary>对齐 hpatchz sub_14000A490 / sub_14000A5B0 / sub_14000A670：VCDIFF compressID == 2（7zXZ）。</summary>
    public static Stream CreateVcdiffXz(Stream compressedRegion, long rawSize)
    {
        try
        {
            return new BoundedReadStream(new XZStream(compressedRegion), rawSize, ownsInner: true);
        }
        catch (Exception ex)
        {
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, "Failed to initialize VCDIFF 7zXZ decompressor.", innerException: ex);
        }
    }

    private sealed class BoundedReadStream(Stream inner, long maxBytes, bool ownsInner) : Stream
    {
        private readonly long _length = maxBytes;
        private long _remaining = maxBytes;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _length;
        public override long Position
        {
            get => _length - _remaining;
            set => throw new NotSupportedException();
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_remaining <= 0 || count == 0)
                return 0;
            int want = (int)Math.Min(count, _remaining);
            int got = inner.Read(buffer, offset, want);
            _remaining -= got;
            return got;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing && ownsInner)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
