using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AListHelper;

public static class RenamePlanner
{
	public static List<RenamePlanItem> SeriesItems(string show, string dir, IReadOnlyList<RemoteEntry> videos)
	{
		List<RenamePlanItem> list = new List<RenamePlanItem>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		string text = dir.TrimEnd('/');
		List<RemoteEntry> list2 = videos.OrderBy((RemoteEntry v) => SortKey(v), StringComparer.Ordinal).ToList();
		List<IGrouping<int?, RemoteEntry>> list3 = (from v in list2
			group v by ShareRules.Episode(RealName(v)) into g
			where g.Key.HasValue
			select g).ToList();
		List<RemoteEntry> list4 = list2.Where((RemoteEntry v) => !ShareRules.Episode(RealName(v)).HasValue).ToList();
		if (list2.Count >= 4 && list3.Count > 0 && list3.Max((IGrouping<int?, RemoteEntry> g) => g.Count()) * 2 > list2.Count)
		{
			for (int num = 0; num < list2.Count; num++)
			{
				RemoteEntry remoteEntry = list2[num];
				string text2 = RealName(remoteEntry);
				int season = ((remoteEntry.SeasonTag > 0) ? remoteEntry.SeasonTag : Math.Max(1, ShareRules.Season(text2)));
				string text3 = ShareRules.SeriesFileName(show, season, num + 1, remoteEntry.Extension);
				hashSet.Add(text + "|" + text3);
				list.Add(new RenamePlanItem
				{
					Kind = "剧集",
					Show = show,
					Folder = text,
					Path = remoteEntry.Path,
					OldName = text2,
					NewName = text3,
					MoveToDir = text,
					Reserved = hashSet
				});
			}
			return list;
		}
		HashSet<int> hashSet2 = new HashSet<int>();
		foreach (RemoteEntry item in from v in list3.SelectMany((IGrouping<int?, RemoteEntry> g) => g)
			orderby ShareRules.Episode(RealName(v)).Value
			select v)
		{
			string text4 = RealName(item);
			int value = ShareRules.Episode(text4).Value;
			if (!hashSet2.Contains(value))
			{
				hashSet2.Add(value);
				int season2 = ((item.SeasonTag > 0) ? item.SeasonTag : Math.Max(1, ShareRules.Season(text4)));
				string text5 = ShareRules.SeriesFileName(show, season2, value, item.Extension);
				hashSet.Add(text + "|" + text5);
				list.Add(new RenamePlanItem
				{
					Kind = "剧集",
					Show = show,
					Folder = text,
					Path = item.Path,
					OldName = text4,
					NewName = text5,
					MoveToDir = text,
					Reserved = hashSet
				});
			}
		}
		foreach (RemoteEntry item2 in list4)
		{
			list.Add(new RenamePlanItem
			{
				Kind = "剧集",
				Show = show,
				Folder = text,
				Path = item2.Path,
				OldName = RealName(item2),
				NewName = RealName(item2),
				Selected = false,
				Result = "认不出集号，保持原样"
			});
		}
		return list;
	}

	private static int NextFree(HashSet<int> used)
	{
		int i;
		for (i = 1; used.Contains(i); i++)
		{
		}
		return i;
	}

	private static string RealName(RemoteEntry v)
	{
		return string.IsNullOrEmpty(v.Name) ? PathBase(v.Path) : v.Name;
	}

	private static string PathBase(string path)
	{
		string text = (path ?? "").TrimEnd('/');
		int num = text.LastIndexOf('/');
		return (num >= 0) ? text.Substring(num + 1) : text;
	}

	private static string PathStem(string path)
	{
		string text = PathBase(path);
		int num = text.LastIndexOf('.');
		return (num > 0) ? text.Substring(0, num) : text;
	}

	private static string SortKey(RemoteEntry v)
	{
		return PathBase(v.Path);
	}

	public static (List<RemoteEntry> Keep, List<RemoteEntry> Drop) Dedupe(IReadOnlyList<RemoteEntry> videos)
	{
		List<RemoteEntry> list = new List<RemoteEntry>();
		List<RemoteEntry> list2 = new List<RemoteEntry>();
		foreach (IGrouping<string, RemoteEntry> item in videos.GroupBy(Key))
		{
			List<RemoteEntry> list3 = item.OrderByDescending((RemoteEntry v) => v.Size).ThenBy((RemoteEntry v) => v.Name, StringComparer.Ordinal).ToList();
			list.Add(list3[0]);
			list2.AddRange(list3.Skip(1));
		}
		return (Keep: list, Drop: list2);
		static string Key(RemoteEntry v)
		{
			string text = PathBase(v.Path);
			int? num = ShareRules.Episode(text);
			if (num.HasValue)
			{
				return "ep:" + num.Value;
			}
			string text2 = Regex.Replace(text, "\\s*[(（]\\s*\\d{1,3}\\s*[)）]$", "");
			return "name:" + text2.ToLowerInvariant();
		}
	}

	public static List<RenamePlanItem> MovieItems(string show, string dir, IReadOnlyList<RemoteEntry> videos)
	{
		List<RenamePlanItem> list = new List<RenamePlanItem>();
		Dictionary<string, string> dictionary = NamingRules.MovieTargetNames(show, videos);
		HashSet<string> reserved = dictionary.Values.Select((string n) => dir.TrimEnd('/') + "|" + n).ToHashSet(StringComparer.Ordinal);
		foreach (RemoteEntry video in videos)
		{
			if (dictionary.TryGetValue(video.Path, out var value))
			{
				list.Add(new RenamePlanItem
				{
					Kind = "电影",
					Show = show,
					Folder = dir,
					Path = video.Path,
					OldName = video.Name,
					NewName = value,
					MoveToDir = dir,
					Reserved = reserved,
					Result = ((video.Name == value) ? "已符合命名" : ""),
					Selected = (video.Name != value)
				});
			}
			else
			{
				list.Add(new RenamePlanItem
				{
					Kind = "电影",
					Show = show,
					Folder = dir,
					Path = video.Path,
					OldName = video.Name,
					NewName = video.Name,
					Delete = true,
					Reserved = reserved,
					Result = "同一版本重复，保留最大的那份"
				});
			}
		}
		return list;
	}
}
