namespace Waves.Core.Helpers;

public sealed record GamerSignRewardSummary(
    int SignedCount,
    int RemainingCount,
    int NextRewardIndex,
    bool HasNextReward,
    bool AllClaimed
);

public static class GamerSignHelper
{
    public static GamerSignRewardSummary ComputeSummary(
        int totalRewards,
        int signedCount,
        bool isSignedToday
    )
    {
        _ = isSignedToday;
        int safeTotal = Math.Max(0, totalRewards);
        int clampedSigned = Math.Clamp(signedCount, 0, safeTotal);
        int remaining = safeTotal - clampedSigned;
        int nextIndex = clampedSigned;
        bool hasNext = nextIndex < safeTotal;
        bool allClaimed = safeTotal > 0 && clampedSigned >= safeTotal;

        return new GamerSignRewardSummary(
            clampedSigned,
            remaining,
            nextIndex,
            hasNext,
            allClaimed
        );
    }

    public static string ResolveSignResultMessage(int? code, string? serverMessage) =>
        code switch
        {
            200 => "签到成功",
            1511 => "今日已签到",
            220 => "登录状态已过期，请重新登录",
            1505 => "当前签到活动已结束",
            _ => !string.IsNullOrWhiteSpace(serverMessage) ? serverMessage.Trim() : "签到失败",
        };
}
