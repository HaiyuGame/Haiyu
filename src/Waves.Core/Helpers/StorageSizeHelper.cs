using System;
using System.IO;

namespace Waves.Core.Helpers;

public readonly record struct DirectoryUsageSnapshot(long Bytes, int FileCount, bool Exists);

public readonly record struct DirectoryCleanupResult(
    long FreedBytes,
    int DeletedFiles,
    int SkippedFiles,
    long RemainingBytes
);

public static class StorageSizeHelper
{
    public static DirectoryUsageSnapshot MeasureDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return new DirectoryUsageSnapshot(0, 0, false);

        long bytes = 0;
        int fileCount = 0;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        try
        {
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", options))
            {
                try
                {
                    bytes += file.Length;
                    fileCount++;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        return new DirectoryUsageSnapshot(bytes, fileCount, true);
    }

    public static DirectoryCleanupResult CleanDirectorySafe(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return new DirectoryCleanupResult(0, 0, 0, 0);

        long freedBytes = 0;
        int deletedFiles = 0;
        int skippedFiles = 0;
        var fileOptions = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };

        try
        {
            foreach (var file in new DirectoryInfo(path).EnumerateFiles("*", fileOptions))
            {
                long length = 0;
                try
                {
                    length = file.Length;
                    file.Delete();
                    freedBytes += length;
                    deletedFiles++;
                }
                catch (IOException)
                {
                    skippedFiles++;
                }
                catch (UnauthorizedAccessException)
                {
                    skippedFiles++;
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        TryDeleteEmptySubdirectories(path);
        var remaining = MeasureDirectory(path);
        return new DirectoryCleanupResult(freedBytes, deletedFiles, skippedFiles, remaining.Bytes);
    }

    public static string FormatByteSize(long bytes)
    {
        if (bytes < 0)
            bytes = 0;

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unitIndex = 0;
        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{bytes} B"
            : value >= 100
                ? $"{value:0.#} {units[unitIndex]}"
                : $"{value:0.##} {units[unitIndex]}";
    }

    private static void TryDeleteEmptySubdirectories(string rootPath)
    {
        try
        {
            foreach (var dir in Directory.GetDirectories(rootPath))
            {
                TryDeleteEmptySubdirectories(dir);
                try
                {
                    if (Directory.GetFileSystemEntries(dir).Length == 0)
                        Directory.Delete(dir, recursive: false);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
