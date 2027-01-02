namespace Waves.Core.Helpers;

public static class PunishWeeklyHelper
{
    public static string FormatRemainingTime(long endTimeMs, long nowMs)
    {
        var elapsed = endTimeMs - nowMs;
        if (elapsed <= 0)
        {
            return "已结束";
        }

        var timeSpan = TimeSpan.FromMilliseconds(elapsed);
        return $"{timeSpan.Days}天{timeSpan.Hours}时{timeSpan.Minutes}分";
    }

    public static Dictionary<string, List<TResult>> BuildGroupedTabItems<TTab, TItem, TResult>(
        IEnumerable<TTab>? tabs,
        Func<TTab, string?> keySelector,
        Func<TTab, IEnumerable<TItem>?> itemsSelector,
        Func<TItem, TResult> itemProjector
    )
    {
        var result = new Dictionary<string, List<TResult>>();
        if (tabs is null)
        {
            return result;
        }

        foreach (var tab in tabs)
        {
            var key = keySelector(tab);
            if (string.IsNullOrEmpty(key))
            {
                continue;
            }

            var sourceItems = itemsSelector(tab);
            if (sourceItems is null)
            {
                continue;
            }

            var items = new List<TResult>();
            foreach (var item in sourceItems)
            {
                items.Add(itemProjector(item));
            }

            result[key] = items;
        }

        return result;
    }
}
