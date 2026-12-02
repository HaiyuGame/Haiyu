using System.Globalization;
using Waves.Core.Models;
using Waves.Core.Services;

namespace Project.Test;

[TestClass]
public sealed class GamePlayTimeTrackerTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public void AddsTimeBeforeHaiyuStartedToLegacyTotal()
    {
        var tracker = new GamePlayTimeTracker("90", null);
        tracker.Record(Start, Start.AddSeconds(120));
        Assert.AreEqual(210L, tracker.TotalSeconds);
    }

    [TestMethod]
    public void PersistedWatermarkPreventsDoubleCountingAfterRestart()
    {
        var tracker = new GamePlayTimeTracker("90", null);
        tracker.Record(Start, Start.AddSeconds(120));
        var settings = tracker.GetSettings();
        var restarted = new GamePlayTimeTracker(settings[GameLocalSettingName.GameRunTotalTime],
            settings[GameLocalSettingName.GameRunRecordedUntilUtc]);
        restarted.Record(Start, Start.AddSeconds(150));
        Assert.AreEqual(240L, restarted.TotalSeconds);
        restarted.Record(Start, Start.AddSeconds(150));
        Assert.AreEqual(240L, restarted.TotalSeconds);
    }

    [TestMethod]
    public void BootstrapAndShippingOverlapCountsOnlyOnce()
    {
        var tracker = new GamePlayTimeTracker(null, null);
        tracker.Record(Start, Start.AddSeconds(10));
        tracker.Record(Start.AddSeconds(5), Start.AddSeconds(20));
        Assert.AreEqual(20L, tracker.TotalSeconds);
    }

    [TestMethod]
    public void NewSessionExcludesIdleTime()
    {
        var tracker = new GamePlayTimeTracker(null, null);
        tracker.Record(Start, Start.AddSeconds(10));
        tracker.Record(Start.AddHours(1), Start.AddHours(1).AddSeconds(20));
        Assert.AreEqual(30L, tracker.TotalSeconds);
    }

    [TestMethod]
    public void FrequentRefreshesKeepSubsecondRemainders()
    {
        var tracker = new GamePlayTimeTracker(null, null);
        for (var i = 1; i <= 100; i++)
            tracker.Record(Start, Start.AddMilliseconds(i * 31));
        Assert.AreEqual(3L, tracker.TotalSeconds);
        Assert.AreEqual(Start.AddSeconds(3), tracker.RecordedUntilUtc);
    }

    [DataTestMethod]
    [DataRow("invalid")]
    [DataRow("-1")]
    public void InvalidHistoricalTotalsDoNotBreakTracking(string value)
    {
        var tracker = new GamePlayTimeTracker(value, "invalid");
        tracker.Record(Start, Start.AddSeconds(10));
        Assert.AreEqual(10L, tracker.TotalSeconds);
    }

    [TestMethod]
    public void LargeHistoricalTotalDoesNotOverflowTimeSpan()
    {
        var tracker = new GamePlayTimeTracker(long.MaxValue.ToString(CultureInfo.InvariantCulture), null);
        tracker.Record(Start, Start.AddSeconds(10));
        Assert.IsTrue(tracker.TotalTime > TimeSpan.Zero);
        Assert.IsTrue(tracker.TotalTime <= TimeSpan.MaxValue);
    }

    [TestMethod]
    public void FutureProcessStartDoesNotAddNegativeTime()
    {
        var tracker = new GamePlayTimeTracker("90", null);
        tracker.Record(Start.AddMinutes(1), Start);
        Assert.AreEqual(90L, tracker.TotalSeconds);
    }
}
