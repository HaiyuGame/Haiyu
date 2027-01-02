using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public class GamerSignHelperTests
{
    [TestMethod]
    public void ComputeSummary_Day1Unsigned_PointsToFirstReward()
    {
        var summary = GamerSignHelper.ComputeSummary(totalRewards: 30, signedCount: 0, isSignedToday: false);

        Assert.AreEqual(0, summary.SignedCount);
        Assert.AreEqual(30, summary.RemainingCount);
        Assert.AreEqual(0, summary.NextRewardIndex);
        Assert.IsTrue(summary.HasNextReward);
        Assert.IsFalse(summary.AllClaimed);
    }

    [TestMethod]
    public void ComputeSummary_MidMonthUnsigned_PointsToCurrentIndexNotPrevious()
    {
        var summary = GamerSignHelper.ComputeSummary(totalRewards: 30, signedCount: 5, isSignedToday: false);

        Assert.AreEqual(5, summary.SignedCount);
        Assert.AreEqual(25, summary.RemainingCount);
        Assert.AreEqual(5, summary.NextRewardIndex);
        Assert.IsTrue(summary.HasNextReward);
        Assert.IsFalse(summary.AllClaimed);
    }

    [TestMethod]
    public void ComputeSummary_MidMonthSigned_PointsToNextIndexNotSkippingOne()
    {
        var summary = GamerSignHelper.ComputeSummary(totalRewards: 30, signedCount: 6, isSignedToday: true);

        Assert.AreEqual(6, summary.SignedCount);
        Assert.AreEqual(24, summary.RemainingCount);
        Assert.AreEqual(6, summary.NextRewardIndex);
        Assert.IsTrue(summary.HasNextReward);
        Assert.IsFalse(summary.AllClaimed);
    }

    [TestMethod]
    public void ComputeSummary_AllRewardsClaimed_HasNoNextReward()
    {
        var summary = GamerSignHelper.ComputeSummary(totalRewards: 30, signedCount: 30, isSignedToday: true);

        Assert.AreEqual(30, summary.SignedCount);
        Assert.AreEqual(0, summary.RemainingCount);
        Assert.IsFalse(summary.HasNextReward);
        Assert.IsTrue(summary.AllClaimed);
    }

    [TestMethod]
    public void ResolveSignResultMessage_MapsKnownCodesAndFallback()
    {
        Assert.AreEqual("签到成功", GamerSignHelper.ResolveSignResultMessage(200, "ok"));
        Assert.AreEqual("今日已签到", GamerSignHelper.ResolveSignResultMessage(1511, null));
        Assert.AreEqual("登录状态已过期，请重新登录", GamerSignHelper.ResolveSignResultMessage(220, null));
        Assert.AreEqual("当前签到活动已结束", GamerSignHelper.ResolveSignResultMessage(1505, null));
        Assert.AreEqual("自定义错误", GamerSignHelper.ResolveSignResultMessage(500, "  自定义错误  "));
        Assert.AreEqual("签到失败", GamerSignHelper.ResolveSignResultMessage(null, "  "));
    }
}
