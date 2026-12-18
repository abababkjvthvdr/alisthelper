using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AListHelper;

public static class NamingRules
{
	public static string CleanShow(string? raw)
	{
		string text = (raw ?? "").Trim();
		string[] array = new string[3] { "\\s*\\{tmdb-?\\d+\\}\\s*$", "\\s*[\\[【(（]\\s*(19|20)\\d{2}\\s*[\\]】)）]\\s*$", "\\s*\\{.*\\}\\s*$" };
		foreach (string pattern in array)
		{
			text = Regex.Replace(text, pattern, "");
		}
		return text.Trim();
	}

	public static string CleanMovieName(string? raw)
	{
		string input = (raw ?? "").Trim();
		input = Regex.Replace(input, "\\s*\\{tmdb-?\\d+\\}\\s*$", "");
		input = Regex.Replace(input, "\\s*\\{[^}]*\\}\\s*$", "");
		return input.Trim();
	}

	public static string ShowKey(string? name)
	{
		string input = CleanShow(name);
		input = Regex.Replace(input, "\\s*(第.{1,3}[季部]|Season\\s*\\d+)", "");
		string[] array = new string[10] { "4K", "8K", "1080P", "2160P", "高码率", "高画质", "蓝光", "更新至", "完结", "全" };
		foreach (string str in array)
		{
			input = Regex.Replace(input, Regex.Escape(str), "", RegexOptions.IgnoreCase);
		}
		return new string((from ch in input.ToLowerInvariant()
			where char.IsLetterOrDigit(ch)
			select ch).ToArray());
	}

	public static string? TmdbId(string? folderName)
	{
		Match match = Regex.Match(folderName ?? "", "\\{tmdb-?\\d+\\}");
		return match.Success ? new string(match.Value.Where(char.IsDigit).ToArray()) : null;
	}

	public static string TmdbFolderName(TmdbItem item)
	{
		string folderName = item.FolderName;
		return string.IsNullOrEmpty(item.Id) ? folderName : (folderName + " {tmdb-" + item.Id + "}");
	}

	public static int? ManualSeasonNumberInFolder(string? raw)
	{
		int? num = SeasonNumberInFolder(raw);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			if (true)
			{
				return valueOrDefault;
			}
		}
		string text = (raw ?? "").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		Match match = Regex.Match(text, "^(.+?)\\s*(\\d{1,2})$");
		if (match.Success)
		{
			string text2 = match.Groups[1].Value.Trim();
			string value = match.Groups[2].Value;
			if (int.TryParse(value, out var result) && result >= 1 && result <= 30 && text2.Any(char.IsLetter) && !text2.EndsWith("p", StringComparison.OrdinalIgnoreCase) && !new ReadOnlySpan<string>(new string[7] { "1080", "2160", "720", "480", "576", "265", "264" }).Contains(value))
			{
				return result;
			}
		}
		Match match2 = Regex.Match(text, "^(.+?)\\s*([一二三四五六七八九十]{1,2})$");
		if (match2.Success && match2.Groups[1].Value.Any(char.IsLetter))
		{
			num = ShareRules.ChineseNumber(match2.Groups[2].Value);
			if (num.HasValue)
			{
				int valueOrDefault2 = num.GetValueOrDefault();
				if (valueOrDefault2 >= 1 && valueOrDefault2 <= 30)
				{
					return valueOrDefault2;
				}
			}
		}
		return null;
	}

	public static string CleanShowForManual(string? raw)
	{
		string input = CleanMovieName(raw);
		string[] array = new string[9] { "\\d+\\s*[-~－—]\\s*\\d+\\s*季(全集)?", "全\\s*\\d+\\s*季", "\\d+\\s*季(全集)?", "全集", "\\+\\s*电影(版)?", "电影版", "中英双字|中英字幕|中文字幕|双语字幕|简繁字幕|简中|繁中|双字|中字", "(美剧|英剧|韩剧|日剧|泰剧|国产剧|港剧|台剧)", "(?i)\\b(4k|8k|2160p?|1080p?|720p?|hdr|web-?dl|bluray|remux)\\b" };
		foreach (string pattern in array)
		{
			input = Regex.Replace(input, pattern, " ");
		}
		input = Regex.Replace(input, "\\s{2,}", " ").Trim(new char[11]
		{
			' ', '+', '-', '_', '·', '、', ',', '.', '。', '~',
			'～'
		});
		return (input.Length == 0) ? CleanMovieName(raw) : input;
	}

	public static bool IsCategoryFolder(string? name)
	{
		return new ReadOnlySpan<string>(new string[14]
		{
			"剧集", "电视剧", "电影", "动漫", "动画", "综艺", "纪录片", "tv", "tvshows", "shows",
			"series", "movie", "movies", "anime"
		}).Contains((name ?? "").Trim().ToLowerInvariant());
	}

	public static string? ShowFolderOf(string? path)
	{
		string text = (path ?? "/").Trim();
		if (!text.StartsWith('/'))
		{
			text = "/" + text;
		}
		string[] array = text.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length < 2)
		{
			return null;
		}
		int num = 1;
		if (IsCategoryFolder(array[num]))
		{
			num++;
		}
		if (num >= array.Length)
		{
			return null;
		}
		return "/" + string.Join("/", array.Take(num + 1));
	}

	public static string SeasonFolderName(int season)
	{
		return $"s{Math.Max(1, season):D2}";
	}

	public static int? SeasonNumberInFolder(string? raw)
	{
		string text = (raw ?? "").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		char[] array = new char[text.Length];
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			if (c >= '！' && c <= '～')
			{
				c = (char)(c - 65248);
			}
			else if (c == '\u3000')
			{
				c = ' ';
			}
			array[i] = c;
		}
		text = new string(array);
		Match match = Regex.Match(text, "第\\s*0*(\\d{1,3})\\s*[~\\-～—至到]\\s*0*(\\d{1,3})\\s*季");
		if (match.Success && int.TryParse(match.Groups[1].Value, out var result) && result > 0 && result <= 99)
		{
			return result;
		}
		string[] array2 = new string[5] { "\\bS(\\d{1,3})(?!\\d)", "\\bSEASON\\s*0*(\\d{1,3})(?!\\d)", "第\\s*0*(\\d{1,3})\\s*部", "第\\s*0*(\\d{1,3})\\s*季", "0*(\\d{1,3})\\s*季" };
		foreach (string pattern in array2)
		{
			Match match2 = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
			if (match2.Success && int.TryParse(match2.Groups[1].Value, out var result2) && result2 > 0 && result2 <= 99)
			{
				return result2;
			}
		}
		if (text.Contains('季') || text.Contains('部'))
		{
			string s = text.Replace("第", "").Replace("季", "").Replace("部", "")
				.Trim();
			int? num = ShareRules.ChineseNumber(s);
			if (num.HasValue)
			{
				int valueOrDefault = num.GetValueOrDefault();
				if (valueOrDefault > 0 && valueOrDefault <= 99)
				{
					return valueOrDefault;
				}
			}
		}
		if (Regex.IsMatch(text, "^\\d{1,2}$") && int.TryParse(text, out var result3) && result3 >= 1 && result3 <= 30)
		{
			return result3;
		}
		return null;
	}

	public static Dictionary<string, string> MovieTargetNames(string show, IReadOnlyList<RemoteEntry> videos)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		if (videos.Count == 0)
		{
			return dictionary;
		}
		if (videos.Count == 1)
		{
			RemoteEntry remoteEntry = videos[0];
			dictionary[remoteEntry.Path] = (string.IsNullOrEmpty(remoteEntry.Extension) ? show : (show + "." + remoteEntry.Extension));
			return dictionary;
		}
		List<IGrouping<(int, string), RemoteEntry>> list = (from v in videos
			group v by (Year: ShareRules.MovieYear(v.Name).GetValueOrDefault(), Part: ShareRules.CleanPartTag(v.Name)) into g
			orderby g.Key.Year
			select g).ThenBy((IGrouping<(int Year, string Part), RemoteEntry> g) => g.Key.Part, StringComparer.Ordinal).ToList();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (IGrouping<(int, string), RemoteEntry> item in list)
		{
			List<RemoteEntry> list2 = (from v in item
				orderby v.Size descending, ShareRules.HasHan(v.Name) descending
				select v).ThenBy((RemoteEntry v) => v.Name, StringComparer.Ordinal).ToList();
			RemoteEntry remoteEntry2 = list2[0];
			string part = item.Key.Item2 ?? "";
			string text = ShareRules.MovieFileName(show, part, remoteEntry2.Extension);
			if (hashSet.Contains(text))
			{
				string text2 = (string.IsNullOrEmpty(remoteEntry2.Extension) ? "" : ("." + remoteEntry2.Extension));
				int num = 2;
				while (hashSet.Contains(ShareRules.MovieFileName(show, num.ToString(), remoteEntry2.Extension)))
				{
					num++;
				}
				text = ShareRules.MovieFileName(show, num.ToString(), remoteEntry2.Extension);
			}
			hashSet.Add(text);
			dictionary[remoteEntry2.Path] = text;
		}
		return dictionary;
	}

	public static bool PreferKeep(RemoteEntry a, RemoteEntry b)
	{
		if (a.Size != b.Size)
		{
			return a.Size > b.Size;
		}
		bool flag = ShareRules.HasHan(a.Name);
		bool flag2 = ShareRules.HasHan(b.Name);
		if (flag != flag2)
		{
			return flag;
		}
		int num = ShareRules.QualityRank(a.Name);
		int num2 = ShareRules.QualityRank(b.Name);
		if (num != num2)
		{
			return num > num2;
		}
		return string.CompareOrdinal(a.Name, b.Name) < 0;
	}

	public static (int Season, int Episode) EpisodeKey(string? name)
	{
		Match match = Regex.Match(name ?? "", "[Ss]\\s*0*(\\d{1,4})\\s*[Ee]\\s*0*(\\d{1,4})");
		if (match.Success && int.TryParse(match.Groups[1].Value, out var result) && int.TryParse(match.Groups[2].Value, out var result2))
		{
			return (Season: result, Episode: result2);
		}
		int? num = ShareRules.Episode(name);
		if (num.HasValue)
		{
			return (Season: 1, Episode: num.Value);
		}
		return (Season: int.MaxValue, Episode: int.MaxValue);
	}

	public static int NaturalCompare(string? a, string? b)
	{
		if (a == null)
		{
			a = "";
		}
		if (b == null)
		{
			b = "";
		}
		int i = 0;
		int j = 0;
		while (i < a.Length && j < b.Length && i < 4096 && j < 4096)
		{
			if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
			{
				int num = i;
				for (; i < a.Length && char.IsDigit(a[i]); i++)
				{
				}
				int num2 = j;
				for (; j < b.Length && char.IsDigit(b[j]); j++)
				{
				}
				string? text = a;
				int num3 = num;
				long num4 = (long.TryParse(text.Substring(num3, i - num3), out var result) ? result : long.MaxValue);
				string? text2 = b;
				num3 = num2;
				long num5 = (long.TryParse(text2.Substring(num3, j - num3), out var result2) ? result2 : long.MaxValue);
				if (num4 != num5)
				{
					return num4.CompareTo(num5);
				}
			}
			else
			{
				char c = char.ToLowerInvariant(a[i]);
				char c2 = char.ToLowerInvariant(b[j]);
				if (c != c2)
				{
					return c.CompareTo(c2);
				}
				i++;
				j++;
			}
		}
		return (a.Length - i).CompareTo(b.Length - j);
	}

	public static int EpisodeProgress(string? hint)
	{
		return ShareRules.EpisodeProgress(hint);
	}
}
