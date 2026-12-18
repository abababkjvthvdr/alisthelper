using System;
using System.Collections.Generic;

namespace AListHelper;

public static class WatchedRangeHelper
{
	public static (int Lo, int Hi)? Compute(bool enabled, int? from, int? to)
	{
		if (!enabled)
		{
			return null;
		}
		if (!from.HasValue && !to.HasValue)
		{
			return (1, int.MaxValue);
		}
		if (from.HasValue)
		{
			int valueOrDefault = from.GetValueOrDefault();
			if (to.HasValue)
			{
				int valueOrDefault2 = to.GetValueOrDefault();
				if (true)
				{
					return (valueOrDefault <= valueOrDefault2) ? (valueOrDefault, valueOrDefault2) : (valueOrDefault2, valueOrDefault);
				}
			}
		}
		if (from.HasValue)
		{
			int valueOrDefault3 = from.GetValueOrDefault();
			if (true)
			{
				return (1, valueOrDefault3);
			}
		}
		if (to.HasValue)
		{
			int valueOrDefault4 = to.GetValueOrDefault();
			if (true)
			{
				return (valueOrDefault4, int.MaxValue);
			}
		}
		return null;
	}

	public static string Text(bool enabled, int? from, int? to, int? season = null)
	{
		string text;
		if (season.HasValue)
		{
			int valueOrDefault = season.GetValueOrDefault();
			if (valueOrDefault > 0)
			{
				text = $"第 {valueOrDefault} 季";
				goto IL_0050;
			}
		}
		text = "";
		goto IL_0050;
		IL_0050:
		string text2 = text;
		if (enabled && !from.HasValue && !to.HasValue)
		{
			return (text2.Length > 0) ? (text2 + "全部") : "全部";
		}
		(int, int)? tuple = Compute(enabled, from, to);
		if (!tuple.HasValue)
		{
			return "";
		}
		if (tuple.Value.Item2 != int.MaxValue)
		{
			if (tuple.Value.Item1 != tuple.Value.Item2)
			{
				return $"{text2}第 {tuple.Value.Item1}–{tuple.Value.Item2} 集";
			}
			return $"{text2}只第 {tuple.Value.Item1} 集";
		}
		return $"{text2}第 {tuple.Value.Item1} 集以后";
	}

	public static HashSet<int> ParseParts(string? text)
	{
		HashSet<int> hashSet = new HashSet<int>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return hashSet;
		}
		string[] array = text.Split(new char[10] { ',', '，', '、', ' ', '.', ';', '；', '|', '/', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text2 in array)
		{
			if (int.TryParse(text2.Trim(), out var result) && result > 0 && result < 1000)
			{
				hashSet.Add(result);
			}
		}
		return hashSet;
	}

	public static bool IsPartWatched(bool enabled, string? partsText, int part)
	{
		return enabled && ParseParts(partsText).Contains(part);
	}

	public static bool ShouldSkip((int Lo, int Hi)? range, int? watchedSeason, int season, int episode)
	{
		if (!range.HasValue)
		{
			return false;
		}
		if (watchedSeason.HasValue)
		{
			int valueOrDefault = watchedSeason.GetValueOrDefault();
			if (valueOrDefault > 0 && season != valueOrDefault)
			{
				return false;
			}
		}
		return Contains(range, episode);
	}

	public static bool Contains((int Lo, int Hi)? range, int ep)
	{
		return range.HasValue && ep >= range.Value.Lo && ep <= range.Value.Hi;
	}
}
