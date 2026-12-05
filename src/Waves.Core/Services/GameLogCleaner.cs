using Waves.Core.Models.Options;

namespace Waves.Core.Services;

/// <summary>清理鸣潮日志，保留日志目录并逐项处理失败；不沿目录联接越出游戏目录。</summary>
internal static class GameLogCleaner
{
    internal static Task<int> CleanAsync(string gameFolder, LoggerService logger) => Task.Run(() =>
    {
        var cleaned = 0;
        foreach (var relative in StartGameOption.WavesLogFolders)
        {
            var target = Path.Combine(gameFolder, relative);
            try
            {
                if (!Directory.Exists(target))
                    continue;
                var current = gameFolder;
                var linked = false;
                foreach (var segment in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                {
                    current = Path.Combine(current, segment);
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    {
                        linked = true;
                        break;
                    }
                }
                if (linked)
                {
                    logger.WriteWarning($"跳过经目录联接访问的日志目录：{target}");
                    continue;
                }
                if (DeleteContents(new DirectoryInfo(target), logger))
                    cleaned++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.WriteWarning($"清理游戏日志目录失败：{target}，{ex.Message}");
            }
        }
        return cleaned;
    });

    private static bool DeleteContents(DirectoryInfo directory, LoggerService logger)
    {
        var completed = true;
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            try
            {
                if (entry is DirectoryInfo child && (entry.Attributes & FileAttributes.ReparsePoint) == 0)
                {
                    if (!DeleteContents(child, logger))
                    {
                        completed = false;
                        continue;
                    }
                }
                // 删除子链接本身，不递归进入链接指向的位置。
                entry.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                completed = false;
                logger.WriteWarning($"清理游戏日志失败：{entry.FullName}，{ex.Message}");
            }
        }
        return completed;
    }
}
