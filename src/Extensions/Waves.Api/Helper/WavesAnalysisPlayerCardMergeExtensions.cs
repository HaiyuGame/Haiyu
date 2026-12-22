using Waves.Api.Models.Record;
using Waves.Api.Models.Wrappers;

namespace Waves.Api.Helper;

public static class WavesAnalysisPlayerCardMergeExtensions
{
    extension(WavesAnalysisPlayerCardItem item)
    {
        /// <summary>
        /// 合并去重
        /// </summary>
        /// <param name="existing"></param>
        /// <returns></returns>
        public WavesAnalysisPlayerCardItem Merge(WavesAnalysisPlayerCardItem? existing)
        {
            if (existing == null)
                return item;

            if (item.PoolType != existing.PoolType)
                throw new ArgumentException("不同卡池不能合并。", nameof(existing));

            // A ten-pull can contain identical entries within one second. Keep the
            // fuller ordered batch and the maximum multiplicity of each result.
            // Localized names and pool labels may differ between exports and API.
            var incoming = (item.Resource ?? []).ToLookup(TimeKey);
            var prior = (existing.Resource ?? []).ToLookup(TimeKey);
            var merged = new List<RecordCardItemWrapper>();
            foreach (var time in incoming.Select(g => g.Key).Union(prior.Select(g => g.Key)))
            {
                var a = incoming[time].ToList();
                var b = prior[time].ToList();
                if (a.Count < b.Count) (a,b) = (b,a);
                merged.AddRange(a);
                var available = a.GroupBy(Key).ToDictionary(g => g.Key, g => g.Count());
                foreach (var row in b)
                {
                    var key = Key(row);
                    if (available.GetValueOrDefault(key) > 0) available[key]--;
                    else merged.Add(row);
                }
            }

            static (DateTime, string?) TimeKey(RecordCardItemWrapper r) =>
                (r.RecordTime, r.RecordTime == default ? r.Time : null);
            static (int,int,int,string?) Key(RecordCardItemWrapper r) =>
                (r.ResourceId, r.QualityLevel, r.Count, r.ResourceId <= 0 ? r.Name : null);

            return new WavesAnalysisPlayerCardItem
            {
                PoolType = item.PoolType,
                Resource = merged.OrderByDescending(x => x.RecordTime),
            };
        }
    }
}
