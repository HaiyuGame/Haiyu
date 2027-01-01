using System.IO.Compression;
using SharpCompress.Compressors.Deflate;
using ScCompressionMode = SharpCompress.Compressors.CompressionMode;
using ScCompressionLevel = SharpCompress.Compressors.Deflate.CompressionLevel;
using ScDeflateStream = SharpCompress.Compressors.Deflate.DeflateStream;
using ScZlibStream = SharpCompress.Compressors.Deflate.ZlibStream;

namespace Waves.Diff.Codecs;

/// <summary>
/// HDiffPatch zlib/pzlib 流解码器（hpatchz.exe sub_1400091E0 / sub_1400094F0）：
/// 首字节为有符号 windowBits（-15..-8 原始 deflate，8..15 zlib，24..31 gzip）。
/// 通过 TotalIn 精确回退到成员边界，支持多段拼接流。
/// </summary>
internal sealed class ZlibHdiffStream : Stream
{
    private readonly Stream _source;
    private readonly sbyte _windowBits;
    private readonly long _endOffset;
    private long _memberStart;
    private Stream? _current;
    private bool _eof;
    private bool _disposed;

    public ZlibHdiffStream(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        if (!source.CanSeek)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, "zlib region stream must be seekable.");
        _endOffset = source.Length;
        if (source.Position >= _endOffset)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, "zlib stream missing windowBits header byte.");
        int wb = source.ReadByte();
        if (wb < 0)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, "zlib stream truncated before windowBits header.");
        _windowBits = unchecked((sbyte)wb);
        bool valid = (_windowBits is >= -15 and <= -8)
            || (_windowBits is >= 8 and <= 15)
            || (_windowBits is >= 24 and <= 31);
        if (!valid)
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, $"Invalid zlib windowBits value: {_windowBits}.");
        _memberStart = source.Position;
        if (_memberStart >= _endOffset)
            _eof = true;
        else
            OpenMember();
    }

    private void OpenMember()
    {
        _source.Position = _memberStart;
        var wrapper = new NonClosingStream(_source);
        try
        {
            if (_windowBits < 0)
                _current = new ScDeflateStream(wrapper, ScCompressionMode.Decompress, ScCompressionLevel.Default, System.Text.Encoding.UTF8);
            else if (_windowBits <= 15)
                _current = new ScZlibStream(wrapper, ScCompressionMode.Decompress);
            else
                _current = new System.IO.Compression.GZipStream(wrapper, System.IO.Compression.CompressionMode.Decompress, leaveOpen: true);
        }
        catch (Exception ex)
        {
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, $"Failed to open zlib stream (windowBits={_windowBits}).", innerException: ex);
        }
    }

    private long GetCurrentTotalIn() => _current switch
    {
        ScDeflateStream ds => ds.TotalIn,
        ScZlibStream zs => zs.TotalIn,
        _ => _source.Position - _memberStart,
    };

    private bool AdvanceMember()
    {
        long consumed = GetCurrentTotalIn();
        _current?.Dispose();
        _current = null;
        if (consumed <= 0 || _memberStart + consumed >= _endOffset)
        {
            _eof = true;
            return false;
        }
        _memberStart += consumed;
        OpenMember();
        return true;
    }

    public override bool CanRead => !_disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateBufferArguments(buffer, offset, count);
        if (count == 0 || _eof)
            return 0;

        while (true)
        {
            int n;
            try
            {
                n = _current!.Read(buffer, offset, count);
            }
            catch (DiffPatchException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new DiffPatchException(DiffErrorCode.DecompressError, "zlib decompression failed.", innerException: ex);
            }
            if (n > 0)
                return n;
            if (!AdvanceMember())
                return 0;
        }
    }

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.IsEmpty || _eof)
            return 0;
        byte[] tmp = System.Buffers.ArrayPool<byte>.Shared.Rent(buffer.Length);
        try
        {
            int n = Read(tmp, 0, buffer.Length);
            tmp.AsSpan(0, n).CopyTo(buffer);
            return n;
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(tmp);
        }
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            try { _current?.Dispose(); }
            finally { _source.Dispose(); }
        }
        base.Dispose(disposing);
    }
}

/// <summary>防止内部解压流关闭共享的底层区域流。</summary>
internal sealed class NonClosingStream(Stream inner) : Stream
{
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => inner.CanSeek;
    public override bool CanWrite => false;
    public override long Length => inner.Length;
    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
    public override int Read(Span<byte> buffer) => inner.Read(buffer);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        inner.ReadAsync(buffer, cancellationToken);
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        inner.ReadAsync(buffer, offset, count, cancellationToken);
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
