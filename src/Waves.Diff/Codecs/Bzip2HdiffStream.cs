using SharpCompress.Compressors;
using SharpCompress.Compressors.BZip2;

namespace Waves.Diff.Codecs;

/// <summary>
/// HDiffPatch bzip2/bz2/pbzip2/pbz2 流解码器（hpatchz.exe sub_1400096D0 / sub_140009850 / sub_1400099B0）。
/// 支持多段拼接的 bzip2 成员，以及面向 BSDIFF 流的可选 EOF 补零。
/// </summary>
internal sealed class Bzip2HdiffStream : Stream
{
    private readonly Stream _source;
    private readonly BZip2Stream? _inner;
    private readonly bool _padZeroOnEof;
    private bool _eof;
    private bool _disposed;

    public Bzip2HdiffStream(Stream source, bool padZeroOnEof = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _padZeroOnEof = padZeroOnEof;
        if (source.CanSeek && source.Position >= source.Length)
        {
            _eof = true;
            _inner = null;
            return;
        }
        try
        {
            _inner = new BZip2Stream(source, CompressionMode.Decompress, decompressConcatenated: true);
        }
        catch (Exception ex)
        {
            throw new DiffPatchException(DiffErrorCode.DecompressOpenError, "Failed to open bzip2 stream.", innerException: ex);
        }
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
        if (count == 0)
            return 0;

        int total = 0;
        if (!_eof && _inner is not null)
        {
            try
            {
                while (total < count)
                {
                    int n = _inner.Read(buffer, offset + total, count - total);
                    if (n == 0)
                    {
                        _eof = true;
                        break;
                    }
                    total += n;
                    // 非补零调用方读到任意数据后立即返回，避免不必要的额外读取。
                    if (!_padZeroOnEof)
                        return total;
                }
            }
            catch (DiffPatchException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new DiffPatchException(DiffErrorCode.DecompressError, "bzip2 decompression failed.", innerException: ex);
            }
        }

        if (_padZeroOnEof && total < count)
        {
            buffer.AsSpan(offset + total, count - total).Clear();
            return count;
        }
        return total;
    }

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.IsEmpty)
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
            if (_inner is not null)
                _inner.Dispose();
            else
                _source.Dispose();
        }
        base.Dispose(disposing);
    }
}
