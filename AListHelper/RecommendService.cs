using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class RecommendService
{
	private readonly AppSettings _cfg;

	private readonly TmdbService _tmdb;

	private readonly Dictionary<string, List<RecommendItem>> _cache = new Dictionary<string, List<RecommendItem>>();

	private static readonly object Gate = new object();

	public RecommendService(AppSettings cfg, TmdbService tmdb)
	{
		_cfg = cfg;
		_tmdb = tmdb;
	}

	public async Task<List<RecommendItem>> LoadAsync(string region, string kind, string ranking, bool refresh, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		Recommendations.Region r = ((region ?? "").Contains("海外") ? Recommendations.Region.Overseas : Recommendations.Region.Domestic);
		Recommendations.Kind k = Recommendations.KindFromName(kind);
		Recommendations.Ranking rk = Recommendations.RankingFromName(ranking);
		string key = $"{r}|{k}|{rk}";
		int page = 1;
		List<RecommendItem> cached;
		lock (Gate)
		{
			_cache.TryGetValue(key, out cached);
		}
		if (refresh || cached == null)
		{
			page = (cached?.Count ?? 0) / 12 + 1;
		}
		progress?.Report(refresh ? "换一批…" : "正在加载榜单…");
		List<RecommendItem> items;
		try
		{
			if (r == Recommendations.Region.Domestic && k == Recommendations.Kind.Anime && rk == Recommendations.Ranking.Popular && !TmdbClient.HasAccess)
			{
				items = (await RecommendationsFetcher.DomesticAsync(k, rk, page, ct).ConfigureAwait(continueOnCapturedContext: false)).Item1.Select(ToItem).ToList();
				if (items.Count == 0)
				{
					items = await TmdbOrFallbackAsync(r, k, rk, page, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			else
			{
				items = await TmdbOrFallbackAsync(r, k, rk, page, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Log.Warn("推荐加载失败：" + ex2.Message);
			items = new List<RecommendItem>();
		}
		List<RecommendItem> merged;
		lock (Gate)
		{
			List<RecommendItem> existing = (refresh ? (cached ?? new List<RecommendItem>()) : new List<RecommendItem>());
			HashSet<string> seen = existing.Select((RecommendItem x) => x.TmdbId + "|" + x.Title).ToHashSet();
			merged = existing.Concat(items.Where((RecommendItem x) => seen.Add(x.TmdbId + "|" + x.Title))).ToList();
			if (merged.Count > 240)
			{
				merged = merged.TakeLast(240).ToList();
			}
			_cache[key] = merged;
		}
		progress?.Report((merged.Count == 0) ? "没有拿到数据" : $"共 {merged.Count} 部");
		return merged;
	}

	private async Task<List<RecommendItem>> TmdbOrFallbackAsync(Recommendations.Region r, Recommendations.Kind k, Recommendations.Ranking rk, int page, IProgress<string>? progress, CancellationToken ct)
	{
		if (TmdbClient.HasAccess)
		{
			List<HotItem> raw = await RecommendationsFetcher.CategoryAsync(r, k, rk, page, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (raw.Count > 0)
			{
				return raw.Select(ToItem).ToList();
			}
			progress?.Report("TMDB 这一批没数据，换备用来源…");
		}
		if (r == Recommendations.Region.Overseas)
		{
			progress?.Report("海外榜需要 TMDB Key（设置里填）：没 Key 时不再用国内榜单冒充。");
			return new List<RecommendItem>();
		}
		if (k == Recommendations.Kind.Anime)
		{
			(List<HotItem> Items, string Source, string Note) d = await RecommendationsFetcher.DomesticAsync(k, rk, page, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (d.Items.Count > 0)
			{
				return d.Items.Select(ToItem).ToList();
			}
		}
		return (await RecommendationsFetcher.DoubanHotFallbackAsync(ct).ConfigureAwait(continueOnCapturedContext: false)).Where((HotItem x) => x.Type != "电影" || k == Recommendations.Kind.Movie).Select(ToItem).ToList();
	}

	public static RecommendItem ToItem(HotItem h)
	{
		bool isMovie = h.TmdbKind == "movie" || h.Type == "电影";
		List<string> list = new List<string>();
		if (!string.IsNullOrEmpty(h.Year))
		{
			list.Add(h.Year);
		}
		if (!string.IsNullOrEmpty(h.Type))
		{
			list.Add(h.Type);
		}
		if (!string.IsNullOrEmpty(h.Updated))
		{
			list.Add(h.Updated);
		}
		if (!string.IsNullOrEmpty(h.BiliPlatform))
		{
			list.Add(h.BiliPlatform);
		}
		else if (h.BiliSeasonId > 0)
		{
			list.Add("B 站");
		}
		return new RecommendItem
		{
			TmdbId = ((h.TmdbNumericId.Length > 0) ? (h.TmdbNumericId + "-" + h.TmdbKind) : h.Id),
			Title = h.Title,
			Year = h.Year,
			Type = h.Type,
			Poster = h.Cover,
			Overview = h.Overview,
			Score = h.Score,
			IsMovie = isMovie,
			MetaLine = string.Join(" · ", list)
		};
	}

	public void ClearCache()
	{
		lock (Gate)
		{
			_cache.Clear();
		}
		_tmdb.Invalidate();
	}

	public async Task<WatchItem?> TrackAsync(RecommendItem item, CancellationToken ct = default(CancellationToken))
	{
		if (item == null)
		{
			return null;
		}
		MediaFolder folder = ((item.IsMovie || item.Type == "电影") ? MediaFolder.Movie : MediaFolder.Tv);
		WatchItem w = ResourceStore.Shared.AddWatchFor(item.Title, folder, null);
		if (!string.IsNullOrEmpty(item.Poster))
		{
			ResourceStore.Shared.UpdateWatchByName(item.Title, (WatchItem x) =>
			{
				x.Poster = item.Poster;
			});
		}
		if (string.IsNullOrEmpty(item.Poster))
		{
			try
			{
				await ResourceStore.Shared.RefreshPosterForTitleAsync(item.Title, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
		}
		return w;
	}
}
