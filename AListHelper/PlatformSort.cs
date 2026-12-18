using System;
using System.Collections.Generic;
using System.Linq;

namespace AListHelper;

public static class PlatformSort
{
	public static double? Key(PlatformRank.Item item, Recommendations.Ranking ranking)
	{
		switch (ranking)
		{
		case Recommendations.Ranking.Popular:
			return (item.InRank && item.RankInSource > 0) ? new double?(-item.RankInSource) : ((double?)null);
		case Recommendations.Ranking.Rating:
			return (item.Score > 0.0) ? new double?(item.Score) : ((double?)null);
		case Recommendations.Ranking.Updated:
		{
			if (item.Category != "电影")
			{
				return string.IsNullOrEmpty(item.EpisodeHint) ? ((double?)null) : new double?(PlatformRank.EpisodeProgress(item.EpisodeHint));
			}
			int result2;
			return int.TryParse(item.Year, out result2) ? new double?(result2) : ((double?)null);
		}
		case Recommendations.Ranking.Release:
		{
			if (!int.TryParse(item.Year, out var result) || result <= 1900)
			{
				return null;
			}
			return (double)result * 1000.0 - (double)Math.Max(0, item.RankInSource);
		}
		default:
			return null;
		}
	}

	public static List<PlatformRank.Item> Sort(IEnumerable<PlatformRank.Item> items, Recommendations.Ranking ranking)
	{
		List<PlatformRank.Item> source = items.ToList();
		return (from t in source.Select((PlatformRank.Item item, int idx) => (item: item, idx: idx))
			orderby Key(t.item, ranking).HasValue descending, Key(t.item, ranking) ?? double.MinValue descending, t.idx
			select t.item).ToList();
	}

	public static string Note(IEnumerable<PlatformRank.Source> sources, Recommendations.Ranking ranking)
	{
		if (ranking == Recommendations.Ranking.Popular)
		{
			return "";
		}
		List<string> list = new List<string>();
		foreach (PlatformRank.Source source in sources)
		{
			string item = PlatformRank.SourceName(source);
			if (ranking switch
			{
				Recommendations.Ranking.Release => source == PlatformRank.Source.Bilibili || source == PlatformRank.Source.Iqiyi || source == PlatformRank.Source.Youku, 
				Recommendations.Ranking.Rating => source == PlatformRank.Source.Tencent || source == PlatformRank.Source.Youku, 
				_ => false, 
			})
			{
				list.Add(item);
			}
		}
		return (list.Count == 0) ? "" : ("（" + string.Join("、", list) + "没有这个字段，已排在最后）");
	}
}
