using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AListHelper;

public sealed class SearchResult
{
	public string Provider { get; set; } = "";

	public string Url { get; set; } = "";

	public string Passcode { get; set; } = "";

	public string Title { get; set; } = "";

	public string Datetime { get; set; } = "";

	public string Site { get; set; } = "";

	public int Score { get; set; }

	public string SiteName { get; set; } = "";

	public bool IsQuark => string.Equals(Provider, "quark", StringComparison.OrdinalIgnoreCase) || Url.Contains("pan.quark.cn", StringComparison.OrdinalIgnoreCase);

	public int MaxEpisode => ShareRules.MaxEpisode(Title);

	public string EpisodeTag
	{
		get
		{
			int maxEpisode = MaxEpisode;
			return (maxEpisode > 0) ? maxEpisode.ToString() : "";
		}
	}

	public string QualityLabel
	{
		get
		{
			string text = (Title ?? "").ToUpperInvariant();
			if (text.Contains("4K") || text.Contains("2160"))
			{
				return "4K";
			}
			if (text.Contains("1080"))
			{
				return "1080P";
			}
			if (text.Contains("720"))
			{
				return "720P";
			}
			return "未知";
		}
	}

	public bool IsMegaPack
	{
		get
		{
			string text = Title ?? "";
			if (text.Length == 0)
			{
				return false;
			}
			string text2 = text;
			string[] array = new string[7] { "#", "::", "：:", ": :", "uc:", "uc：", "|" };
			foreach (string oldValue in array)
			{
				text2 = text2.Replace(oldValue, "\u0001");
			}
			IEnumerable<string> source = from p in text2.Split('\u0001')
				select p.Trim() into p
				where p.Length > 0
				select p;
			int num = source.Count((string p) => Regex.IsMatch(p, "更新至?\\s*\\d+|更\\s*\\d+\\s*集|\\d+\\s*集|全\\s*\\d+\\s*集") && Regex.IsMatch(p, "[\\u4e00-\\u9fff]{2,}"));
			if (num >= 2)
			{
				return true;
			}
			return text.Split("更新至").Length - 1 > 1;
		}
	}

	public string DisplayLine
	{
		get
		{
			List<string> list = new List<string>();
			if (QualityLabel != "未知")
			{
				list.Add(QualityLabel);
			}
			list.Add(string.IsNullOrWhiteSpace(Title) ? Url : Title.Trim());
			if (!string.IsNullOrEmpty(EpisodeTag))
			{
				list.Add("第 " + EpisodeTag + " 集");
			}
			if (!string.IsNullOrWhiteSpace(SiteName))
			{
				list.Add(SiteName);
			}
			return string.Join(" · ", list);
		}
	}

	public SearchResult()
	{
	}

	public SearchResult(string url, string title, string site = "", string provider = "quark")
	{
		Url = url;
		Title = title;
		Site = site;
		Provider = provider;
	}

	public override string ToString()
	{
		return DisplayLine;
	}
}
