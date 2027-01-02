using System.Linq;
using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class GachaSummaryReportFormatterTests
{
    [TestMethod]
    public void BuildTextReport_IncludesOverviewPoolsAndCapsRecentGolds()
    {
        var recent = Enumerable.Range(1, 12)
            .Select(i => new GachaGoldEntryInput($"角色{i}", 30 + i, IsLimited: true, IsUp: i % 2 == 1, IsGuaranteed: i % 4 == 0))
            .ToList();

        var rolePool = new GachaPoolSummaryInput(
            PoolName: "角色活动唤取",
            TotalPulls: 420,
            CurrentPity: 12,
            GoldCount: 12,
            AverageGoldPulls: 34.0,
            WinRate: 0.6,
            BestPity: 11,
            WorstPity: 75,
            RecentGolds: recent
        );

        var overview = new GachaOverviewInput(
            AccountLabel: "100001",
            RangeText: "2026.01.01 – 2026.12.31",
            TotalPulls: 420,
            TotalGolds: 12,
            AverageGoldPulls: 34.0,
            OverallWinRate: 0.6,
            Pools: [rolePool],
            SelectedPool: rolePool
        );

        string report = GachaSummaryReportFormatter.BuildTextReport(overview, maxRecentGolds: 8);

        Assert.IsTrue(report.Contains("【Haiyu 鸣潮唤取战报】"));
        Assert.IsTrue(report.Contains("账号：100001"));
        Assert.IsTrue(report.Contains("角色活动唤取：420 抽"));
        Assert.IsTrue(report.Contains("已垫 12 抽"));
        Assert.IsTrue(report.Contains("最欧 11 / 最非 75"));
        Assert.IsTrue(report.Contains("角色1：31 抽 [UP]"));
        Assert.IsTrue(report.Contains("角色4：34 抽 [歪/大保底]"));
        Assert.IsTrue(report.Contains("角色8：38 抽"));
        Assert.IsFalse(report.Contains("角色9：39 抽"));
    }

    [TestMethod]
    public void BuildTextReport_OmitsWinRateWhenNegativeAndEmptyPools()
    {
        var emptyPool = new GachaPoolSummaryInput("新手池", 0, 0, 0, 0, -1, 0, 0, []);
        var overview = new GachaOverviewInput(
            AccountLabel: "",
            RangeText: "暂无抽卡记录",
            TotalPulls: 0,
            TotalGolds: 0,
            AverageGoldPulls: 0,
            OverallWinRate: -1,
            Pools: [emptyPool],
            SelectedPool: null
        );

        string report = GachaSummaryReportFormatter.BuildTextReport(overview);

        Assert.IsTrue(report.Contains("【Haiyu 鸣潮唤取战报】"));
        Assert.IsFalse(report.Contains("不歪率"));
        Assert.IsFalse(report.Contains("新手池"));
        Assert.IsFalse(report.Contains("分池统计"));
    }
}
