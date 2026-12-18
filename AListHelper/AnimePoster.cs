using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class AnimePoster
{
	public sealed class Anime
	{
		public string Id { get; set; } = "";

		public int SeasonId { get; set; }

		public string Title { get; set; } = "";

		public string Cover { get; set; } = "";

		public string Banner { get; set; } = "";

		public string EpisodeHint { get; set; } = "";

		public double Score { get; set; }

		public string Year { get; set; } = "";

		public string Styles { get; set; } = "";

		public string Overview { get; set; } = "";

		public string VoiceActors { get; set; } = "";

		public int TotalEpisodes { get; set; }

		public string Category { get; set; } = "国创";

		public string Platform { get; set; } = "bilibili";

		public string TmdbId { get; set; } = "";

		public string TmdbKind { get; set; } = "tv";

		public string Keyword
		{
			get
			{
				string text = Title;
				string[] array = new string[4] { " 中配版", " 日语版", " 国语版", " 普通话版" };
				foreach (string text2 in array)
				{
					if (text.EndsWith(text2, StringComparison.Ordinal))
					{
						string text3 = text;
						int length = text2.Length;
						text = text3.Substring(0, text3.Length - length);
					}
				}
				return text.Trim();
			}
		}

		public List<string> CastList => (from x in VoiceActors.Split('\n')
			select x.Trim() into x
			where x.Length > 0
			select x.Replace("：", " ")).ToList();

		public override string ToString()
		{
			return Title;
		}
	}

	private sealed class AsyncLazy<T>
	{
		public T? Value { get; set; }
	}

	private static readonly Regex HtmlTagRe = new Regex("<[^>]+>", RegexOptions.Compiled);

	private static AsyncLazy<List<Anime>>? _rankCache;

	private static readonly object RankGate = new object();

	private static HttpClient Http => ResourceSearch.Http;

	private static async Task<JsonElement?> GetJsonAsync(string url, string referer, CancellationToken ct)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri _))
		{
			return null;
		}
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		req.Headers.TryAddWithoutValidation("Referer", referer);
		req.Headers.TryAddWithoutValidation("Accept", "application/json");
		try
		{
			using HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!resp.IsSuccessStatusCode)
			{
				return null;
			}
			using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
			return doc.RootElement.Clone();
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			return null;
		}
	}

	private static JsonElement? Payload(JsonElement? root)
	{
		if (!root.HasValue || root.Value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		if (root.Value.TryGetProperty("code", out var value) && value.ValueKind == JsonValueKind.Number && value.GetInt32() != 0)
		{
			return null;
		}
		if (root.Value.TryGetProperty("result", out var value2) && value2.ValueKind == JsonValueKind.Object)
		{
			return value2;
		}
		if (root.Value.TryGetProperty("data", out var value3) && value3.ValueKind == JsonValueKind.Object)
		{
			return value3;
		}
		return null;
	}

	public static async Task<List<Anime>> RankListAsync(int page, CancellationToken ct = default(CancellationToken))
	{
		JsonElement? payload = Payload(await GetJsonAsync("https://api.bilibili.com/pgc/web/rank/list?day=3&season_type=4", "https://www.bilibili.com/", ct).ConfigureAwait(continueOnCapturedContext: false));
		if (!payload.HasValue || !payload.Value.TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array)
		{
			return new List<Anime>();
		}
		List<(int Rank, Anime Item)> parsed = new List<(int, Anime)>();
		int idx = 0;
		foreach (JsonElement d in list.EnumerateArray())
		{
			idx++;
			Anime a = ParseEntry(d, idx);
			if (a != null)
			{
				a.Platform = "bilibili";
				int rank = ((d.TryGetProperty("rank", out var rk) && rk.ValueKind == JsonValueKind.Number && rk.TryGetInt32(out var rv)) ? rv : idx);
				parsed.Add((rank, a));
				rk = default;
			}
		}
		List<Anime> ordered = (from p in parsed
			orderby p.Rank
			select p.Item).ToList();
		if (ordered.Count == 0)
		{
			return ordered;
		}
		int batches = Math.Max(1, (int)Math.Ceiling((double)ordered.Count / 12.0));
		int batch = (Math.Max(1, page) - 1) % batches;
		return ordered.Skip(batch * 12).Take(12).ToList();
	}

	public static async Task<List<Anime>> SearchAsync(string keyword, string searchType = "media_bangumi", CancellationToken ct = default(CancellationToken))
	{
		string kw = (keyword ?? "").Trim();
		if (kw.Length == 0)
		{
			return new List<Anime>();
		}
		string url = "https://api.bilibili.com/x/web-interface/search/type?search_type=" + searchType + "&page=1&keyword=" + Uri.EscapeDataString(kw);
		JsonElement? payload = Payload(await GetJsonAsync(url, "https://search.bilibili.com/", ct).ConfigureAwait(continueOnCapturedContext: false));
		if (!payload.HasValue || !payload.Value.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Array)
		{
			return new List<Anime>();
		}
		List<Anime> outList = new List<Anime>();
		foreach (JsonElement d in result.EnumerateArray())
		{
			Anime a = ParseEntry(d, 0);
			if (a != null)
			{
				outList.Add(a);
			}
		}
		return outList;
	}

	public static async Task<List<Anime>> SearchAllAsync(string keyword, CancellationToken ct = default(CancellationToken))
	{
		Task<List<Anime>> bangumiTask = SearchAsync(keyword, "media_bangumi", ct);
		Task<List<Anime>> filmsTask = SearchAsync(keyword, "media_ft", ct);
		InlineArray2<Task<List<Anime>>> buffer = default;
		buffer[0] = bangumiTask;
		buffer[1] = filmsTask;
		await Task.WhenAll<List<Anime>>(buffer).ConfigureAwait(continueOnCapturedContext: false);
		string kw = (keyword ?? "").Trim();
		HashSet<int> seen = new HashSet<int>();
		List<Anime> all = (from a in bangumiTask.Result.Concat(filmsTask.Result)
			where a.SeasonId <= 0 || seen.Add(a.SeasonId)
			select a).ToList();
		return (from a in all
			orderby a.Title == kw || a.Keyword == kw descending, a.Score descending
			select a).ToList();
	}

	public static async Task<(int Total, string Evaluate, string Actors)?> DetailFullAsync(int seasonId, CancellationToken ct = default(CancellationToken))
	{
		if (seasonId <= 0)
		{
			return null;
		}
		JsonElement? r = Payload(await GetJsonAsync($"https://api.bilibili.com/pgc/view/web/season?season_id={seasonId}", "https://www.bilibili.com/", ct).ConfigureAwait(continueOnCapturedContext: false));
		if (!r.HasValue)
		{
			return null;
		}
		int total = IntOf(r.Value, "total");
		if (total <= 0 && r.Value.TryGetProperty("episodes", out var eps) && eps.ValueKind == JsonValueKind.Array)
		{
			total = eps.GetArrayLength();
		}
		string evaluate = ((r.Value.TryGetProperty("evaluate", out var ev) && ev.ValueKind == JsonValueKind.String) ? (ev.GetString() ?? "") : "");
		string actors = ((r.Value.TryGetProperty("actors", out var ac) && ac.ValueKind == JsonValueKind.String) ? (ac.GetString() ?? "") : "");
		return (total, evaluate, actors);
	}

	public static async Task<(int Total, string Evaluate)?> DetailAsync(int seasonId, CancellationToken ct = default(CancellationToken))
	{
		(int Total, string Evaluate, string Actors)? d = await DetailFullAsync(seasonId, ct).ConfigureAwait(continueOnCapturedContext: false);
		return (!d.HasValue) ? (((int, string)?)null) : new (int, string)?((d.Value.Total, d.Value.Evaluate));
	}

	public static async Task<Anime> EnrichAsync(Anime a, CancellationToken ct = default(CancellationToken))
	{
		new List<Anime>();
		if (string.IsNullOrEmpty(a.Overview) || string.IsNullOrEmpty(a.VoiceActors))
		{
			List<Anime> hits = await SearchAsync(a.Title, "media_bangumi", ct).ConfigureAwait(continueOnCapturedContext: false);
			Anime hit = hits.FirstOrDefault((Anime x) => x.SeasonId == a.SeasonId) ?? hits.FirstOrDefault();
			if (hit != null)
			{
				if (string.IsNullOrEmpty(a.Cover))
				{
					a.Cover = hit.Cover;
				}
				if (string.IsNullOrEmpty(a.Overview))
				{
					a.Overview = hit.Overview;
				}
				if (string.IsNullOrEmpty(a.VoiceActors))
				{
					a.VoiceActors = hit.VoiceActors;
				}
				if (string.IsNullOrEmpty(a.Styles))
				{
					a.Styles = hit.Styles;
				}
				if (string.IsNullOrEmpty(a.Year))
				{
					a.Year = hit.Year;
				}
				if (a.Score <= 0.0)
				{
					a.Score = hit.Score;
				}
				if (a.SeasonId <= 0 && hit.SeasonId > 0)
				{
					a.SeasonId = hit.SeasonId;
					a.Id = hit.Id;
					a.Category = hit.Category;
				}
			}
		}
		if (a.TotalEpisodes <= 0 && a.SeasonId > 0)
		{
			(int Total, string Evaluate)? d = await DetailAsync(a.SeasonId, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (d.HasValue)
			{
				a.TotalEpisodes = d.Value.Total;
				if (string.IsNullOrEmpty(a.Overview))
				{
					a.Overview = d.Value.Evaluate;
				}
			}
		}
		return a;
	}

	public static string StripTags(string? s)
	{
		return HtmlTagRe.Replace(s ?? "", "");
	}

	private static string Https(string? s)
	{
		string text = s ?? "";
		return text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? ("https://" + text.Substring(7)) : text;
	}

	private static string? YearFromText(string text)
	{
		Match match = Regex.Match(text ?? "", "(19|20)\\d{2}年");
		object result;
		if (!match.Success)
		{
			result = null;
		}
		else
		{
			string value = match.Value;
			result = value.Substring(0, value.Length - 1);
		}
		return (string?)result;
	}

	private static int IntOf(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value))
		{
			return 0;
		}
		int value2;
		if (value.ValueKind == JsonValueKind.Number)
		{
			return value.TryGetInt32(out value2) ? value2 : ((int)value.GetDouble());
		}
		if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var result))
		{
			return result;
		}
		return 0;
	}

	private static Anime? ParseEntry(JsonElement d, int fallbackRank)
	{
		if (d.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		string text = StripTags((S("title").Length > 0) ? S("title") : S("org_title")).Trim();
		if (text.Length == 0)
		{
			return null;
		}
		int num = IntOf(d, "season_id");
		if (num <= 0)
		{
			num = IntOf(d, "pgc_season_id");
		}
		if (num <= 0)
		{
			num = IntOf(d, "media_id");
		}
		string text2 = "";
		if (d.TryGetProperty("new_ep", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			text2 = ((value.TryGetProperty("index_show", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : "");
		}
		if (text2.Length == 0)
		{
			text2 = S("index_show");
		}
		if (text2.Length == 0)
		{
			text2 = S("fix_pubtime_str");
		}
		string s = S("rating").Replace("分", "");
		double num2 = (double.TryParse(s, out var result) ? result : 0.0);
		if (num2 <= 0.0 && d.TryGetProperty("media_score", out var value3) && value3.ValueKind == JsonValueKind.Object && value3.TryGetProperty("score", out var value4) && value4.ValueKind == JsonValueKind.Number)
		{
			num2 = value4.GetDouble();
		}
		string text3 = S("cover");
		if (text3.Length == 0)
		{
			text3 = S("pic");
		}
		string text4 = S("ss_horizontal_cover");
		if (text4.Length == 0)
		{
			text4 = S("horizontal_cover");
		}
		string text5 = YearFromText(text2) ?? "";
		if (text5.Length == 0)
		{
			int num3 = IntOf(d, "pubtime");
			if (num3 > 0)
			{
				text5 = DateTimeOffset.FromUnixTimeSeconds(num3).LocalDateTime.Year.ToString();
			}
		}
		return new Anime
		{
			Id = ((num > 0) ? $"bili-{num}" : $"bili-rank-{fallbackRank}"),
			SeasonId = num,
			Title = text,
			Cover = Https(text3),
			Banner = Https(text4),
			EpisodeHint = text2,
			Score = num2,
			Year = text5,
			Styles = S("styles"),
			Overview = StripTags(S("desc")).Trim(),
			VoiceActors = S("cv"),
			TotalEpisodes = IntOf(d, "total_count"),
			Category = ((S("season_type_name").Length > 0) ? S("season_type_name") : "国创")
		};
		string S(string name)
		{
			if (!d.TryGetProperty(name, out var value5) || value5.ValueKind != JsonValueKind.String)
			{
				return "";
			}
			return value5.GetString() ?? "";
		}
	}

	public static void Remember(Anime a)
	{
		lock (RankGate)
		{
			if (_rankCache == null)
			{
				_rankCache = new AsyncLazy<List<Anime>>
				{
					Value = new List<Anime>()
				};
			}
			AsyncLazy<List<Anime>> rankCache = _rankCache;
			if (rankCache.Value == null)
			{
				List<Anime> list = (rankCache.Value = new List<Anime>());
			}
			_rankCache.Value.RemoveAll((Anime x) => x.SeasonId == a.SeasonId && a.SeasonId > 0);
			_rankCache.Value.Add(a);
		}
	}

	public static Anime? Cached(int seasonId)
	{
		lock (RankGate)
		{
			return _rankCache?.Value?.FirstOrDefault((Anime x) => x.SeasonId == seasonId);
		}
	}
}
