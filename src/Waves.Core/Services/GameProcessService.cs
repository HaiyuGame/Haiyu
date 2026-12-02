using System.ComponentModel;
using Waves.Core.Models.Options;

namespace Waves.Core.Services;

internal readonly record struct GameProcessState(bool IsRunning, DateTime? StartTime, bool IsAvailable = true);

/// <summary>
/// 按安装目录中的完整路径识别游戏进程，不将第三方启动器或其他目录的同名程序视为游戏。
/// </summary>
internal static class GameProcessService
{
    internal static string[] GetExecutablePaths(string gameFolder, GameType gameType)
    {
        if (string.IsNullOrWhiteSpace(gameFolder) || !Path.IsPathFullyQualified(gameFolder))
            throw new ArgumentException("游戏安装目录无效", nameof(gameFolder));

        var executables = gameType switch
        {
            GameType.Waves => StartGameOption.GetWavesExes,
            GameType.Punish => StartGameOption.GetPunishExes,
            _ => throw new ArgumentOutOfRangeException(nameof(gameType)),
        };
        return executables.Select(exe => Path.GetFullPath(Path.Combine(gameFolder, exe))).ToArray();
    }

    internal static GameProcessState GetState(IReadOnlyCollection<string> executablePaths)
    {
        if (!TryGetGameProcessSnapshot(executablePaths, out var processes))
            return new(false, null, false);
        DateTime? earliestStartTime = null;
        foreach (var process in processes)
        {
            if (process.StartTimeUtc is { } startTime
                && (!earliestStartTime.HasValue || startTime < earliestStartTime.Value))
                earliestStartTime = startTime;
        }
        return new(processes.Length > 0, earliestStartTime);
    }

    internal static bool IsGameRunning(IReadOnlyCollection<string> executablePaths)
    {
        if (!TryGetGameProcessSnapshot(executablePaths, out var processes))
            throw new InvalidOperationException("无法查询游戏进程状态");
        return processes.Length > 0;
    }

    private static bool TryGetGameProcessSnapshot(IReadOnlyCollection<string> executablePaths,
        out ProcessScan.ProcessSnapshot[] processes)
    {
        processes = [];
        if (executablePaths.Count == 0)
            return true;
        var targets = executablePaths as string[] ?? executablePaths.ToArray();
        var paths = new string[targets.Length];
        var pathCount = 0;
        foreach (var target in targets)
        {
            if (ProcessScan.TryGetNativePath(target) is { } path)
                paths[pathCount++] = path;
        }
        if (pathCount == 0 || !ProcessScan.TryGetProcessSnapshot(out var snapshot, targets))
            return false;
        var count = 0;
        foreach (var process in snapshot)
        {
            // 直接比较原生路径 span，不为每个候选进程复制完整路径字符串。
            if (ProcessScan.ProcessImagePathMatches(process.Id, paths.AsSpan(0, pathCount)))
                snapshot[count++] = process;
        }
        if (count == 0)
            return true;
        if (count != snapshot.Length)
            Array.Resize(ref snapshot, count);
        processes = snapshot;
        return true;
    }

    internal static async Task<bool> StopAsync(IReadOnlyCollection<string> executablePaths)
    {
        var processes = GetGameProcesses(executablePaths);
        if (processes.Count == 0)
            return false;

        try
        {
            var requiresElevation = false;
            foreach (var process in processes)
            {
                try
                {
                    if (process.HasExited)
                        continue;
                    process.Kill();
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 5)
                {
                    requiresElevation = true;
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                    // 枚举后进程自行退出，无需再处理。
                }
            }

            if (requiresElevation)
                await StopElevatedAsync(executablePaths);
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }

        // 先释放终止操作持有的进程对象，再给内核快照留出收敛时间。
        // 退出信号后的一次快照仍可能命中正在清理的游戏，不能立即报退出失败。
        if (!await WaitForExitAsync(executablePaths, TimeSpan.FromSeconds(10)))
            throw new InvalidOperationException("游戏进程仍在运行");
        return true;
    }

    internal static async Task<bool> WaitForExitAsync(IReadOnlyCollection<string> executablePaths, TimeSpan timeout)
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            if (!IsGameRunning(executablePaths))
                return true;
            var remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
                return false;
            await Task.Delay(remaining < TimeSpan.FromMilliseconds(100) ? remaining : TimeSpan.FromMilliseconds(100));
        }
    }

    private static List<Process> GetGameProcesses(IReadOnlyCollection<string> executablePaths)
    {
        if (!TryGetGameProcessSnapshot(executablePaths, out var snapshot))
            throw new InvalidOperationException("无法查询游戏进程状态");
        var processes = new List<Process>();
        try
        {
            // 只有用户确认强制退出才创建用于结束进程的对象；运行检测不访问进程句柄。
            foreach (var process in snapshot)
            {
                try
                {
                    processes.Add(Process.GetProcessById((int)process.Id));
                }
                catch (ArgumentException)
                {
                    // 系统快照返回后进程已退出。
                }
            }
            return processes;
        }
        catch
        {
            foreach (var process in processes)
                process.Dispose();
            throw;
        }
    }

    private static async Task StopElevatedAsync(IReadOnlyCollection<string> executablePaths)
    {
        // UAC 等待期间 PID 可能复用，提权后重新按完整路径查找，不能直接使用之前的 PID。
        var script = BuildStopScript(executablePaths);
        var encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        using var helper = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe"),
            Arguments = $"-NoProfile -NonInteractive -EncodedCommand {encodedCommand}",
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        }) ?? throw new InvalidOperationException("无法启动管理员进程");
        await helper.WaitForExitAsync();
        if (helper.ExitCode != 0)
            throw new InvalidOperationException("无法结束游戏进程，请检查权限后重试");
    }

    internal static string BuildStopScript(IReadOnlyCollection<string> executablePaths)
    {
        var paths = string.Join(",", executablePaths.Select(path => "'" + path.Replace("'", "''") + "'"));
        return $$"""
            $ErrorActionPreference = 'Stop'
            $paths = @({{paths}})
            $names = @($paths | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) } | Select-Object -Unique)
            $processes = @(Get-Process -Name $names -ErrorAction SilentlyContinue)
            try {
                foreach ($process in $processes) {
                    try {
                        if ($process.HasExited) { continue }
                        if ($paths -contains $process.MainModule.FileName) {
                            $process.Kill()
                            if (-not $process.WaitForExit(10000)) { throw 'Game process did not exit' }
                        }
                    } catch {
                        if (-not $process.HasExited) { throw }
                    }
                }
                exit 0
            } catch {
                exit 1
            } finally {
                foreach ($process in $processes) { $process.Dispose() }
            }
            """;
    }
}
