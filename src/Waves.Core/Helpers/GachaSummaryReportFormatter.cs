using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Waves.Core.Helpers;

public sealed record GachaGoldEntryInput(
    string Name,
    int PityCount,
    bool IsLimited,
    bool IsUp,
    bool IsGuaranteed
);

public sealed record GachaPoolSummaryInput(
    string PoolName,
    int TotalPulls,
    int CurrentPity,
    int GoldCount,
    double AverageGoldPulls,
    double WinRate,
    int BestPity,
    int WorstPity,
    IReadOnlyList<GachaGoldEntryInput> RecentGolds
);

public sealed record GachaOverviewInput(
    string AccountLabel,
    string RangeText,
    int TotalPulls,
    int TotalGolds,
    double AverageGoldPulls,
    double OverallWinRate,
    IReadOnlyList<GachaPoolSummaryInput> Pools,
    GachaPoolSummaryInput? SelectedPool
);

public static class GachaSummaryReportFormatter
{
    public static string BuildTextReport(GachaOverviewInput input, int maxRecentGolds = 8)
    {
        var sb = new StringBuilder();
        sb.AppendLine("【Haiyu 鸣潮唤取战报】");

        if (!string.IsNullOrWhiteSpace(input.AccountLabel))
            sb.AppendLine($"账号：{input.AccountLabel.Trim()}");

        if (!string.IsNullOrWhiteSpace(input.RangeText))
            sb.AppendLine($"时间范围：{input.RangeText.Trim()}");

        sb.Append($"总抽数：{input.TotalPulls} 抽 ｜ 5★：{input.TotalGolds} 个");
        if (input.TotalGolds > 0)
            sb.Append($" ｜ 平均出金：{input.AverageGoldPulls:0.0} 抽");
        if (input.OverallWinRate >= 0 && !double.IsNaN(input.OverallWinRate))
            sb.Append($" ｜ 不歪率：{input.OverallWinRate:P0}");
        sb.AppendLine();

        var poolsToShow = input.Pools.Where(p => p.TotalPulls > 0).ToList();
        if (poolsToShow.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("── 分池统计 ──");
            foreach (var pool in poolsToShow)
            {
                sb.Append($"· {pool.PoolName}：{pool.TotalPulls} 抽 ｜ 已垫 {pool.CurrentPity} 抽 ｜ 5★ {pool.GoldCount} 个");
                if (pool.GoldCount > 0)
                    sb.Append($" ｜ 均 {pool.AverageGoldPulls:0.0} 抽");
                if (pool.GoldCount > 0 && pool.BestPity > 0 && pool.WorstPity > 0)
                    sb.Append($"（最欧 {pool.BestPity} / 最非 {pool.WorstPity}）");
                if (pool.WinRate >= 0 && !double.IsNaN(pool.WinRate))
                    sb.Append($" ｜ 不歪率 {pool.WinRate:P0}");
                sb.AppendLine();
            }
        }

        var highlightPool = input.SelectedPool;
        if (highlightPool is not null && highlightPool.RecentGolds.Count > 0 && maxRecentGolds > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"── {highlightPool.PoolName} 近期出金（最多 {maxRecentGolds} 条）──");
            foreach (var gold in highlightPool.RecentGolds.Take(maxRecentGolds))
            {
                var tags = new List<string>(2);
                if (gold.IsLimited)
                    tags.Add(gold.IsUp ? "UP" : "歪");
                if (gold.IsGuaranteed)
                    tags.Add("大保底");

                var tagText = tags.Count > 0 ? $" [{string.Join("/", tags)}]" : string.Empty;
                sb.AppendLine($"· {gold.Name}：{gold.PityCount} 抽{tagText}");
            }
        }

        return sb.ToString().TrimEnd();
    }
}
