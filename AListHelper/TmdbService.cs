using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class TmdbService
{
	private readonly AppSettings _cfg;

	private static int _generation;

	public static int Generation => _generation;

	public static string DefaultProxy => "https://tmdb-proxy.mediaryscout.app";

	public string HealthText => TmdbClient.HealthText;

	public TmdbService(AppSettings cfg)
	{
		_cfg = cfg;
	}

	public static string NormalizeKey(string? raw)
	{
		return TmdbClient.NormalizeKey(raw);
	}

	public void Invalidate()
	{
		Interlocked.Increment(ref _generation);
	}

	public async Task<string> VerifyAsync()
	{
		if (!TmdbClient.HasAccess)
		{
			return "测试失败：还没填 TMDB Key，也没打开公共通道";
		}
		try
		{
			int status = await TmdbClient.Shared.VerifyStatusAsync().ConfigureAwait(continueOnCapturedContext: false);
			return status switch
			{
				200 => "Key 有效，TMDB 连接正常", 
				401 => "测试失败：Key 无效或没有权限（HTTP 401）", 
				404 => "测试失败：接口路径不对（HTTP 404）", 
				-3 => "测试失败：连不上 TMDB（网络不通或代理设置有问题）", 
				_ => $"测试失败：TMDB 返回 HTTP {status}", 
			};
		}
		catch (Exception ex)
		{
			return "测试失败：" + ex.Message;
		}
	}

	public async Task<TmdbDetailInfo?> DetailAsync(string tmdbId, bool isMovie, CancellationToken ct = default(CancellationToken))
	{
		string id = (tmdbId ?? "").Split('-')[0];
		if (string.IsNullOrEmpty(id) || !TmdbClient.HasAccess)
		{
			return null;
		}
		string kind = (isMovie ? "movie" : "tv");
		id = new string(id.Where(char.IsDigit).ToArray());
		if (id.Length == 0)
		{
			return null;
		}
		try
		{
			(TmdbItem Item, int Seasons, int Episodes, JsonElement? Raw)? d = await TmdbClient.Shared.DetailAsync(id, kind, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!d.HasValue)
			{
				return null;
			}
			List<string> cast = await TmdbClient.Shared.CreditsAsync(id, kind, ct).ConfigureAwait(continueOnCapturedContext: false);
			return new TmdbDetailInfo
			{
				Overview = d.Value.Item.Overview,
				TotalEpisodes = d.Value.Episodes,
				Cast = cast
			};
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		catch (Exception ex2)
		{
			Log.Warn("TMDB 详情失败：" + ex2.Message);
			return null;
		}
	}

	public async Task<string> PosterForAsync(string title, bool isMovie, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			TmdbItem hit = await ResourceCenterHelpers.MatchTmdbAsync(title, isMovie ? "movie" : "tv", ct).ConfigureAwait(continueOnCapturedContext: false);
			if (hit != null && !string.IsNullOrEmpty(hit.Poster))
			{
				return hit.Poster;
			}
			return (await TmdbClient.Shared.SearchAsync(title, null, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((TmdbItem x) => !string.IsNullOrEmpty(x.Poster))?.Poster ?? "";
		}
		catch (OperationCanceledException)
		{
			return "";
		}
		catch
		{
			return "";
		}
	}
}
