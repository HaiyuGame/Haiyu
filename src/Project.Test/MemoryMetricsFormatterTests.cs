using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class MemoryMetricsFormatterTests
{
    [TestMethod]
    public void FormatUsagePercent_HandlesEdgeCasesAndClamping()
    {
        Assert.AreEqual("0%", MemoryMetricsFormatter.FormatUsagePercent(4, 0));
        Assert.AreEqual("0%", MemoryMetricsFormatter.FormatUsagePercent(4, -10));
        Assert.AreEqual("0%", MemoryMetricsFormatter.FormatUsagePercent(double.NaN, 16));
        Assert.AreEqual("50%", MemoryMetricsFormatter.FormatUsagePercent(8, 16));
        Assert.AreEqual("62.5%", MemoryMetricsFormatter.FormatUsagePercent(10, 16));
        Assert.AreEqual("100%", MemoryMetricsFormatter.FormatUsagePercent(24, 16));
    }

    [TestMethod]
    public void FormatUsageDetail_FormatsValidAndInvalidTotals()
    {
        Assert.AreEqual("等待采样…", MemoryMetricsFormatter.FormatUsageDetail(4, 0));
        Assert.AreEqual("等待采样…", MemoryMetricsFormatter.FormatUsageDetail(4, double.NaN));
        Assert.AreEqual("0.0 / 32.0 GB", MemoryMetricsFormatter.FormatUsageDetail(-2, 32));
        Assert.AreEqual("12.4 / 32.0 GB", MemoryMetricsFormatter.FormatUsageDetail(12.4, 32));
    }

    [TestMethod]
    public void FormatFreedSummary_FormatsGbMbAndMinimalDeltas()
    {
        Assert.AreEqual("内存清理完成", MemoryMetricsFormatter.FormatFreedSummary(double.NaN, 8));
        Assert.AreEqual("本次已释放 1.50 GB", MemoryMetricsFormatter.FormatFreedSummary(12.5, 11.0));
        Assert.AreEqual("本次已释放 512 MB", MemoryMetricsFormatter.FormatFreedSummary(10.5, 10.0));
        Assert.AreEqual("清理完成（当前内存已较充裕）", MemoryMetricsFormatter.FormatFreedSummary(10.0, 10.2));
    }

    [TestMethod]
    public void FormatSpeedLimitPreview_FormatsUnlimitedAndValues()
    {
        Assert.AreEqual("当前：不限速", MemoryMetricsFormatter.FormatSpeedLimitPreview(0));
        Assert.AreEqual("当前：不限速", MemoryMetricsFormatter.FormatSpeedLimitPreview(-5));
        Assert.AreEqual("当前：不限速", MemoryMetricsFormatter.FormatSpeedLimitPreview(double.NaN));
        Assert.AreEqual("当前：20 MB/s", MemoryMetricsFormatter.FormatSpeedLimitPreview(20));
        Assert.AreEqual("当前：12.5 MB/s", MemoryMetricsFormatter.FormatSpeedLimitPreview(12.5));
    }
}
