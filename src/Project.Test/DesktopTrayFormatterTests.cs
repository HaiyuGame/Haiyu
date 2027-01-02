using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class DesktopTrayFormatterTests
{
    [TestMethod]
    public void FormatUptime_FormatsUnderAndOverOneDay()
    {
        Assert.AreEqual("00:00:00", DesktopTrayFormatter.FormatUptime(TimeSpan.FromSeconds(-5)));
        Assert.AreEqual("01:02:03", DesktopTrayFormatter.FormatUptime(new TimeSpan(1, 2, 3)));
        Assert.AreEqual("2d 03:04:05", DesktopTrayFormatter.FormatUptime(new TimeSpan(2, 3, 4, 5)));
    }

    [TestMethod]
    public void FormatPlayDuration_FormatsSecondsMinutesAndHours()
    {
        Assert.AreEqual("45秒", DesktopTrayFormatter.FormatPlayDuration(TimeSpan.FromSeconds(45)));
        Assert.AreEqual("42分15秒", DesktopTrayFormatter.FormatPlayDuration(new TimeSpan(0, 42, 15)));
        Assert.AreEqual("128小时34分", DesktopTrayFormatter.FormatPlayDuration(new TimeSpan(128, 34, 12)));
    }

    [TestMethod]
    public void FormatTrayTooltip_PriorityOrder_TransferOverCloudOverGameOverIdle()
    {
        string transfer = DesktopTrayFormatter.FormatTrayTooltip(
            "鸣潮官服 下载中",
            56.4,
            "42.5 MB/s",
            isCloudQueueing: true,
            runningGameLabel: "战双官服",
            runningSession: TimeSpan.FromMinutes(20),
            extraActiveCount: 2
        );
        Assert.AreEqual("Haiyu · 鸣潮官服 下载中 56% (42.5 MB/s) (+2)", transfer);

        string cloud = DesktopTrayFormatter.FormatTrayTooltip(
            null,
            null,
            null,
            isCloudQueueing: true,
            runningGameLabel: "战双官服",
            runningSession: TimeSpan.FromMinutes(20),
            extraActiveCount: 1
        );
        Assert.AreEqual("Haiyu · 云鸣潮排队中 (+1)", cloud);

        string game = DesktopTrayFormatter.FormatTrayTooltip(
            null,
            null,
            null,
            isCloudQueueing: false,
            runningGameLabel: "鸣潮官服",
            runningSession: new TimeSpan(1, 2, 3),
            extraActiveCount: 0
        );
        Assert.AreEqual("Haiyu · 鸣潮官服 运行中 01:02:03", game);

        string idle = DesktopTrayFormatter.FormatTrayTooltip(
            null,
            null,
            null,
            isCloudQueueing: false,
            runningGameLabel: null,
            runningSession: null,
            extraActiveCount: 0
        );
        Assert.AreEqual("Haiyu · 后台守护运行中", idle);
    }

    [TestMethod]
    public void FormatTrayTooltip_TruncatesToMaxTrayTooltipLength()
    {
        string longLabel = new('鸣', 200);
        string tooltip = DesktopTrayFormatter.FormatTrayTooltip(
            longLabel,
            99,
            "100 MB/s",
            false,
            null,
            null,
            0
        );

        Assert.IsTrue(tooltip.Length <= DesktopTrayFormatter.MaxTrayTooltipLength);
        Assert.IsTrue(tooltip.EndsWith('…'));
    }
}
