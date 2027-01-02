using System;
using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class MusicSleepTimerFormatterTests
{
    [TestMethod]
    public void FormatRemaining_ZeroOrNegative_ReturnsDoubleZero()
    {
        Assert.AreEqual("00:00", MusicSleepTimerFormatter.FormatRemaining(TimeSpan.Zero));
        Assert.AreEqual("00:00", MusicSleepTimerFormatter.FormatRemaining(TimeSpan.FromSeconds(-5)));
    }

    [TestMethod]
    public void FormatRemaining_CeilsFractionalSeconds()
    {
        Assert.AreEqual("00:01", MusicSleepTimerFormatter.FormatRemaining(TimeSpan.FromMilliseconds(100)));
        Assert.AreEqual("15:00", MusicSleepTimerFormatter.FormatRemaining(TimeSpan.FromSeconds(899.2)));
    }

    [TestMethod]
    public void FormatRemaining_FormatsMinutesAndHours()
    {
        Assert.AreEqual("04:05", MusicSleepTimerFormatter.FormatRemaining(TimeSpan.FromSeconds(245)));
        Assert.AreEqual("1:00:00", MusicSleepTimerFormatter.FormatRemaining(TimeSpan.FromHours(1)));
        Assert.AreEqual("1:02:03", MusicSleepTimerFormatter.FormatRemaining(new TimeSpan(1, 2, 3)));
    }
}
