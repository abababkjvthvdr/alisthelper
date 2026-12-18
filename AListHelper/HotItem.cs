using System.Collections.Generic;
using System.Linq;

namespace AListHelper;

public sealed class HotItem
{
	public string Id { get; set; } = "";

	public string Title { get; set; } = "";

	public string Cover { get; set; } = "";

	public string Year { get; set; } = "";

	public string Type { get; set; } = "";

	public double Score { get; set; }

	public string Updated { get; set; } = "";

	public string Overview { get; set; } = "";

	public string TmdbKind { get; set; } = "tv";

	public int BiliSeasonId { get; set; }

	public string Styles { get; set; } = "";

	public string VoiceActors { get; set; } = "";

	public int TotalEpisodes { get; set; }

	public string BiliPlatform { get; set; } = "";

	public int RankInSource { get; set; }

	public string DetailUrl { get; set; } = "";

	public List<string> CastList => (from x in (VoiceActors ?? "").Split('\n')
		select x.Trim() into x
		where x.Length > 0
		select x.Replace("：", " ")).ToList();

	public string Subtitle
	{
		get
		{
			List<string> list = new List<string>();
			if (!string.IsNullOrEmpty(Type))
			{
				list.Add(Type);
			}
			if (!string.IsNullOrEmpty(Year))
			{
				list.Add(Year);
			}
			if (Score > 0.0)
			{
				list.Add($"{Score:0.0} 分");
			}
			if (!string.IsNullOrEmpty(Updated))
			{
				list.Add(Updated);
			}
			if (!string.IsNullOrEmpty(BiliPlatform))
			{
				list.Add(BiliPlatform);
			}
			return string.Join(" · ", list);
		}
	}

	public string PlatformId
	{
		get
		{
			string text = Id.Split('-')[0];
			if (!char.IsDigit(text.FirstOrDefault()) || BiliSeasonId != 0)
			{
				return "";
			}
			string result;
			switch (BiliPlatform)
			{
			default:
				result = "";
				break;
			case "腾讯视频":
			case "爱奇艺":
			case "优酷":
				result = text;
				break;
			}
			return result;
		}
	}

	public string TmdbNumericId
	{
		get
		{
			if (BiliSeasonId != 0)
			{
				return "";
			}
			string text = Id.Split('-')[0];
			return char.IsDigit(text.FirstOrDefault()) ? text : "";
		}
	}

	public TmdbItem ToTmdbItem(string overview = "")
	{
		string[] array = Id.Split('-');
		return new TmdbItem
		{
			Id = ((BiliSeasonId > 0) ? $"bili-{BiliSeasonId}" : array[0]),
			Name = Title,
			Year = Year,
			Poster = Cover,
			Overview = (string.IsNullOrEmpty(overview) ? Overview : overview),
			Rating = Score,
			Updated = Updated,
			Kind = ((!string.IsNullOrEmpty(TmdbKind)) ? TmdbKind : ((array.Length > 1) ? array[1] : "tv"))
		};
	}
}
