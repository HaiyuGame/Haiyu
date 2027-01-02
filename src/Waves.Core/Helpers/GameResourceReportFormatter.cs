using System.Text;

namespace Waves.Core.Helpers;

public sealed record GameResourceReportData(
    string ContextName,
    string? InstallPath,
    long GameSizeBytes,
    long PreloadSizeBytes,
    string? DlssVersion,
    string? DlssGVersion,
    string? XessVersion
);

public static class GameResourceReportFormatter
{
    private static readonly EnumerationOptions SafeRecursiveOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public static (long GameSizeBytes, long PreloadSizeBytes) ScanGameResourceSizes(
        string? baseFolder,
        string? prodFolder
    )
    {
        var normalizedBase = NormalizeDirectoryPath(baseFolder);
        var normalizedProd = NormalizeDirectoryPath(prodFolder);

        long gameSize = 0L;
        long prodSize = 0L;

        if (normalizedBase is not null && Directory.Exists(normalizedBase))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(normalizedBase, "*", SafeRecursiveOptions))
                {
                    if (normalizedProd is not null && IsUnderDirectory(file, normalizedProd))
                    {
                        continue;
                    }

                    gameSize += SafeGetFileLength(file);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best-effort directory scan; ignore transient IO/permission failures.
            }
        }

        if (normalizedProd is not null && Directory.Exists(normalizedProd))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(normalizedProd, "*", SafeRecursiveOptions))
                {
                    prodSize += SafeGetFileLength(file);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best-effort directory scan; ignore transient IO/permission failures.
            }
        }

        return (gameSize, prodSize);
    }

    public static string FormatReport(GameResourceReportData summary)
    {
        var sb = new StringBuilder();
        var totalBytes = Math.Max(0L, summary.GameSizeBytes) + Math.Max(0L, summary.PreloadSizeBytes);

        sb.AppendLine($"[Haiyu 游戏资源体检]");
        sb.AppendLine($"游戏上下文: {summary.ContextName}");
        sb.AppendLine($"安装目录: {(string.IsNullOrWhiteSpace(summary.InstallPath) ? "未设置" : summary.InstallPath)}");
        sb.AppendLine($"本体占用: {StorageSizeHelper.FormatByteSize(summary.GameSizeBytes)}");
        sb.AppendLine($"预下载占用: {StorageSizeHelper.FormatByteSize(summary.PreloadSizeBytes)}");
        sb.AppendLine($"总计占用: {StorageSizeHelper.FormatByteSize(totalBytes)}");
        sb.AppendLine($"DLSS: {FormatVersion(summary.DlssVersion)}");
        sb.AppendLine($"DLSS 帧生成 (DLSS-G): {FormatVersion(summary.DlssGVersion)}");
        sb.Append($"XeSS: {FormatVersion(summary.XessVersion)}");
        return sb.ToString();
    }

    private static string FormatVersion(string? version) =>
        string.IsNullOrWhiteSpace(version) ? "未检测到" : version.Trim();

    private static string? NormalizeDirectoryPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path.Trim())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool IsUnderDirectory(string filePath, string normalizedDirectory)
    {
        if (filePath.Length <= normalizedDirectory.Length)
        {
            return false;
        }

        if (!filePath.StartsWith(normalizedDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var nextChar = filePath[normalizedDirectory.Length];
        return nextChar == Path.DirectorySeparatorChar || nextChar == Path.AltDirectorySeparatorChar;
    }

    private static long SafeGetFileLength(string filePath)
    {
        try
        {
            return new FileInfo(filePath).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FileNotFoundException)
        {
            return 0L;
        }
    }
}
