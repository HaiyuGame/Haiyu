using Waves.Api.Models.CloudGame;
using Waves.Core.Helpers;

namespace Project.Test;

[TestClass]
public sealed class CloudNodeSortingHelperTests
{
    [TestMethod]
    public void GetEffectiveLatency_FallsBackAndHandlesInvalidValues()
    {
        Assert.AreEqual(int.MaxValue, CloudNodeSortingHelper.GetEffectiveLatency(null));
        Assert.AreEqual(int.MaxValue, CloudNodeSortingHelper.GetEffectiveLatency(new CloudGameNode { RegionDelay = 0 }));
        Assert.AreEqual(42, CloudNodeSortingHelper.GetEffectiveLatency(new CloudGameNode { RegionDelay = 42 }));

        var withNodeDelay = new CloudGameNode
        {
            RegionDelay = 100,
            NodeList = [new NodeList { NodeId = "n1", Delay = 15 }, new NodeList { NodeId = "n2", Delay = 10 }],
        };
        Assert.AreEqual(25, CloudNodeSortingHelper.GetEffectiveLatency(withNodeDelay));
    }

    [TestMethod]
    public void SortByLowestLatencyAndPickRecommended_OrdersByLatencyThenScore()
    {
        var invalid = new CloudGameNode { RegionName = "未知节点", RegionDelay = 0, RegionScore = 99 };
        var slow = new CloudGameNode { RegionName = "慢节点", RegionDelay = 80, RegionScore = 95 };
        var fastLowScore = new CloudGameNode { RegionName = "快A", RegionDelay = 20, RegionScore = 60 };
        var fastHighScore = new CloudGameNode { RegionName = "快B", RegionDelay = 20, RegionScore = 90 };

        var sorted = CloudNodeSortingHelper.SortByLowestLatency([invalid, slow, fastLowScore, fastHighScore]);
        Assert.AreEqual("快B", sorted[0].RegionName);
        Assert.AreEqual("快A", sorted[1].RegionName);
        Assert.AreEqual("慢节点", sorted[2].RegionName);
        Assert.AreEqual("未知节点", sorted[3].RegionName);

        Assert.AreEqual("快B", CloudNodeSortingHelper.PickRecommendedNode([invalid, slow, fastLowScore, fastHighScore])?.RegionName);
        Assert.IsNull(CloudNodeSortingHelper.PickRecommendedNode([]));
        Assert.IsNull(CloudNodeSortingHelper.PickRecommendedNode(null));
    }
}
