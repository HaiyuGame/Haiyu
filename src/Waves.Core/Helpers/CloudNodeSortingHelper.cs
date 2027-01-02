using System;
using System.Collections.Generic;
using System.Linq;
using Waves.Api.Models.CloudGame;

namespace Waves.Core.Helpers;

public static class CloudNodeSortingHelper
{
    public static int GetEffectiveLatency(CloudGameNode? node)
    {
        if (node is null)
            return int.MaxValue;
        if (node.Delay > 0)
            return node.Delay;
        if (node.RegionDelay > 0)
            return node.RegionDelay;
        return int.MaxValue;
    }

    public static IReadOnlyList<CloudGameNode> SortByLowestLatency(IEnumerable<CloudGameNode>? nodes)
    {
        if (nodes is null)
            return Array.Empty<CloudGameNode>();

        return nodes
            .Where(static n => n is not null)
            .OrderBy(GetEffectiveLatency)
            .ThenByDescending(static n => n.RegionScore)
            .ThenBy(static n => n.RegionName ?? string.Empty, StringComparer.Ordinal)
            .ToArray();
    }

    public static CloudGameNode? PickRecommendedNode(IEnumerable<CloudGameNode>? nodes) =>
        SortByLowestLatency(nodes).FirstOrDefault();
}
