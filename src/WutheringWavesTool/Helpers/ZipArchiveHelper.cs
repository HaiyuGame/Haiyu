using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Text;

namespace Haiyu.Helpers;

public static class ZipArchiveHelper
{
    public static async Task UnZipFileAsync(
        string fileArchive,
        string targetFolder,
        IProgress<double> progress,
        CancellationToken token = default
    )
    {
        ArgumentNullException.ThrowIfNull(fileArchive);
        ArgumentNullException.ThrowIfNull(targetFolder);
        Directory.CreateDirectory(targetFolder);
        await using (
            FileStream fs = new FileStream(
                fileArchive,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                8192,
                true
            )
        )

        using (ZipArchive archive = new ZipArchive(fs, ZipArchiveMode.Read, false))
        {
            int totalEntries = archive.Entries.Count;
            if (totalEntries == 0)
            {
                progress?.Report(1.0);
                return;
            }

            long totalUncompressedSize = 0;
            long processedSize = 0;

            foreach (var entry in archive.Entries)
            {
                totalUncompressedSize += entry.Length;
            }

            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetFolder))
                + Path.DirectorySeparatorChar;
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                var destinationPath = Path.GetFullPath(entry.FullName, root);
                if (!destinationPath.StartsWith(root, StringComparison.Ordinal))
                    throw new InvalidDataException("ZIP 条目超出导入目录。");

                if (string.IsNullOrEmpty(entry.Name) || entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    Directory.CreateDirectory(destinationPath);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
                await ExtractEntryAsync(entry, destinationPath, token).ConfigureAwait(false);
                processedSize += entry.Length;
                if (totalUncompressedSize > 0)
                    progress?.Report((double)processedSize / totalUncompressedSize);
            }
            progress?.Report(1.0);
        }
    }

    private static async Task ExtractEntryAsync(
        ZipArchiveEntry entry,
        string destinationPath,
        CancellationToken token
    )
    {
        await using (
            FileStream output = new FileStream(
                destinationPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                8192,
                FileOptions.Asynchronous | FileOptions.SequentialScan
            )
        )

        await using (Stream input = entry.Open())
        {
            await input.CopyToAsync(output, 81920, token); // 80KB 缓冲区平衡性能与内存
            await output.FlushAsync(token);
        }
    }
}
