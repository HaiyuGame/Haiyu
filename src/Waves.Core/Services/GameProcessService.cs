using System.ComponentModel;
using Waves.Core.Models.Options;

namespace Waves.Core.Services;

internal readonly record struct GameProcessState(bool IsRunning, DateTime? StartTime);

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
        var processes = GetGameProcesses(executablePaths);
        try
        {
            if (processes.Count == 0)
                return new(false, null);

            var startTimes = ProcessScan.TryGetProcessStartTimes(
                processes.Select(process => (uint)process.Id).ToArray()
            );
            DateTime? earliestStartTime = null;
            foreach (var process in processes)
            {
                DateTime? startTime = null;
                if (startTimes.TryGetValue((uint)process.Id, out var queriedStartTime))
                {
                    startTime = queriedStartTime;
                }
                else
                {
                    try
                    {
                        startTime = process.StartTime.ToUniversalTime();
                    }
                    catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                    {
                        // 无法读取创建时间时仍保留运行状态。
                    }
                }

                if (startTime.HasValue && (!earliestStartTime.HasValue || startTime < earliestStartTime))
                    earliestStartTime = startTime;
            }
            return new(true, earliestStartTime);
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    internal static bool IsGameRunning(IReadOnlyCollection<string> executablePaths)
    {
        var processes = GetGameProcesses(executablePaths);
        foreach (var process in processes)
            process.Dispose();
        return processes.Count > 0;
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

            if (IsGameRunning(executablePaths))
                throw new InvalidOperationException("游戏进程仍在运行");
            return true;
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    private static List<Process> GetGameProcesses(IReadOnlyCollection<string> executablePaths)
    {
        var paths = executablePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates = paths.Select(Path.GetFileNameWithoutExtension)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(name => Process.GetProcessesByName(name!))
            .ToArray();
        var matches = new List<Process>();
        try
        {
            foreach (var process in candidates)
            {
                try
                {
                    var path = ProcessScan.TryGetProcessPath((uint)process.Id);
                    if (path != null && paths.Contains(path))
                        matches.Add(process);
                }
                catch (Win32Exception) when (process.HasExited)
                {
                    // 只忽略已退出的进程；无法确认路径时不能退回按进程名结束。
                }
            }
            return matches;
        }
        catch
        {
            foreach (var process in matches)
                process.Dispose();
            throw;
        }
        finally
        {
            foreach (var process in candidates)
            {
                if (!matches.Contains(process))
                    process.Dispose();
            }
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
