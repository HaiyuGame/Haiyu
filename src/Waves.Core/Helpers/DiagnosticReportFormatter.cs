using System;
using System.Collections.Generic;
using System.Text;

namespace Waves.Core.Helpers;

public sealed record DiagnosticReportInput(
    string AppVersion,
    string OsDescription,
    string ProcessArchitecture,
    string FrameworkDescription,
    string WindowsAppSdkVersion,
    string RunType,
    bool SatoriGc,
    string WebViewRuntime,
    bool DesktopLifeOnline,
    int DesktopLifePid,
    long DesktopLifeUptimeSeconds,
    long DesktopLifeWorkingSetBytes,
    long DesktopLifeManagedHeapBytes,
    int ActiveTransferCount,
    int RunningGameCount,
    IReadOnlyList<string> ActiveGameKeys,
    int ActiveTaskCount,
    bool IsCloudQueueing,
    bool IsAbiRunning,
    long WebCacheBytes,
    long MusicCacheBytes,
    long WallpaperCacheBytes,
    long AppLogsBytes
);

public static class DiagnosticReportFormatter
{
    public static string RedactUserPaths(string text, string? userProfilePath = null)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        string? profile = userProfilePath ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(profile))
            return text;

        string trimmed = profile.TrimEnd('\\', '/');
        if (string.IsNullOrEmpty(trimmed))
            return text;

        string result = text.Replace(trimmed, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        string forwardSlash = trimmed.Replace('\\', '/');
        if (!string.Equals(forwardSlash, trimmed, StringComparison.OrdinalIgnoreCase))
        {
            result = result.Replace(forwardSlash, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        return result;
    }

    public static string BuildReport(DiagnosticReportInput input, string? userProfilePath = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("【Haiyu 诊断报告】");
        sb.AppendLine($"生成时间：{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine();

        sb.AppendLine("## 应用与运行环境");
        sb.AppendLine($"- Haiyu 版本：{input.AppVersion}");
        sb.AppendLine($"- 操作系统：{input.OsDescription} ({input.ProcessArchitecture})");
        sb.AppendLine($"- .NET 运行时：{input.FrameworkDescription} ({input.RunType})");
        sb.AppendLine($"- Windows App SDK：{input.WindowsAppSdkVersion}");
        sb.AppendLine($"- Satori GC：{(input.SatoriGc ? "启用" : "未启用")}");
        sb.AppendLine($"- WebView2：{input.WebViewRuntime}");
        sb.AppendLine();

        sb.AppendLine("## DesktopLife 后台进程");
        if (input.DesktopLifeOnline)
        {
            string uptime = DesktopTrayFormatter.FormatUptime(
                TimeSpan.FromSeconds(Math.Max(0, input.DesktopLifeUptimeSeconds))
            );
            sb.AppendLine($"- 状态：在线 (PID {input.DesktopLifePid} · 已运行 {uptime})");
            sb.AppendLine($"- 工作集：{StorageSizeHelper.FormatByteSize(input.DesktopLifeWorkingSetBytes)}");
            sb.AppendLine($"- 托管堆：{StorageSizeHelper.FormatByteSize(input.DesktopLifeManagedHeapBytes)}");
            sb.AppendLine($"- ABI 运行时：{(input.IsAbiRunning ? "运行中" : "未启动")}");
        }
        else
        {
            sb.AppendLine("- 状态：离线 / 未响应");
        }
        sb.AppendLine();

        sb.AppendLine("## 活跃任务与游戏");
        sb.AppendLine($"- 活跃传输：{input.ActiveTransferCount}");
        sb.AppendLine($"- 调度任务：{input.ActiveTaskCount}");
        sb.AppendLine($"- 运行中游戏：{input.RunningGameCount}");
        if (input.ActiveGameKeys is { Count: > 0 })
            sb.AppendLine($"- 活跃通道：{string.Join(", ", input.ActiveGameKeys)}");
        sb.AppendLine($"- 云鸣潮排队：{(input.IsCloudQueueing ? "是" : "否")}");
        sb.AppendLine();

        long totalCache =
            Math.Max(0, input.WebCacheBytes)
            + Math.Max(0, input.MusicCacheBytes)
            + Math.Max(0, input.WallpaperCacheBytes)
            + Math.Max(0, input.AppLogsBytes);
        sb.AppendLine("## 本地缓存占用");
        sb.AppendLine($"- 合计：{StorageSizeHelper.FormatByteSize(totalCache)}");
        sb.AppendLine($"- WebView2 网页缓存：{StorageSizeHelper.FormatByteSize(input.WebCacheBytes)}");
        sb.AppendLine($"- 音乐与封面缓存：{StorageSizeHelper.FormatByteSize(input.MusicCacheBytes)}");
        sb.AppendLine($"- 壁纸缓存：{StorageSizeHelper.FormatByteSize(input.WallpaperCacheBytes)}");
        sb.AppendLine($"- 应用运行日志：{StorageSizeHelper.FormatByteSize(input.AppLogsBytes)}");

        return RedactUserPaths(sb.ToString().TrimEnd(), userProfilePath);
    }
}
