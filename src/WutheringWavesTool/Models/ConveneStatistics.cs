using Waves.Api.Helper;
using Waves.Api.Models.Enums;
using Waves.Api.Models.Record;
using Waves.Api.Models.Wrappers;

namespace Haiyu.Models;

internal enum GoldKind { Standard, Direct, Miss, Guaranteed, Weapon, Unknown }

internal sealed record GoldPull(RecordCardItemWrapper Item, int Position, int Pulls, int Cost, GoldKind Kind);

internal sealed class ConvenePool
{
    // WuwaTracker model, https://www.bilibili.com/opus/936615544201674759
    public const double GoldMean = 54.1, CharacterMean = GoldMean * 1.5, FourRate = 0.1221;
    public int Id { get; }
    public string Name { get; }
    public bool Reported { get; }
    public bool Known => Id is >= 1 and <= 13;
    public bool Weapon => Id is 2 or 4 or 9 or 11 or 13;
    public bool HasFifty { get; }
    public bool Featured => HasFifty || Id is 2 or 9 or 11 or 13;
    public int Limit => Id switch { 5 => 50, 7 => 0, _ => Known ? 80 : 0 };
    public bool Finished => Id switch
    {
        5 or 6 or 7 or 9 => Gold.Count > 0,
        8 => Ups > 0,
        _ => false
    };
    public bool Uncertain => Gold.Any(g => g.Kind == GoldKind.Unknown);
    public int Pending => Pity + (Guaranteed ? Gold[^1].Pulls : 0);
    public string Group => Id switch
    {
        1 or 2 => "活动", 3 or 4 => "常驻", 5 or 6 => "新手", 7 => "感恩",
        8 or 9 => "新旅", 10 or 11 => ThemeVerified ? "边缘行者" : "联动主题待核对",
        12 or 13 => "忆旅", _ => "未知类型"
    };
    public bool ThemeVerified { get; }
    public bool Invalid => (Limit > 0 && (Gold.Any(g => g.Pulls > Limit) || (!Finished && Pity >= Limit)))
        || (Id is 10 or 11 && !ThemeVerified)
        || (Id is 5 or 6 or 7 or 8 or 9 && Gold.Count > (Id == 8 ? 2 : 1));
    public bool HasReference => Id is 1 or 2 or 3 or 4 or 6;
    public int Count { get; }
    public int Fours { get; }
    public List<GoldPull> Gold { get; } = [];
    public SortedDictionary<DateTime,int> Days { get; } = [];
    public int Wins { get; }
    public int Misses { get; }
    public int Longest { get; }
    public bool Guaranteed => Gold.LastOrDefault()?.Kind == GoldKind.Miss;
    public int Completed => Gold.LastOrDefault()?.Position ?? 0;
    public int Pity => Count - Completed;
    public int Ups => Gold.Count(g => g.Cost > 0);
    public double? Average => Invalid || Gold.Count == 0 ? null : (double)Completed / Gold.Count;
    public double? UpAverage => Invalid || Ups == 0 ? null : (double)Gold.Sum(g => g.Cost) / Ups;
    public double? WinRate => Invalid || Wins + Misses == 0 ? null : (double)Wins / (Wins + Misses);

    // Official Reverb I/II: non-target drops exclude the entire selectable roster.
    // Use server-local record timestamps. Never assume a future roster.
    private static bool? IsUp(int id, RecordCardItemWrapper item)
    {
        int r = item.ResourceId;
        if (r <= 0) return null;
        if (id == 12)
        {
            var t = item.RecordTime;
            if (t >= new DateTime(2026,7,9) && t < new DateTime(2026,8,19,12,0,0))
                return r is 1404 or 1302 or 1304 or 1205 or 1105 or 1305;
            if (t >= new DateTime(2026,11,12) && t < new DateTime(2026,12,21,12,0,0))
                return r is 1603 or 1606 or 1506 or 1206;
            return null;
        }
        if (id == 10) return r is 1511 or 1308;
        if (id == 8)
        {
            if (RecordHelper.IsResident(r)) return false;
            // Both cohorts may overlap when the New Voyage offer changes.
            return r is 1404 or 1302 or 1304 or 1205 or 1105 or 1305 or 1505 or 1603
                or 1409 or 1407 or 1608 or 1306 or 1410 or 1507 or 1506 or 1206 ? true : null;
        }
        return !RecordHelper.IsResident(r);
    }

    private static bool IsEdgerunners(DateTime t) =>
        (t >= new DateTime(2026,6,8) && t < new DateTime(2026,7,9,12,0,0)) ||
        (t >= new DateTime(2026,12,22) && t < new DateTime(2027,2,1,12,0,0));

    private ConvenePool(WavesAnalysisPlayerCardItem pool)
    {
        Id = pool.PoolType;
        HasFifty = pool.IsFlage();
        Reported = pool.Resource != null;
        Name = pool.GetRecordNavItem().DisplayName;
        ThemeVerified = Id is not (10 or 11) || (pool.Resource ?? []).All(x => IsEdgerunners(x.RecordTime));
        bool upStartKnown = true, priorUnknown = false;
        int last = 0, lastUp = 0, streak = 0;
        // Preserve Haiyu's newest-first order within each timestamp, including ten-pulls.
        foreach (var item in (pool.Resource ?? []).OrderByDescending(i => i.RecordTime).Reverse())
        {
            Count++;
            var day = item.RecordTime.Date;
            if (day != default)
                Days[day] = Days.GetValueOrDefault(day) + 1;
            if (item.QualityLevel == 4) Fours++;
            if (item.QualityLevel != 5) continue;

            var kind = GoldKind.Standard;
            if (HasFifty)
            {
                bool? up = ThemeVerified ? IsUp(Id, item) : null;
                if (up == null || (up == false && Guaranteed) || (up == true && priorUnknown))
                {
                    kind = GoldKind.Unknown;
                    streak = 0;
                    priorUnknown = up != true;
                    upStartKnown = false;
                }
                else if (up == false)
                {
                    upStartKnown = true;
                    priorUnknown = false;
                    kind = GoldKind.Miss;
                    Misses++;
                    Longest = Math.Max(Longest, ++streak);
                }
                else if (Guaranteed) kind = GoldKind.Guaranteed;
                else
                {
                    kind = GoldKind.Direct;
                    Wins++;
                    streak = 0;
                }
            }
            else if (Featured) kind = ThemeVerified ? GoldKind.Weapon : GoldKind.Unknown;
            int cost = upStartKnown && (kind is GoldKind.Weapon or GoldKind.Direct or GoldKind.Guaranteed)
                ? Count - lastUp : 0;
            if (kind == GoldKind.Unknown)
            {
                lastUp = Count;
                upStartKnown = !priorUnknown;
            }
            Gold.Add(new(item, Count, Count - last, cost, kind));
            if (cost > 0) lastUp = Count;
            last = Count;
        }
    }

    public static ConvenePool[] From(WavesAnalysisPlayerCard card, bool includeEmpty = false)
    {
        var groups = (card.Items ?? []).GroupBy(p => p.PoolType)
            .ToDictionary(g => g.Key, g => g.Aggregate((a,b) => a.Merge(b)));
        if (includeEmpty)
            foreach (var type in CardPoolTypeValues.All)
                groups.TryAdd((int)type, new WavesAnalysisPlayerCardItem { PoolType = (int)type });
        return groups.Values.OrderBy(p => p.PoolType)
            .Select(p => new ConvenePool(p)).Where(p => includeEmpty || p.Count > 0).ToArray();
    }

    public static (int Ups, double? Average, double? WinRate) FeaturedTotal(IEnumerable<ConvenePool> pools)
    {
        var parts = pools.Where(p => p.Featured && !p.Invalid).ToArray();
        int ups = parts.Sum(p => p.Ups), wins = parts.Sum(p => p.Wins);
        int trials = wins + parts.Sum(p => p.Misses);
        return (ups, ups == 0 ? null : (double)parts.Sum(p => p.Gold.Sum(g => g.Cost)) / ups,
            trials == 0 ? null : (double)wins / trials);
    }

    public static (int Count, int Gold, double? Average, double? Rate) Total(IEnumerable<ConvenePool> pools)
    {
        int count = 0, gold = 0, completed = 0;
        bool valid = true;
        foreach (var p in pools)
        {
            if (p.Invalid) valid = false;
            count += p.Count;
            gold += p.Gold.Count;
            completed += p.Completed;
        }
        return (count, gold, !valid || gold == 0 ? null : (double)completed / gold,
            count == 0 ? null : (double)gold / count);
    }
}
