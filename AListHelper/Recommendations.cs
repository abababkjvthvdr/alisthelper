using System;
using System.Collections.Generic;
using System.Linq;

namespace AListHelper;

public static class Recommendations
{
	public enum Region
	{
		Domestic,
		Overseas
	}

	public enum Kind
	{
		Movie,
		Series,
		Anime
	}

	public enum Ranking
	{
		Popular,
		Rating,
		Updated,
		Release
	}

	public static readonly IReadOnlyDictionary<string, int> PlatformIds = new Dictionary<string, int>
	{
		["Netflix"] = 8,
		["HBO Max"] = 1899,
		["Amazon Prime Video"] = 9,
		["Hulu"] = 15,
		["Paramount+"] = 2616,
		["Peacock"] = 386,
		["Crunchyroll"] = 283,
		["Viki"] = 344,
		["爱奇艺"] = 337,
		["优酷"] = 345,
		["腾讯视频"] = 333,
		["bilibili"] = 320
	};

	public static readonly string[] ChildKeywords = new string[13]
	{
		"猪猪侠", "喜羊羊", "开心超人", "熊出没", "大头儿子", "巴啦啦", "小伶", "汪汪队", "宝宝巴士", "哆啦A梦",
		"樱桃小丸子", "蜡笔小新", "猫和老鼠"
	};

	public static string RegionName(Region r)
	{
		return (r == Region.Domestic) ? "国内" : "海外";
	}

	public static string KindName(Kind k)
	{
		return k switch
		{
			Kind.Movie => "电影", 
			Kind.Series => "剧集", 
			_ => "动漫", 
		};
	}

	public static Kind KindFromName(string? name)
	{
		return (name ?? "").Trim() switch
		{
			"电影" => Kind.Movie, 
			"剧集" => Kind.Series, 
			"动漫" => Kind.Anime, 
			_ => Kind.Anime, 
		};
	}

	public static string RankingName(Ranking r)
	{
		return r switch
		{
			Ranking.Popular => "热度", 
			Ranking.Rating => "评分", 
			Ranking.Updated => "更新时间", 
			_ => "上映时间", 
		};
	}

	public static Ranking RankingFromName(string? name)
	{
		return (name ?? "").Trim() switch
		{
			"热度" => Ranking.Popular, 
			"评分" => Ranking.Rating, 
			"更新时间" => Ranking.Updated, 
			"上映时间" => Ranking.Release, 
			_ => Ranking.Popular, 
		};
	}

	public static string TmdbKind(this Kind k)
	{
		return (k == Kind.Movie) ? "movie" : "tv";
	}

	public static bool IsChildish(string? name)
	{
		return ChildKeywords.Any((string k) => (name ?? "").Contains(k));
	}

	public static Dictionary<string, string> Params(Region region, Kind kind, Ranking ranking, int page)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>
		{
			["page"] = Math.Max(1, page).ToString(),
			["include_adult"] = "false"
		};
		if (region == Region.Domestic)
		{
			dictionary["with_origin_country"] = "CN|TW|HK";
			dictionary["with_original_language"] = "zh";
		}
		else
		{
			dictionary["with_origin_country"] = "US|GB|CA|AU|KR|JP|FR|DE|ES";
			dictionary["with_original_language"] = "en|ja|ko|fr|de|es";
			dictionary["watch_region"] = "US";
			dictionary["with_watch_providers"] = string.Join("|", new string[8] { "Netflix", "HBO Max", "Amazon Prime Video", "Hulu", "Paramount+", "Peacock", "Crunchyroll", "Viki" }.Select((string n) => PlatformIds[n].ToString()));
			dictionary["with_watch_monetization_types"] = "flatrate";
		}
		switch (kind)
		{
		case Kind.Anime:
			dictionary["with_genres"] = "16";
			if (region == Region.Domestic)
			{
				dictionary["without_genres"] = "10762";
			}
			break;
		case Kind.Movie:
			dictionary["without_genres"] = "16,10402";
			break;
		default:
			dictionary["without_genres"] = "16,10763,10764";
			break;
		}
		switch (ranking)
		{
		case Ranking.Popular:
			dictionary["sort_by"] = "popularity.desc";
			break;
		case Ranking.Rating:
			dictionary["sort_by"] = "vote_average.desc";
			dictionary["vote_count.gte"] = "50";
			dictionary["vote_average.gte"] = "6";
			break;
		case Ranking.Updated:
			dictionary["sort_by"] = ((kind == Kind.Movie) ? "primary_release_date.desc" : "last_air_date.desc");
			if (kind == Kind.Movie)
			{
				dictionary["primary_release_date.lte"] = Today();
				break;
			}
			dictionary["last_air_date.gte"] = RecentWindow(90);
			dictionary["first_air_date.lte"] = Today();
			break;
		case Ranking.Release:
			dictionary["sort_by"] = ((kind == Kind.Movie) ? "primary_release_date.desc" : "first_air_date.desc");
			break;
		}
		return dictionary;
	}

	private static string Today()
	{
		return DateTime.Now.ToString("yyyy-MM-dd");
	}

	private static string RecentWindow(int days)
	{
		return DateTime.Now.AddDays(-days).ToString("yyyy-MM-dd");
	}

	public static List<TmdbItem> Filter(List<TmdbItem> items, Region region, Kind kind)
	{
		bool wantMovie = kind == Kind.Movie;
		int dropped = 0;
		List<TmdbItem> list = items.Where((TmdbItem it) =>
		{
			if (string.IsNullOrWhiteSpace(it.Name))
			{
				dropped++;
				return false;
			}
			if (string.IsNullOrWhiteSpace(it.Poster))
			{
				dropped++;
				return false;
			}
			bool flag = string.Equals(it.Kind, "movie", StringComparison.OrdinalIgnoreCase);
			if (flag != wantMovie)
			{
				dropped++;
				return false;
			}
			string text = (it.OriginalLanguage ?? "").Trim().ToLowerInvariant();
			bool flag2 = text.StartsWith("zh") || text == "cn" || text == "cmn";
			if (text.Length > 0 && flag2 != (region == Region.Domestic))
			{
				dropped++;
				return false;
			}
			return true;
		}).ToList();
		if (kind == Kind.Anime && region == Region.Domestic)
		{
			list = list.Where((TmdbItem it) => !IsChildish(it.Name + it.OriginalName)).ToList();
		}
		if (dropped > 0)
		{
			Log.Write($"推荐过滤：{RegionName(region)}/{KindName(kind)} 去掉 {dropped} 条（类型/地区/海报不符）");
		}
		return list;
	}

	public static Dictionary<string, string> Loosen(Dictionary<string, string> parameters, IReadOnlyCollection<string> drop, bool keepDate)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(parameters);
		if (!keepDate)
		{
			foreach (string item in dictionary.Keys.Where((string k) => k.Contains(".gte") || k.Contains("_date") || k.Contains("primary")).ToList())
			{
				dictionary.Remove(item);
			}
		}
		foreach (string item2 in drop)
		{
			dictionary.Remove(item2);
		}
		return dictionary;
	}
}
