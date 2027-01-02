using System;

namespace Waves.Core.Helpers;

public static class MemoryMetricsFormatter
{
    public static string FormatUsagePercent(double usedGb, double totalGb)
    {
        if (!double.IsFinite(usedGb) || !double.IsFinite(totalGb) || totalGb <= 0)
            return "0%";

        double pct = Math.Clamp(usedGb / totalGb * 100.0, 0.0, 100.0);
        return $"{Math.Round(pct, 1):0.#}%";
    }

    public static string FormatUsageDetail(double usedGb, double totalGb)
    {
        if (!double.IsFinite(totalGb) || totalGb <= 0)
            return "等待采样…";

        double used = double.IsFinite(usedGb) ? Math.Clamp(usedGb, 0.0, totalGb) : 0.0;
        return $"{used:0.0} / {totalGb:0.0} GB";
    }

    public static string FormatFreedSummary(double beforeUsedGb, double afterUsedGb)
    {
        if (!double.IsFinite(beforeUsedGb) || !double.IsFinite(afterUsedGb))
            return "内存清理完成";

        double freedGb = beforeUsedGb - afterUsedGb;
        if (freedGb >= 1.0)
            return $"本次已释放 {freedGb:0.00} GB";
        if (freedGb >= 0.01)
            return $"本次已释放 {Math.Round(freedGb * 1024.0):0} MB";

        return "清理完成（当前内存已较充裕）";
    }

    public static string FormatSpeedLimitPreview(double mbPerSecond)
    {
        if (!double.IsFinite(mbPerSecond) || mbPerSecond <= 0)
            return "当前：不限速";

        return $"当前：{mbPerSecond:0.#} MB/s";
    }
}
