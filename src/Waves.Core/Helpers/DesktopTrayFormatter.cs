using System.Globalization;

namespace Waves.Core.Helpers;

/// <summary>
/// 后台守护进程运行时长、游玩时长与系统托盘悬浮提示格式化辅助类。
/// </summary>
public static class DesktopTrayFormatter
{
    public const int MaxTrayTooltipLength = 127;

    /// <summary>
    /// 格式化后台运行时长（不足 1 天返回 <c>HH:mm:ss</c>，达到 1 天返回 <c>Nd HH:mm:ss</c>）。
    /// </summary>
    public static string FormatUptime(TimeSpan uptime)
    {
        if (uptime < TimeSpan.Zero)
        {
            uptime = TimeSpan.Zero;
        }

        int days = (int)uptime.TotalDays;
        return days > 0
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{days}d {uptime.Hours:D2}:{uptime.Minutes:D2}:{uptime.Seconds:D2}"
            )
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{uptime.Hours:D2}:{uptime.Minutes:D2}:{uptime.Seconds:D2}"
            );
    }

    /// <summary>
    /// 格式化紧凑游玩时长文本（用于灵动岛会话卡片与摘要展示）。
    /// </summary>
    public static string FormatPlayDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        int totalHours = (int)Math.Floor(duration.TotalHours);
        if (totalHours >= 1)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{totalHours}小时{duration.Minutes}分"
            );
        }

        if (duration.Minutes >= 1)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{duration.Minutes}分{duration.Seconds}秒"
            );
        }

        return string.Create(CultureInfo.InvariantCulture, $"{duration.Seconds}秒");
    }

    /// <summary>
    /// 格式化托盘悬浮提示，严格遵循：传输任务 &gt; 云游戏排队 &gt; 正在运行的游戏 &gt; 后台空闲，并截断至 127 字符以内。
    /// </summary>
    public static string FormatTrayTooltip(
        string? activeTransferLabel,
        double? transferPercent,
        string? speedText,
        bool isCloudQueueing,
        string? runningGameLabel,
        TimeSpan? runningSession,
        int extraActiveCount
    )
    {
        string text;
        if (!string.IsNullOrWhiteSpace(activeTransferLabel))
        {
            double pct = transferPercent is { } raw && double.IsFinite(raw)
                ? Math.Clamp(raw, 0.0, 100.0)
                : 0.0;
            bool hasSpeed =
                !string.IsNullOrWhiteSpace(speedText)
                && !string.Equals(speedText, "----", StringComparison.Ordinal);
            text = hasSpeed
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"Haiyu · {activeTransferLabel} {pct:0}% ({speedText})"
                )
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"Haiyu · {activeTransferLabel} {pct:0}%"
                );
        }
        else if (isCloudQueueing)
        {
            text = "Haiyu · 云鸣潮排队中";
        }
        else if (!string.IsNullOrWhiteSpace(runningGameLabel))
        {
            var session = runningSession ?? TimeSpan.Zero;
            if (session < TimeSpan.Zero)
            {
                session = TimeSpan.Zero;
            }
            string clock = FormatUptime(session);
            text = $"Haiyu · {runningGameLabel} 运行中 {clock}";
        }
        else
        {
            text = "Haiyu · 后台守护运行中";
        }

        if (extraActiveCount > 0)
        {
            text = string.Create(CultureInfo.InvariantCulture, $"{text} (+{extraActiveCount})");
        }

        return text.Length <= MaxTrayTooltipLength
            ? text
            : string.Concat(text.AsSpan(0, MaxTrayTooltipLength - 1), "…");
    }
}
