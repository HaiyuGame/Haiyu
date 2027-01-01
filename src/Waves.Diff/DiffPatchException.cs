namespace Waves.Diff;

/// <summary>
/// 携带与 hpatchz 兼容的 <see cref="DiffErrorCode"/> 的异常。
/// 因 .NET 中 <see cref="InvalidDataException"/> 为密封类，故继承 <see cref="IOException"/>。
/// </summary>
public sealed class DiffPatchException : IOException
{
    public DiffErrorCode ErrorCode { get; }
    public string? FilePath { get; }

    public DiffPatchException(
        DiffErrorCode errorCode,
        string message,
        string? filePath = null,
        Exception? innerException = null
    )
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        FilePath = filePath;
    }
}

public static class DiffErrorCodeMapper
{
    public static DiffErrorCode FromException(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);
        return ex switch
        {
            DiffPatchException dpe => dpe.ErrorCode,
            OutOfMemoryException => DiffErrorCode.OutOfMemory,
            FileNotFoundException => DiffErrorCode.FileNotFound,
            DirectoryNotFoundException => DiffErrorCode.FileNotFound,
            UnauthorizedAccessException => DiffErrorCode.AccessDenied,
            NotSupportedException nse when nse.Message.Contains("校验", StringComparison.Ordinal)
                || nse.Message.Contains("checksum", StringComparison.OrdinalIgnoreCase) =>
                DiffErrorCode.UnsupportedChecksum,
            NotSupportedException => DiffErrorCode.UnsupportedCompression,
            IOException ioe => MapIOException(ioe),
            InvalidDataException => DiffErrorCode.DirPatchRunError,
            _ => DiffErrorCode.PatchRunError,
        };
    }

    private static DiffErrorCode MapIOException(IOException ioe)
    {
        int code = ioe.HResult & 0xFFFF;
        return code switch
        {
            0x70 or 0x27 => DiffErrorCode.DiskFull, // 磁盘已满（112 / 39）
            0x20 or 0x21 => DiffErrorCode.FileBusy, // 文件共享/锁定冲突（32 / 33）
            0x05 => DiffErrorCode.AccessDenied,     // 拒绝访问（5）
            0x02 or 0x03 => DiffErrorCode.FileNotFound, // 文件/路径不存在（2 / 3）
            _ => DiffErrorCode.DirPatchFileError,
        };
    }
}
