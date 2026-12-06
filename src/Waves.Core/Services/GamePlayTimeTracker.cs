using System.Globalization;

namespace Waves.Core.Services;

/// <summary>累计已观察到的游戏运行区间，使用持久化水位避免重启 Haiyu 后重复计时。</summary>
internal sealed class GamePlayTimeTracker
{
    private const long MaxSeconds = long.MaxValue / TimeSpan.TicksPerSecond;
    internal long TotalSeconds { get; private set; }
    internal DateTime RecordedUntilUtc { get; private set; }
    internal TimeSpan TotalTime => TimeSpan.FromTicks(TotalSeconds * TimeSpan.TicksPerSecond);

    internal GamePlayTimeTracker(string? totalSeconds, string? recordedUntilUtc)
    {
        if (long.TryParse(totalSeconds, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
            TotalSeconds = Math.Clamp(seconds, 0, MaxSeconds);
        if (DateTime.TryParse(recordedUntilUtc, CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind, out var timestamp) && timestamp.Kind == DateTimeKind.Utc)
            RecordedUntilUtc = timestamp;
    }

    internal void Record(DateTime startUtc, DateTime endUtc)
    {
        if (startUtc > endUtc || RecordedUntilUtc > endUtc)
            return;
        var from = startUtc > RecordedUntilUtc ? startUtc : RecordedUntilUtc;
        var seconds = (endUtc - from).Ticks / TimeSpan.TicksPerSecond;
        TotalSeconds += Math.Min(seconds, MaxSeconds - TotalSeconds);
        // 只推进已统计的整秒，轮询时不丢失不足一秒的余量。
        RecordedUntilUtc = from.AddTicks(seconds * TimeSpan.TicksPerSecond);
    }

    internal Dictionary<string, string> GetSettings() => new()
    {
        [GameLocalSettingName.GameRunTotalTime] = TotalSeconds.ToString(CultureInfo.InvariantCulture),
        [GameLocalSettingName.GameRunRecordedUntilUtc] = RecordedUntilUtc.ToString("O", CultureInfo.InvariantCulture),
    };
}
