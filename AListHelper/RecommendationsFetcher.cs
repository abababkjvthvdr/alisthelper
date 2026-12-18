using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class RecommendationsFetcher
{
	public sealed class RecommendationBatch
	{
		public List<HotItem> Tv { get; set; } = new List<HotItem>();

		public List<HotItem> Movie { get; set; } = new List<HotItem>();

		public string Source { get; set; } = "";
	}

	public static async Task<(List<HotItem> Items, string Source, string Note)> LoadAsync(Recommendations.Region region, Recommendations.Kind kind, Recommendations.Ranking ranking, int page, CancellationToken ct = default(CancellationToken))
	{
		List<HotItem> items = new List<HotItem>();
		string source = "";
		string note = "";
		if (region == Recommendations.Region.Domestic && kind == Recommendations.Kind.Anime && ranking == Recommendations.Ranking.Popular)
		{
			(List<HotItem> Items, string Source, string Note) r = await DomesticAsync(kind, ranking, page, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (r.Items.Count > 0)
			{
				(items, source, note) = r;
			}
		}
		if (items.Count == 0)
		{
			List<HotItem> list = await CategoryAsync(region, kind, ranking, page, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (list.Count > 0)
			{
				items = list;
				source = (TmdbClient.HasAccess ? "TMDB" : "TMDB（公共通道）");
			}
		}
		if (items.Count == 0)
		{
			items = await DoubanHotFallbackAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			source = "好搜库热榜";
		}
		return (Items: items, Source: source, Note: note);
	}

	public static async Task<(List<HotItem> Items, string Source, string Note)> DomesticAsync(Recommendations.Kind kind, Recommendations.Ranking ranking, int page, CancellationToken ct = default(CancellationToken))
	{
		List<(PlatformRank.Source Source, List<PlatformRank.Item> Items)> live = (await PlatformRank.FetchAllAsync(kind, 18, ct).ConfigureAwait(continueOnCapturedContext: false)).Item1.Where(((PlatformRank.Source Source, List<PlatformRank.Item> Items) s) => s.Items.Count > 0).ToList();
		if (live.Count == 0)
		{
			return (Items: new List<HotItem>(), Source: "", Note: "");
		}
		List<(PlatformRank.Source Source, List<PlatformRank.Item>)> sorted = live.Select(((PlatformRank.Source Source, List<PlatformRank.Item> Items) s) => (Source: s.Source, PlatformSort.Sort(s.Items, ranking))).ToList();
		int skip = Math.Max(0, (Math.Max(1, page) - 1) * 6);
		List<(PlatformRank.Source Source, List<PlatformRank.Item>)> sliced = sorted.Select(((PlatformRank.Source Source, List<PlatformRank.Item>) s) => (Source: s.Source, s.Item2.Skip(Math.Min(skip, s.Item2.Count)).ToList())).ToList();
		List<PlatformRank.Item> merged = PlatformRank.RoundRobin(sliced, 12);
		if (merged.Count == 0)
		{
			merged = PlatformRank.RoundRobin(sorted.Select(((PlatformRank.Source Source, List<PlatformRank.Item>) s) => (Source: s.Source, s.Item2.ToList())).ToList(), 12);
		}
		return new ValueTuple<List<HotItem>, string, string>(item3: PlatformSort.Note(sorted.Select(((PlatformRank.Source Source, List<PlatformRank.Item>) s) => s.Source), ranking), item1: merged.Select((PlatformRank.Item i) => i.ToHotItem()).ToList(), item2: "平台合并：" + PlatformRank.SourceLine(live));
	}

	public static async Task<List<HotItem>> CategoryAsync(Recommendations.Region region, Recommendations.Kind kind, Recommendations.Ranking ranking, int page, CancellationToken ct = default(CancellationToken))
	{
		if (!TmdbClient.HasAccess)
		{
			return new List<HotItem>();
		}
		Dictionary<string, string> p = Recommendations.Params(region, kind, ranking, page);
		p["with_type"] = ((kind == Recommendations.Kind.Movie) ? "movie" : "tv");
		List<TmdbItem> list = Recommendations.Filter(await TmdbClient.Shared.DiscoverRawAsync(kind.TmdbKind(), p, page, ct).ConfigureAwait(continueOnCapturedContext: false), region, kind);
		if (list.Count < 15 && page < 4 && kind == Recommendations.Kind.Anime && region == Recommendations.Region.Domestic)
		{
			list.AddRange(Recommendations.Filter(await TmdbClient.Shared.DiscoverRawAsync(kind.TmdbKind(), p, page + 1, ct).ConfigureAwait(continueOnCapturedContext: false), region, kind));
		}
		if (list.Count < 12)
		{
			List<string[]> steps = new List<string[]>
			{
				new string[3] { "last_air_date.gte", "first_air_date.lte", "primary_release_date.lte" },
				new string[3] { "with_watch_providers", "watch_region", "with_watch_monetization_types" }
			};
			foreach (string[] drop in steps)
			{
				if (list.Count >= 12)
				{
					break;
				}
				Dictionary<string, string> loose = Recommendations.Loosen(p, drop, keepDate: false);
				List<TmdbItem> extra = await TmdbClient.Shared.DiscoverRawAsync(kind.TmdbKind(), loose, page, ct).ConfigureAwait(continueOnCapturedContext: false);
				HashSet<string> have = list.Select((TmdbItem x) => x.Id).ToHashSet();
				list.AddRange(from x in Recommendations.Filter(extra, region, kind)
					where !have.Contains(x.Id)
					select x);
			}
		}
		return (from x in list
			where !string.IsNullOrEmpty(x.Poster)
			select new HotItem
			{
				Id = x.Id + "-" + kind.TmdbKind(),
				Title = x.Name,
				Cover = x.Poster,
				Year = x.Year,
				Type = Recommendations.KindName(kind),
				Score = x.Rating,
				Updated = x.Updated,
				Overview = x.Overview,
				TmdbKind = kind.TmdbKind()
			}).ToList();
	}

	public static async Task<RecommendationBatch> RecommendationsAsync(int page = 1, CancellationToken ct = default(CancellationToken))
	{
		RecommendationBatch batch = new RecommendationBatch();
		if (TmdbClient.HasAccess)
		{
			List<TmdbItem> tv = await TmdbClient.Shared.DiscoverAsync("tv", "CN", page, ct).ConfigureAwait(continueOnCapturedContext: false);
			List<TmdbItem> movie = await TmdbClient.Shared.DiscoverAsync("movie", "CN", page, ct).ConfigureAwait(continueOnCapturedContext: false);
			batch.Tv = (from x in tv
				where !string.IsNullOrEmpty(x.Poster)
				select new HotItem
				{
					Id = x.Id,
					Title = x.Name,
					Cover = x.Poster,
					Year = x.Year,
					Type = "剧集",
					Score = x.Rating,
					Overview = x.Overview,
					TmdbKind = "tv"
				}).ToList();
			batch.Movie = (from x in movie
				where !string.IsNullOrEmpty(x.Poster)
				select new HotItem
				{
					Id = x.Id,
					Title = x.Name,
					Cover = x.Poster,
					Year = x.Year,
					Type = "电影",
					Score = x.Rating,
					Overview = x.Overview,
					TmdbKind = "movie"
				}).ToList();
			if (batch.Tv.Count > 0 || batch.Movie.Count > 0)
			{
				batch.Source = "TMDB";
				return batch;
			}
		}
		List<HotItem> fallback = (batch.Tv = await DoubanHotFallbackAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
		batch.Movie = fallback.Where((HotItem x) => !x.Title.Contains('第') && x.Title.Length <= 12).ToList();
		batch.Source = "好搜库热榜";
		return batch;
	}

	public static async Task<List<HotItem>> BilibiliGuochuangAsync(int page, CancellationToken ct = default(CancellationToken))
	{
		return (await AnimePoster.RankListAsync(page, ct).ConfigureAwait(continueOnCapturedContext: false)).Select((AnimePoster.Anime a) => new HotItem
		{
			Id = (string.IsNullOrEmpty(a.Id) ? $"bili-{a.SeasonId}-tv" : a.Id),
			Title = a.Title,
			Cover = a.Cover,
			Year = a.Year,
			Type = "动漫",
			Score = a.Score,
			Updated = a.EpisodeHint,
			Overview = a.Overview,
			TmdbKind = "tv",
			BiliSeasonId = a.SeasonId,
			Styles = a.Styles,
			VoiceActors = a.VoiceActors,
			TotalEpisodes = a.TotalEpisodes
		}).ToList();
	}

	public static async Task<List<HotItem>> DoubanHotFallbackAsync(CancellationToken ct = default(CancellationToken))
	{
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://haosouku.com/api/douban-hot");
			using HttpResponseMessage resp = await ResourceSearch.Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!resp.IsSuccessStatusCode)
			{
				return new List<HotItem>();
			}
			using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
			if (!doc.RootElement.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object)
			{
				return new List<HotItem>();
			}
			if (!d.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
			{
				return new List<HotItem>();
			}
			List<HotItem> list = new List<HotItem>();
			foreach (JsonElement it in items.EnumerateArray())
			{
				if (it.ValueKind == JsonValueKind.Object)
				{
					string title = ((it.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String) ? (t.GetString() ?? "") : "");
					if (title.Length != 0)
					{
						string id = ((it.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.Number && i.TryGetInt32(out var iv)) ? iv.ToString() : "");
						string cover = ((it.TryGetProperty("cover", out var c) && c.ValueKind == JsonValueKind.String) ? (c.GetString() ?? "") : "");
						list.Add(new HotItem
						{
							Id = id,
							Title = title,
							Cover = cover,
							Type = "推荐"
						});
						t = default;
						i = default;
						c = default;
					}
				}
			}
			return list;
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			return new List<HotItem>();
		}
	}
}
