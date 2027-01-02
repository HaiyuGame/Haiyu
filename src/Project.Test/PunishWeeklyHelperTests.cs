using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public class PunishWeeklyHelperTests
{
    [TestMethod]
    public void FormatRemainingTime_PositiveElapsed_FormatsDaysHoursMinutes()
    {
        var duration = TimeSpan.FromDays(2) + TimeSpan.FromHours(5) + TimeSpan.FromMinutes(17);
        var result = PunishWeeklyHelper.FormatRemainingTime((long)duration.TotalMilliseconds + 1000, 1000);
        Assert.AreEqual("2天5时17分", result);
    }

    [TestMethod]
    public void FormatRemainingTime_ZeroOrNegativeElapsed_ReturnsEnded()
    {
        Assert.AreEqual("已结束", PunishWeeklyHelper.FormatRemainingTime(5000, 5000));
        Assert.AreEqual("已结束", PunishWeeklyHelper.FormatRemainingTime(4999, 5000));
    }

    [TestMethod]
    public void BuildGroupedTabItems_MultipleTabs_IsolatesListsPerTab()
    {
        var tabs = new[]
        {
            new FakeTab("alpha", ["a1", "a2"]),
            new FakeTab(" beta ", ["b1"]),
            new FakeTab("", ["ignored"]),
            new FakeTab("empty", null),
        };

        var grouped = PunishWeeklyHelper.BuildGroupedTabItems(
            tabs,
            tab => tab.Name?.Trim(),
            tab => tab.Items,
            item => item.ToUpperInvariant()
        );

        Assert.AreEqual(2, grouped.Count);
        CollectionAssert.AreEqual(new[] { "A1", "A2" }, grouped["alpha"]);
        CollectionAssert.AreEqual(new[] { "B1" }, grouped["beta"]);
        Assert.IsFalse(ReferenceEquals(grouped["alpha"], grouped["beta"]));
    }

    [TestMethod]
    public void BuildGroupedTabItems_NullTabs_ReturnsEmptyDictionary()
    {
        var grouped = PunishWeeklyHelper.BuildGroupedTabItems<FakeTab, string, string>(
            null,
            tab => tab.Name,
            tab => tab.Items,
            item => item
        );

        Assert.AreEqual(0, grouped.Count);
    }

    private sealed record FakeTab(string? Name, string[]? Items);
}
