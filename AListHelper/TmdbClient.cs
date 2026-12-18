using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class TmdbClient
{
	public sealed class HealthInfo
	{
		public bool Ok { get; set; }

		public int StatusCode { get; set; }

		public string Message { get; set; } = "";

		public string Host { get; set; } = "";

		public DateTime CheckedAt { get; set; } = DateTime.MinValue;
	}

	public const string DefaultProxyUrl = "https://tmdb-proxy.mediaryscout.app";

	private static readonly string[] Hosts = new string[2] { "https://api.tmdb.org", "https://api.themoviedb.org" };

	private static readonly Lazy<TmdbClient> LazyShared = new Lazy<TmdbClient>(() => new TmdbClient());

	private static string? _preferredHost;

	private static readonly HttpClient Http = CreateHttp();

	private static readonly HealthInfo Diag = new HealthInfo();

	public static TmdbClient Shared => LazyShared.Value;

	public static HealthInfo LastHealth => Diag;

	public static string HealthText
	{
		get
		{
			if (Diag.CheckedAt == DateTime.MinValue)
			{
				return "";
			}
			if (Diag.Ok)
			{
				return "TMDB 正常（" + Diag.Host + "）";
			}
			int statusCode = Diag.StatusCode;
			if (statusCode != 401 && statusCode != 403)
			{
				if (Diag.StatusCode <= 0)
				{
					return $"TMDB 连不上：{(string.IsNullOrEmpty(Diag.Message) ? "网络不通" : Diag.Message)}（{Diag.Host}）";
				}
				return $"TMDB 返回 {Diag.StatusCode}（{Diag.Host}）";
			}
			return $"TMDB Key 失效或无权限（{Diag.StatusCode}）—— 去「设置 → TMDB」重新填一次 Key";
		}
	}

	public static string CurrentKey => NormalizeKey(AppServices.Settings.TmdbKey);

	public static bool HasKey => !string.IsNullOrEmpty(CurrentKey);

	public static bool UsesPublicProxy => AppServices.Settings.TmdbProxyEnabled;

	public static bool HasAccess => HasKey || UsesPublicProxy;

	public static string Language
	{
		get
		{
			string tmdbLang = AppServices.Settings.TmdbLang;
			return string.IsNullOrWhiteSpace(tmdbLang) ? "zh-CN" : tmdbLang;
		}
	}

	public static string ProxyUrl
	{
		get
		{
			string text = (AppServices.Settings.TmdbProxy ?? "").Trim();
			return (text.Length == 0) ? "https://tmdb-proxy.mediaryscout.app" : text.TrimEnd('/');
		}
	}

	private static string Base
	{
		get
		{
			if (HasKey)
			{
				return _preferredHost ?? Hosts[0];
			}
			return ProxyUrl;
		}
	}

	private static string CacheDir
	{
		get
		{
			string text = Path.Combine(Path.GetTempPath(), "rc_tmdb_cache");
			try
			{
				Directory.CreateDirectory(text);
			}
			catch
			{
			}
			return text;
		}
	}

	private static bool IsProxyHost(string host)
	{
		return TmdbUrls.IsProxyHost(host, ProxyUrl);
	}

	public static string ImageUrl(string posterPathOrUrl, string size = "w342")
	{
		return TmdbUrls.ImageUrl(posterPathOrUrl, size, TmdbNet.ImageViaProxy, ProxyUrl);
	}

	private TmdbClient()
	{
	}

	private static HttpClient CreateHttp()
	{
		HttpClient httpClient = new HttpClient(new HttpClientHandler
		{
			AutomaticDecompression = DecompressionMethods.All
		})
		{
			Timeout = TimeSpan.FromSeconds(10L)
		};
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
		return httpClient;
	}

	public static string NormalizeKey(string? raw)
	{
		string text = raw ?? "";
		text = text.Replace("\u200b", "").Replace("\ufeff", "").Replace("\u00a0", "")
			.Replace("\"", "")
			.Replace("“", "")
			.Replace("”", "")
			.Replace("'", "")
			.Trim();
		int num = text.IndexOf("api_key=", StringComparison.Ordinal);
		if (num >= 0)
		{
			text = text.Substring(num + 8);
		}
		int num2 = text.IndexOf('&');
		if (num2 >= 0)
		{
			text = text.Substring(0, num2);
		}
		int num3 = text.IndexOf('?');
		if (num3 >= 0)
		{
			text = text.Substring(num3 + 1);
		}
		return text.Trim();
	}

	internal static string DebugUrl(string host, string path, bool withKey, string key = "k")
	{
		List<(string, string)> list = new List<(string, string)>();
		if (withKey)
		{
			list.Add(("api_key", key));
		}
		list.Add(("language", "zh-CN"));
		return UrlFor(host, path, list, withKey);
	}

	private static string? UrlFor(string host, string path, IEnumerable<(string K, string V)> query, bool withKey)
	{
		return TmdbUrls.ApiUrl(host, path, query.Select(((string K, string V) kv) => (K: kv.K, V: kv.V)), withKey, ProxyUrl);
	}

	private static async Task<JsonElement?> SendAsync(string path, IEnumerable<(string K, string V)> extra, CancellationToken ct)
	{
		if (!HasAccess)
		{
			return null;
		}
		bool withKey = HasKey;
		string key = CurrentKey;
		List<(string K, string V)> items = new List<(string, string)>();
		if (withKey && !key.StartsWith("eyJ", StringComparison.Ordinal))
		{
			items.Add(("api_key", key));
		}
		items.Add(("language", Language));
		items.AddRange(extra);
		List<string> list = new List<string>();
		bool proxyOn = TmdbNet.ApiViaProxy;
		if (proxyOn)
		{
			list.Add(ProxyUrl);
		}
		if (withKey)
		{
			list.Add(Base);
		}
		list.AddRange(Hosts);
		if (!proxyOn)
		{
			list.Add(ProxyUrl);
		}
		if (!withKey && !proxyOn)
		{
			list.Add(ProxyUrl);
		}
		string[] hosts = list.Where((string h) => !string.IsNullOrWhiteSpace(h)).Distinct().ToArray();
		foreach (string host in hosts.Where((string h) => !string.IsNullOrEmpty(h)))
		{
			string url = UrlFor(host, path, items, withKey);
			if (url == null)
			{
				continue;
			}
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			if (withKey && key.StartsWith("eyJ", StringComparison.Ordinal))
			{
				req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
			}
			HttpResponseMessage resp;
			try
			{
				resp = await Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch
			{
				goto end_IL_0255;
			}
			using (resp)
			{
				int code = (int)resp.StatusCode;
				string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				if (code == 200)
				{
					_preferredHost = host;
					Diag.Ok = true;
					Diag.StatusCode = 200;
					Diag.Message = "";
					Diag.Host = host;
					Diag.CheckedAt = DateTime.Now;
					try
					{
						using JsonDocument doc = JsonDocument.Parse(text);
						return doc.RootElement.Clone();
					}
					catch
					{
						return null;
					}
				}
				string detail = "";
				try
				{
					JsonElement sm;
					using (JsonDocument doc2 = JsonDocument.Parse(text))
					{
						if (doc2.RootElement.TryGetProperty("status_message", out sm))
						{
							detail = sm.GetString() ?? "";
						}
					}
					sm = default;
				}
				catch
				{
				}
				Diag.Ok = false;
				Diag.StatusCode = code;
				Diag.Message = detail;
				Diag.Host = host;
				Diag.CheckedAt = DateTime.Now;
				if (code == 401 || code == 404)
				{
					return null;
				}
			}
			end_IL_0255:;
		}
		if (Diag.StatusCode == 0 || Diag.CheckedAt == DateTime.MinValue)
		{
			Diag.Ok = false;
			Diag.StatusCode = 0;
			Diag.Message = "网络连不上";
			Diag.Host = hosts.FirstOrDefault() ?? "";
			Diag.CheckedAt = DateTime.Now;
		}
		return null;
	}

	public async Task<List<TmdbItem>> SearchAsync(string keyword, string? kind = null, CancellationToken ct = default(CancellationToken))
	{
		string kw = (keyword ?? "").Trim();
		if (kw.Length == 0 || !HasAccess)
		{
			return new List<TmdbItem>();
		}
		string[] kinds = ((kind != null) ? new string[1] { kind } : new string[2] { "tv", "movie" });
		List<TmdbItem> all = new List<TmdbItem>();
		string[] array = kinds;
		foreach (string k in array)
		{
			ct.ThrowIfCancellationRequested();
			List<TmdbItem> list = all;
			list.AddRange(ParseList(await SendAsync("/search/" + k, new (string, string)[2]
			{
				("query", kw),
				("include_adult", "false")
			}, ct).ConfigureAwait(continueOnCapturedContext: false), k));
			List<TmdbItem> list2 = all;
			list2.AddRange(ParseList(await SendAsync("/search/" + k, new (string, string)[3]
			{
				("query", kw),
				("include_adult", "false"),
				("language", "zh-CN")
			}, ct).ConfigureAwait(continueOnCapturedContext: false), k));
		}
		Dictionary<string, TmdbItem> byId = new Dictionary<string, TmdbItem>();
		List<string> order = new List<string>();
		foreach (TmdbItem it in all)
		{
			if (byId.TryGetValue(it.Id, out TmdbItem exist))
			{
				if ((exist.Name.Contains('(') || exist.Name.Contains('（')) && !it.Name.Contains('(') && !it.Name.Contains('（'))
				{
					exist.Name = it.Name;
				}
				if (string.IsNullOrEmpty(exist.OriginalName))
				{
					exist.OriginalName = it.OriginalName;
				}
				if (exist.Overview.Length < it.Overview.Length)
				{
					exist.Overview = it.Overview;
				}
				if (string.IsNullOrEmpty(exist.Poster))
				{
					exist.Poster = it.Poster;
				}
				if (string.IsNullOrEmpty(exist.Year))
				{
					exist.Year = it.Year;
				}
			}
			else
			{
				byId[it.Id] = it;
				order.Add(it.Id);
			}
			exist = null;
		}
		string lower = kw.ToLowerInvariant();
		return (from id in order
			select byId[id] into t
			orderby t.Name.ToLowerInvariant() == lower || t.OriginalName.ToLowerInvariant() == lower descending
			select t).ThenByDescending((TmdbItem t) => t.Year, StringComparer.Ordinal).ToList();
	}

	public async Task<TmdbItem?> BestAsync(string keyword, string? kind = null, CancellationToken ct = default(CancellationToken))
	{
		return (await SearchAsync(keyword, kind, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault();
	}

	public async Task<TmdbItem?> BestAsync(string keyword, string? kind, string year, CancellationToken ct = default(CancellationToken))
	{
		List<TmdbItem> items = await SearchAsync(keyword, kind, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (items.Count == 0)
		{
			return null;
		}
		string want = (year ?? "").Trim();
		if (want.Length < 4 || !int.TryParse(want.Substring(0, 4), out var wy))
		{
			return (items.Count == 1) ? items[0] : null;
		}
		return items.FirstOrDefault((TmdbItem i) => int.TryParse((i.Year.Length >= 4) ? i.Year.Substring(0, 4) : "0", out var result) && Math.Abs(result - wy) <= 1);
	}

	public async Task<string> BestPosterAsync(string id, string kind, string fallback, CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess || string.IsNullOrEmpty(id))
		{
			return fallback;
		}
		JsonElement? payload = await SendAsync($"/{kind}/{id}/images", new (string, string)[1] { ("include_image_language", "zh,en,null") }, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Object)
		{
			return fallback;
		}
		if (!payload.Value.TryGetProperty("posters", out var posters) || posters.ValueKind != JsonValueKind.Array)
		{
			return fallback;
		}
		List<JsonElement> list = posters.EnumerateArray().ToList();
		if (list.Count == 0)
		{
			return fallback;
		}
		List<JsonElement> zh = list.Where((JsonElement p) => p.TryGetProperty("iso_639_1", out var value) && value.ValueKind == JsonValueKind.String && value.GetString() == "zh").ToList();
		List<JsonElement> pool = ((zh.Count > 0) ? zh : list);
		bool useZh = zh.Count > 0;
		if (!pool.OrderByDescending((JsonElement p) => Score(p, useZh)).First().TryGetProperty("file_path", out var fp) || fp.ValueKind != JsonValueKind.String)
		{
			return fallback;
		}
		string pathValue = fp.GetString() ?? "";
		return string.IsNullOrEmpty(pathValue) ? fallback : ImageUrl(pathValue, "w500");
		static double Score(JsonElement p, bool chinese)
		{
			double num = ((Num("height") > 0.0 && Num("width") > 0.0 && Num("height") >= Num("width") * 1.2) ? 1.0 : 0.0);
			return (double)(chinese ? 1000 : 0) + num * 100.0 + Num("vote_average") * 10.0 + Math.Min(Num("vote_count"), 20.0) + Num("width") / 1000.0;
			double Num(string name)
			{
				if (!p.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
				{
					return 0.0;
				}
				return value.GetDouble();
			}
		}
	}

	public async Task<(TmdbItem Item, int Seasons, int Episodes, JsonElement? Raw)?> DetailAsync(string id, string kind, CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess || string.IsNullOrEmpty(id))
		{
			return null;
		}
		JsonElement? dict = await SendAsync("/" + kind + "/" + id, new (string, string)[1] { ("language", "zh-CN") }, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!dict.HasValue || dict.Value.ValueKind != JsonValueKind.Object)
		{
			dict = await SendAsync("/" + kind + "/" + id, Array.Empty<(string, string)>(), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		if (!dict.HasValue || dict.Value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		TmdbItem item = ParseOne(dict.Value, kind);
		TmdbItem tmdbItem = item;
		tmdbItem.Poster = await BestPosterAsync(id, kind, item.Poster, ct).ConfigureAwait(continueOnCapturedContext: false);
		int seasons = IntProp(dict.Value, "number_of_seasons");
		int episodes = IntProp(dict.Value, "number_of_episodes");
		return (item, seasons, episodes, dict);
	}

	public async Task<List<string>> CreditsAsync(string id, string kind, CancellationToken ct = default(CancellationToken))
	{
		List<string> list = new List<string>();
		if (!HasAccess || string.IsNullOrEmpty(id))
		{
			return list;
		}
		JsonElement? payload = await SendAsync($"/{kind}/{id}/credits", Array.Empty<(string, string)>(), ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Object)
		{
			return list;
		}
		if (payload.Value.TryGetProperty("cast", out var cast) && cast.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement c in cast.EnumerateArray().Take(8))
			{
				string n = StrProp(c, "name");
				if (!string.IsNullOrEmpty(n))
				{
					list.Add(n);
				}
			}
		}
		if (payload.Value.TryGetProperty("crew", out var crew) && crew.ValueKind == JsonValueKind.Array)
		{
			List<string> directors = (from e in crew.EnumerateArray()
				where StrProp(e, "job") == "Director"
				select StrProp(e, "name") into value
				where !string.IsNullOrEmpty(value)
				select value).Take(2).ToList();
			if (directors.Count > 0)
			{
				list.Add("导演 " + string.Join(" / ", directors));
			}
		}
		return list;
	}

	public async Task<List<TmdbItem>> DiscoverRawAsync(string kind, IReadOnlyDictionary<string, string> parameters, int page, CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess)
		{
			return new List<TmdbItem>();
		}
		List<(string Key, string Value)> list = parameters.Select((KeyValuePair<string, string> kv) => (Key: kv.Key, Value: kv.Value)).ToList();
		list.Add(("page", Math.Max(1, page).ToString(CultureInfo.InvariantCulture)));
		list.Add(("include_adult", "false"));
		return ParseList(await SendAsync("/discover/" + kind, list, ct).ConfigureAwait(continueOnCapturedContext: false), kind);
	}

	public async Task<List<TmdbItem>> DiscoverAsync(string kind, string region = "CN", int page = 1, CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess)
		{
			return new List<TmdbItem>();
		}
		return ParseList(await SendAsync("/discover/" + kind, new (string, string)[4]
		{
			("with_origin_country", region),
			("sort_by", "popularity.desc"),
			("page", Math.Max(1, page).ToString(CultureInfo.InvariantCulture)),
			("include_adult", "false")
		}, ct).ConfigureAwait(continueOnCapturedContext: false), kind);
	}

	public async Task<List<TmdbItem>> TrendingAsync(string kind = "tv", string window = "week", CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess)
		{
			return new List<TmdbItem>();
		}
		return ParseList(await SendAsync("/trending/" + kind + "/" + window, Array.Empty<(string, string)>(), ct).ConfigureAwait(continueOnCapturedContext: false), kind);
	}

	public async Task<int> EpisodeCountAsync(string id, string kind, CancellationToken ct = default(CancellationToken))
	{
		string cached = ReadCache($"eps_{id}_{kind}.txt", TimeSpan.FromDays(1));
		if (cached != null && int.TryParse(cached, out var cv))
		{
			return cv;
		}
		(TmdbItem Item, int Seasons, int Episodes, JsonElement? Raw)? d = await DetailAsync(id, kind, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!d.HasValue || d.Value.Episodes <= 0)
		{
			return 0;
		}
		WriteCache($"eps_{id}_{kind}.txt", d.Value.Episodes.ToString(CultureInfo.InvariantCulture));
		return d.Value.Episodes;
	}

	public async Task<int> SeasonEpisodeCountAsync(string id, int season, CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess || string.IsNullOrEmpty(id) || season <= 0)
		{
			return 0;
		}
		string cached = ReadCache($"eps_{id}_s{season}.txt", TimeSpan.FromDays(1));
		if (cached != null && int.TryParse(cached, out var cv))
		{
			return cv;
		}
		JsonElement? payload = await SendAsync($"/tv/{id}/season/{season}", Array.Empty<(string, string)>(), ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Object)
		{
			return 0;
		}
		int n = ((payload.Value.TryGetProperty("episodes", out var eps) && eps.ValueKind == JsonValueKind.Array) ? eps.GetArrayLength() : 0);
		if (n > 0)
		{
			WriteCache($"eps_{id}_s{season}.txt", n.ToString(CultureInfo.InvariantCulture));
		}
		return n;
	}

	public async Task<List<int>> SeasonEpisodeListAsync(string id, string kind, CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess || string.IsNullOrEmpty(id) || kind != "tv")
		{
			return new List<int>();
		}
		JsonElement? dict = await SendAsync("/" + kind + "/" + id, new (string, string)[1] { ("language", "zh-CN") }, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!dict.HasValue || dict.Value.ValueKind != JsonValueKind.Object)
		{
			dict = await SendAsync("/" + kind + "/" + id, Array.Empty<(string, string)>(), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		if (!dict.HasValue || dict.Value.ValueKind != JsonValueKind.Object)
		{
			return new List<int>();
		}
		if (!dict.Value.TryGetProperty("seasons", out var seasons) || seasons.ValueKind != JsonValueKind.Array)
		{
			return new List<int>();
		}
		List<(int Season, int Count)> real = (from d in seasons.EnumerateArray()
			select (Season: IntProp(d, "season_number"), Count: IntProp(d, "episode_count")) into t
			where t.Season >= 1 && t.Count > 0
			orderby t.Season
			select t).ToList();
		if (real.Count <= 1)
		{
			return new List<int>();
		}
		int maxSeason = real.Max(((int Season, int Count) t) => t.Season);
		List<int> outList = Enumerable.Repeat(0, maxSeason).ToList();
		foreach (var (s, c) in real)
		{
			outList[s - 1] = c;
		}
		return outList;
	}

	public async Task<(int Aired, string NextDate)> AirStatusAsync(string id, IReadOnlyList<int>? seasonTotals = null, CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess || string.IsNullOrEmpty(id))
		{
			return (Aired: 0, NextDate: "");
		}
		string cached = ReadCache("air_" + id + ".txt", TimeSpan.FromHours(1));
		if (cached != null)
		{
			string[] parts = cached.Split('|');
			if (parts.Length != 0 && int.TryParse(parts[0], out var a) && a > 0)
			{
				return (Aired: a, NextDate: (parts.Length > 1) ? parts[1] : "");
			}
		}
		(TmdbItem Item, int Seasons, int Episodes, JsonElement? Raw)? d = await DetailAsync(id, "tv", ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!d.HasValue || !d.Value.Raw.HasValue)
		{
			return (Aired: 0, NextDate: "");
		}
		JsonElement raw = d.Value.Raw.Value;
		int aired;
		if (raw.TryGetProperty("last_episode_to_air", out var last) && last.ValueKind == JsonValueKind.Object)
		{
			int sn = Math.Max(1, IntProp(last, "season_number"));
			int ep = IntProp(last, "episode_number");
			int before = (seasonTotals ?? Array.Empty<int>()).Take(Math.Max(0, sn - 1)).Sum();
			aired = before + ep;
		}
		else
		{
			aired = d.Value.Episodes;
		}
		string next = "";
		if (raw.TryGetProperty("next_episode_to_air", out var nx) && nx.ValueKind == JsonValueKind.Object)
		{
			next = StrProp(nx, "air_date");
		}
		WriteCache("air_" + id + ".txt", $"{aired}|{next}");
		return (Aired: aired, NextDate: next);
	}

	public async Task<int> VerifyStatusAsync(CancellationToken ct = default(CancellationToken))
	{
		if (!HasAccess)
		{
			return -1;
		}
		try
		{
			if ((await SendAsync("/configuration", Array.Empty<(string, string)>(), ct).ConfigureAwait(continueOnCapturedContext: false)).HasValue)
			{
				return 200;
			}
			return (Diag.StatusCode > 0) ? Diag.StatusCode : (-3);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return -3;
		}
	}

	public static string PosterUrl(string posterPathOrUrl, string size = "w342")
	{
		return ImageUrl(posterPathOrUrl, size);
	}

	private static List<TmdbItem> ParseList(JsonElement? payload, string kind)
	{
		List<TmdbItem> list = new List<TmdbItem>();
		if (!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Object)
		{
			return list;
		}
		if (!payload.Value.TryGetProperty("results", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			TmdbItem tmdbItem = ParseOne(item, kind);
			if (!string.IsNullOrEmpty(tmdbItem.Name) && !string.IsNullOrEmpty(tmdbItem.Id))
			{
				list.Add(tmdbItem);
			}
		}
		return list;
	}

	private static string OriginCountries(JsonElement d)
	{
		if (!d.TryGetProperty("origin_country", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return "";
		}
		List<string> list = new List<string>();
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind == JsonValueKind.String)
			{
				list.Add((item.GetString() ?? "").Trim().ToUpperInvariant());
			}
		}
		return string.Join(",", list.Where((string x) => x.Length > 0));
	}

	private static TmdbItem ParseOne(JsonElement d, string kind)
	{
		string text = StrProp(d, "name");
		if (text.Length == 0)
		{
			text = StrProp(d, "title");
		}
		string text2 = StrProp(d, "original_name");
		if (text2.Length == 0)
		{
			text2 = StrProp(d, "original_title");
		}
		string text3 = StrProp(d, "first_air_date");
		if (text3.Length == 0)
		{
			text3 = StrProp(d, "release_date");
		}
		string text4 = StrProp(d, "last_air_date");
		string text5 = StrProp(d, "digital_release_date");
		string text6 = StrProp(d, "poster_path");
		string updated = new string[3] { text4, text5, text3 }.FirstOrDefault((string s) => !string.IsNullOrEmpty(s)) ?? "";
		JsonElement value;
		return new TmdbItem
		{
			Id = IntProp(d, "id").ToString(CultureInfo.InvariantCulture),
			Name = text,
			OriginalName = text2,
			Year = ((text3.Length >= 4) ? text3.Substring(0, 4) : ""),
			Poster = (string.IsNullOrEmpty(text6) ? "" : ImageUrl(text6)),
			Overview = StrProp(d, "overview"),
			Kind = kind,
			OriginalLanguage = StrProp(d, "original_language"),
			OriginCountry = OriginCountries(d),
			Rating = ((d.TryGetProperty("vote_average", out value) && value.ValueKind == JsonValueKind.Number) ? value.GetDouble() : 0.0),
			Updated = updated
		};
	}

	private static int IntProp(JsonElement e, string name)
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

	private static string StrProp(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value))
		{
			return "";
		}
		return (value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "") : "";
	}

	private static string? ReadCache(string file, TimeSpan ttl)
	{
		try
		{
			string path = Path.Combine(CacheDir, file);
			if (!File.Exists(path))
			{
				return null;
			}
			if (DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > ttl)
			{
				return null;
			}
			return File.ReadAllText(path);
		}
		catch
		{
			return null;
		}
	}

	private static void WriteCache(string file, string text)
	{
		try
		{
			File.WriteAllText(Path.Combine(CacheDir, file), text);
		}
		catch
		{
		}
	}
}
