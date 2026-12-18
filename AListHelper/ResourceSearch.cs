using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class ResourceSearch
{
	public static readonly string[] DefaultTelegramChannels = new string[3] { "youxigs", "tgwpzy", "jnjy_5" };

	private static HttpClient? _http;

	private static readonly Regex TagRe = new Regex("<[^>]+>", RegexOptions.Compiled);

	private static readonly Regex QuarkLinkRe = new Regex("https?://pan\\.quark\\.cn/s/[A-Za-z0-9]+(?:\\?[^\\s<\"'\\)]*)?", RegexOptions.Compiled);

	public static HttpClient Http => _http ?? (_http = CreateHttp());

	private static HttpClient CreateHttp()
	{
		HttpClientHandler handler = new HttpClientHandler
		{
			AutomaticDecompression = DecompressionMethods.All
		};
		HttpClient httpClient = new HttpClient(handler)
		{
			Timeout = TimeSpan.FromSeconds(25L)
		};
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124 Safari/537.36");
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json, text/html, */*");
		return httpClient;
	}

	public static List<SiteConfig> DefaultSites()
	{
		List<SiteConfig> list = new List<SiteConfig>
		{
			new SiteConfig
			{
				Key = "haosouku",
				Name = "好搜库",
				Url = "https://haosouku.com/api/search?kw={kw}",
				Parser = "standard"
			},
			new SiteConfig
			{
				Key = "pansou",
				Name = "盘搜",
				Url = "https://so.252035.xyz/api/search",
				PostBody = "{\"kw\":\"{kw}\",\"res\":\"all\"}",
				Parser = "pansou"
			},
			new SiteConfig
			{
				Key = "panl9",
				Name = "L9盘搜",
				Url = "https://pan.l9.lc/api/search?kw={kw}",
				Parser = "l9"
			},
			new SiteConfig
			{
				Key = "pansearch",
				Name = "PanSearch",
				Url = "https://www.pansearch.me/api/search?keyword={kw}",
				Parser = "pansearch"
			}
		};
		string[] defaultTelegramChannels = DefaultTelegramChannels;
		foreach (string text in defaultTelegramChannels)
		{
			list.Add(new SiteConfig
			{
				Key = "tg:" + text,
				Name = "TG " + text,
				Parser = "telegram",
				TelegramChannel = text
			});
		}
		return list;
	}

	public static List<SiteConfig> CurrentSites()
	{
		AppSettings settings = AppServices.Settings;
		List<SiteConfig> list = (settings.SearchSites ?? new List<SiteConfig>()).Where((SiteConfig s) => !string.IsNullOrWhiteSpace(s.Key)).ToList();
		if (list.Count == 0)
		{
			return DefaultSites();
		}
		List<SiteConfig> list2 = list.Where((SiteConfig s) => s.Enabled).ToList();
		return (list2.Count > 0) ? list2 : DefaultSites();
	}

	public static async Task<List<SearchResult>> SearchAllAsync(string keyword, CancellationToken ct = default(CancellationToken), IProgress<string>? progress = null)
	{
		return await SearchAsync(keyword, null, ct, progress).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static async Task<List<SearchResult>> SearchAllAsync(string keyword, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return await SearchAsync(keyword, null, ct, progress).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static async Task<List<SearchResult>> SearchAsync(string keyword, IReadOnlyList<SiteConfig>? sites, CancellationToken ct = default(CancellationToken), IProgress<string>? progress = null)
	{
		string kw = (keyword ?? "").Trim();
		if (kw.Length == 0)
		{
			return new List<SearchResult>();
		}
		List<SiteConfig> list = (sites ?? CurrentSites()).Where((SiteConfig s) => s.Enabled).ToList();
		if (list.Count == 0)
		{
			return new List<SearchResult>();
		}
		progress?.Report($"正在并发搜索 {list.Count} 个来源…");
		List<Task<List<SearchResult>>> tasks = list.Select(async (SiteConfig site) =>
		{
			try
			{
				List<SearchResult> r2 = await SearchOneAsync(site, kw, ct).ConfigureAwait(continueOnCapturedContext: false);
				progress?.Report($"{site.Name}：{r2.Count} 条");
				return r2;
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				Exception ex3 = ex2;
				Log.Warn("资源站「" + site.Name + "」搜索失败：" + ex3.Message);
				progress?.Report(site.Name + "：失败（" + ex3.Message + "）");
				return new List<SearchResult>();
			}
		}).ToList();
		List<SearchResult> collected = (await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false)).SelectMany((List<SearchResult> g) => g).ToList();
		foreach (SearchResult r in collected)
		{
			if (string.IsNullOrWhiteSpace(r.SiteName))
			{
				r.SiteName = list.FirstOrDefault((SiteConfig s) => s.Key == r.Site)?.Name ?? r.Site;
			}
		}
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<SearchResult> merged = (from searchResult in collected.Where((SearchResult searchResult) => searchResult.IsQuark && !string.IsNullOrWhiteSpace(searchResult.Url)).OrderByDescending((SearchResult searchResult) => searchResult.Datetime ?? "", StringComparer.Ordinal).ThenByDescending((SearchResult searchResult) => searchResult.Score)
			where seen.Add(NormalizeUrl(searchResult.Url))
			select searchResult).ToList();
		progress?.Report($"共 {merged.Count} 条夸克资源");
		return merged;
	}

	public static Task<List<SearchResult>> SearchSiteAsync(SiteConfig site, string keyword, CancellationToken ct = default(CancellationToken))
	{
		return SearchOneAsync(site, (keyword ?? "").Trim(), ct);
	}

	private static string NormalizeUrl(string url)
	{
		string text = (url ?? "").Trim();
		int num = text.IndexOf('?');
		return ((num > 0) ? text.Substring(0, num) : text).TrimEnd('/').ToLowerInvariant();
	}

	private static async Task<List<SearchResult>> SearchOneAsync(SiteConfig site, string kw, CancellationToken ct)
	{
		if (kw.Length == 0)
		{
			return new List<SearchResult>();
		}
		if (!string.IsNullOrWhiteSpace(site.PostBody))
		{
			site.PostBody.Replace("{kw}", JsonEscape(kw));
		}
		if (string.IsNullOrWhiteSpace(site.PostBody))
		{
			return await FetchOnceAsync(site, kw, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		List<SearchResult> best = new List<SearchResult>();
		for (int attempt = 0; attempt < 4; attempt++)
		{
			ct.ThrowIfCancellationRequested();
			List<SearchResult> batch = await FetchOnceAsync(site, kw, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (batch.Count > best.Count)
			{
				best = batch;
			}
			if (best.Count >= 260 || (attempt > 0 && batch.Count <= best.Count && best.Count > 0) || (attempt == 2 && best.Count < 60))
			{
				break;
			}
			try
			{
				await Task.Delay(1800, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				break;
			}
		}
		return best;
	}

	private static string JsonEscape(string s)
	{
		return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
	}

	private static string BuildUrl(SiteConfig site, string kw)
	{
		string text = site.Url ?? "";
		if (text.Contains("{kw}"))
		{
			return text.Replace("{kw}", Uri.EscapeDataString(kw));
		}
		char c = (text.Contains('?') ? '&' : '?');
		string text2 = ((site.Parser == "pansearch") ? "keyword" : "kw");
		return text + c + text2 + "=" + Uri.EscapeDataString(kw);
	}

	private static async Task<List<SearchResult>> FetchOnceAsync(SiteConfig site, string kw, CancellationToken ct)
	{
		switch ((site.Parser ?? "standard").ToLowerInvariant())
		{
		case "telegram":
			return await FetchTelegramAsync(site, kw, ct).ConfigureAwait(continueOnCapturedContext: false);
		default:
		{
			string url = BuildUrl(site, kw);
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			if (!string.IsNullOrWhiteSpace(site.PostBody))
			{
				req.Method = HttpMethod.Post;
				req.Content = new StringContent(site.PostBody.Replace("{kw}", JsonEscape(kw)), Encoding.UTF8, "application/json");
			}
			if (Uri.TryCreate(url, UriKind.Absolute, out Uri u0))
			{
				req.Headers.TryAddWithoutValidation("Referer", u0.Scheme + "://" + u0.Authority + "/");
			}
			string text = null;
			for (int attempt = 0; attempt < 5; attempt++)
			{
				ct.ThrowIfCancellationRequested();
				try
				{
					using (HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						if (resp.StatusCode == HttpStatusCode.OK)
						{
							string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
							if (IsCompleteJson(body))
							{
								text = body;
								break;
							}
							if (text == null && body.Contains("merged_by_type"))
							{
								string salvaged = SalvageMergedByType(body);
								if (salvaged != null)
								{
									text = salvaged;
								}
							}
							goto end_IL_02e6;
						}
						end_IL_02e6:;
					}
					goto IL_0467;
				}
				catch (OperationCanceledException) when (!ct.IsCancellationRequested)
				{
					goto IL_0467;
				}
				IL_0467:
				if (attempt < 4)
				{
					await Task.Delay(1500, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			if (text == null)
			{
				return new List<SearchResult>();
			}
			return ParseSiteResponse(site, text);
		}
		}
	}

	private static bool IsCompleteJson(string text)
	{
		string text2 = (text ?? "").Trim();
		if (text2.Length < 2)
		{
			return false;
		}
		if (!text2.StartsWith("{") && !text2.StartsWith("["))
		{
			return false;
		}
		try
		{
			using (JsonDocument.Parse(text2))
			{
				return true;
			}
		}
		catch
		{
			return false;
		}
	}

	public static string? SalvageMergedByType(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return null;
		}
		int num = text.IndexOf("\"merged_by_type\"", StringComparison.Ordinal);
		if (num < 0)
		{
			return null;
		}
		int num2 = text.IndexOf('{', num);
		if (num2 < 0)
		{
			return null;
		}
		int num3 = 0;
		bool flag = false;
		bool flag2 = false;
		int num4 = -1;
		for (int i = num2; i < text.Length; i++)
		{
			char c = text[i];
			if (flag2)
			{
				flag2 = false;
			}
			else if ((c == '\\') & flag)
			{
				flag2 = true;
			}
			else if (c == '"')
			{
				flag = !flag;
			}
			else
			{
				if (flag)
				{
					continue;
				}
				if (c == '{')
				{
					num3++;
				}
				if (c == '}')
				{
					num3--;
					if (num3 == 0)
					{
						num4 = i;
						break;
					}
				}
			}
		}
		if (num4 < 0)
		{
			return null;
		}
		int num5 = num2;
		string text2 = text.Substring(num5, num4 + 1 - num5);
		try
		{
			using (JsonDocument.Parse(text2))
			{
			}
		}
		catch
		{
			return null;
		}
		return "{\"data\":{\"merged_by_type\":" + text2 + "}}";
	}

	public static List<SearchResult> ParseSiteResponse(SiteConfig site, string text)
	{
		List<SearchResult> list = new List<SearchResult>();
		if (string.IsNullOrWhiteSpace(text))
		{
			return list;
		}
		JsonElement value;
		JsonElement root;
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(text);
			value = jsonDocument.RootElement;
			root = value.Clone();
		}
		catch
		{
			return list;
		}
		string text2 = site.Key ?? "";
		List<SearchResult> list3;
		if (root.ValueKind == JsonValueKind.Object)
		{
			if (root.TryGetProperty("data", out var value2) && value2.ValueKind == JsonValueKind.Array && !root.TryGetProperty("merged_by_type", out value) && value2.EnumerateArray().Any((JsonElement x) => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("content", out var value10) && value10.ValueKind == JsonValueKind.String && (value10.GetString() ?? "").Contains("href")))
			{
				foreach (JsonElement item in value2.EnumerateArray())
				{
					if (item.ValueKind != JsonValueKind.Object)
					{
						continue;
					}
					string text3 = ((item.TryGetProperty("content", out var value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "") : "");
					if (text3.Length == 0)
					{
						continue;
					}
					string title = TagRe.Replace(text3, "").Split('\n').FirstOrDefault()?.Trim() ?? "";
					Match match = Regex.Match(text3, "https?://[^\\s<>\"]+");
					if (match.Success)
					{
						string value4 = match.Value;
						if (value4.Contains("pan."))
						{
							list.Add(new SearchResult
							{
								Provider = ProviderName(value4),
								Url = value4,
								Title = title,
								Datetime = ((item.TryGetProperty("time", out var value5) && value5.ValueKind == JsonValueKind.String) ? (value5.GetString() ?? "") : ""),
								Site = text2
							});
						}
					}
				}
				if (list.Count > 0)
				{
					return list;
				}
			}
			if (root.TryGetProperty("data", out var value6) && value6.ValueKind == JsonValueKind.Object && value6.TryGetProperty("resources", out var value7) && value7.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item2 in value7.EnumerateArray())
				{
					if (item2.ValueKind == JsonValueKind.Object)
					{
						string text4 = Str(item2, "url");
						if (text4.Length != 0)
						{
							list.Add(new SearchResult
							{
								Provider = ProviderName(text4),
								Url = text4,
								Passcode = Str(item2, "password"),
								Title = Str(item2, "title"),
								Datetime = Str(item2, "create_time"),
								Site = text2
							});
						}
					}
				}
				return list;
			}
			if (root.TryGetProperty("data", out var value8) && value8.ValueKind == JsonValueKind.Object && value8.TryGetProperty("merged_by_type", out var value9) && value9.ValueKind == JsonValueKind.Object)
			{
				foreach (JsonProperty item3 in value9.EnumerateObject())
				{
					if (item3.Value.ValueKind != JsonValueKind.Array)
					{
						continue;
					}
					foreach (JsonElement item4 in item3.Value.EnumerateArray())
					{
						if (item4.ValueKind == JsonValueKind.Object)
						{
							string text5 = Str(item4, "url");
							if (text5.Length != 0)
							{
								list.Add(new SearchResult
								{
									Provider = item3.Name,
									Url = text5,
									Passcode = Str(item4, "password"),
									Title = Str(item4, "note"),
									Datetime = Str(item4, "datetime"),
									Site = text2,
									Score = ScoreOf(item4)
								});
							}
						}
					}
				}
				return list;
			}
			if (TryParseLoose(root, text2, out List<SearchResult> list2))
			{
				return list2;
			}
		}
		else if (root.ValueKind == JsonValueKind.Array && TryParseLoose(root, text2, out list3))
		{
			return list3;
		}
		foreach (Match item5 in QuarkLinkRe.Matches(text))
		{
			list.Add(new SearchResult
			{
				Url = item5.Value,
				Title = "",
				Site = text2,
				Provider = "quark"
			});
		}
		return list;
	}

	private static bool TryParseLoose(JsonElement root, string siteKey, out List<SearchResult> list)
	{
		list = new List<SearchResult>();
		JsonElement jsonElement = default;
		bool flag = false;
		if (root.ValueKind == JsonValueKind.Array)
		{
			jsonElement = root;
			flag = true;
		}
		else if (root.ValueKind == JsonValueKind.Object)
		{
			JsonElement value2;
			JsonElement value3;
			if (root.TryGetProperty("data", out var value) && value.ValueKind == JsonValueKind.Array)
			{
				jsonElement = value;
				flag = true;
			}
			else if (root.TryGetProperty("data", out value2) && value2.ValueKind == JsonValueKind.Object && value2.TryGetProperty("list", out value3) && value3.ValueKind == JsonValueKind.Array)
			{
				jsonElement = value3;
				flag = true;
			}
		}
		if (!flag)
		{
			return false;
		}
		foreach (JsonElement item in jsonElement.EnumerateArray())
		{
			if (item.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			string text = Str(item, "url");
			if (text.Length == 0)
			{
				text = Str(item, "link");
			}
			if (text.Length != 0)
			{
				string text2 = Str(item, "provider");
				string text3 = Str(item, "password");
				if (text3.Length == 0)
				{
					text3 = Str(item, "passcode");
				}
				string text4 = Str(item, "note");
				if (text4.Length == 0)
				{
					text4 = Str(item, "title");
				}
				list.Add(new SearchResult
				{
					Provider = ((text2.Length > 0) ? text2 : ProviderName(text)),
					Url = text,
					Passcode = text3,
					Title = text4,
					Datetime = Str(item, "datetime"),
					Site = siteKey,
					Score = ScoreOf(item)
				});
			}
		}
		return true;
	}

	private static int ScoreOf(JsonElement item)
	{
		if (item.TryGetProperty("relevance_score", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var value2))
		{
			return value2;
		}
		if (item.TryGetProperty("evaluation", out var value3) && value3.ValueKind == JsonValueKind.Object && value3.TryGetProperty("overall", out var value4) && value4.ValueKind == JsonValueKind.Number && value4.TryGetInt32(out var value5))
		{
			return value5;
		}
		return 0;
	}

	private static string Str(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value))
		{
			return "";
		}
		if (value.ValueKind == JsonValueKind.String)
		{
			return value.GetString() ?? "";
		}
		if (value.ValueKind == JsonValueKind.Number)
		{
			return value.ToString();
		}
		return "";
	}

	private static async Task<List<SearchResult>> FetchTelegramAsync(SiteConfig site, string kw, CancellationToken ct)
	{
		List<SearchResult> list = new List<SearchResult>();
		string channel = ((string.IsNullOrWhiteSpace(site.TelegramChannel) && site.Key.StartsWith("tg:")) ? site.Key.Substring(3) : site.TelegramChannel);
		if (string.IsNullOrWhiteSpace(channel))
		{
			return list;
		}
		string url = "https://t.me/s/" + channel + "?q=" + Uri.EscapeDataString(kw);
		using HttpResponseMessage resp = await Http.GetAsync(url, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!resp.IsSuccessStatusCode)
		{
			return list;
		}
		string[] blocks = (await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false)).Split("tgme_widget_message_wrap", StringSplitOptions.RemoveEmptyEntries);
		foreach (string block in blocks.Skip(1))
		{
			string text = WebUtility.HtmlDecode(TagRe.Replace(block, " ")).Replace("\u00a0", " ").Trim();
			if (text.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			foreach (Match m in QuarkLinkRe.Matches(text))
			{
				string share = m.Value;
				string title = text.Replace(share, " ").Trim();
				if (title.Length > 200)
				{
					title = title.Substring(0, 200) + "…";
				}
				list.Add(new SearchResult
				{
					Provider = "quark",
					Url = share,
					Title = title,
					Site = site.Key,
					SiteName = site.Name
				});
			}
		}
		return list;
	}

	public static string ProviderName(string? url)
	{
		string text = (url ?? "").ToLowerInvariant();
		if (text.Contains("pan.quark.cn"))
		{
			return "quark";
		}
		if (text.Contains("115.com"))
		{
			return "115";
		}
		if (text.Contains("pan.xunlei.com"))
		{
			return "xunlei";
		}
		if (text.Contains("aliyundrive") || text.Contains("alipan.com"))
		{
			return "aliyun";
		}
		if (text.Contains("pan.uc.cn"))
		{
			return "uc";
		}
		if (text.Contains("123pan") || text.Contains("123684") || text.Contains("123865"))
		{
			return "123";
		}
		if (text.Contains("cloud.189.cn"))
		{
			return "tianyi";
		}
		return "other";
	}

	public static int? MatchStrength(string? title, string? target)
	{
		string s = Regex.Replace(TransferService.NormalizeShowFolder(target), "(第.{1,3}[季部]|Season\\s*\\d+)", "");
		string text = Compact(s);
		if (text.Length == 0)
		{
			return 3;
		}
		string text2 = ShareRules.CjkOnly(text);
		string text3 = NormalizeTitle(title);
		string text4 = Compact(text3);
		int num = text4.IndexOf(text, StringComparison.Ordinal);
		if (num >= 0)
		{
			string text5 = ShareRules.CjkOnly(text4.Substring(0, num));
			if (text5.Length > Math.Max(1, text2.Length / 2))
			{
				return null;
			}
			string text6 = ShareRules.CjkOnly(text4.Substring(num + text.Length));
			if (text6.Length > 0 && text6.Length > text2.Length)
			{
				string[] source = new string[21]
				{
					"更新至", "更新到", "更新", "更至", "全集", "完结", "年番", "国漫", "动漫", "动画",
					"剧集", "电影", "国语", "中字", "双语", "高清", "蓝光", "画质", "码率", "合集",
					"抢先"
				};
				if (!source.Any(text6.Contains))
				{
					return null;
				}
			}
			return 3;
		}
		if (text2.Length >= 2)
		{
			int num2 = text4.IndexOf(text2, StringComparison.Ordinal);
			if (num2 >= 0)
			{
				string text7 = ShareRules.CjkOnly(text4.Substring(0, num2));
				string text8 = ShareRules.CjkOnly(text4.Substring(num2 + text2.Length));
				if (text7.Length <= Math.Max(1, text2.Length / 2) && text8.Length <= text2.Length + 2)
				{
					return 3;
				}
			}
		}
		if (text2.Length >= 3)
		{
			string pattern = string.Concat(string.Concat(from ch in text2.SkipLast(1)
				select Regex.Escape(ch.ToString()) + "[a-z0-9]*"), Regex.Escape(text2[text2.Length - 1].ToString()));
			if (Regex.IsMatch(text3, pattern, RegexOptions.IgnoreCase))
			{
				return 2;
			}
		}
		return null;
	}

	public static bool Relevant(string? title, string? target)
	{
		return MatchStrength(title, target).HasValue;
	}

	public static string NormalizeTitle(string? s)
	{
		string text = (s ?? "").Normalize(NormalizationForm.FormC);
		return text.Replace("【", "[").Replace("】", "]").Replace("（", "(")
			.Replace("）", ")")
			.Replace("《", "")
			.Replace("》", "")
			.ToLowerInvariant();
	}

	public static string Compact(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		return new string((from ch in s.ToLowerInvariant()
			where char.IsLetterOrDigit(ch)
			select ch).ToArray());
	}

	public static SearchResult? FullestShare(IEnumerable<SearchResult> candidates, string title)
	{
		List<SearchResult> list = candidates.Where((SearchResult r) => r.IsQuark).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		string want = TransferService.NormalizeShowFolder(title);
		List<SearchResult> list2 = list.Where((SearchResult r) => MatchStrength(r.Title, want).HasValue).ToList();
		List<SearchResult> source = ((list2.Count > 0) ? list2 : list);
		return (from r in source
			orderby r.MaxEpisode descending, r.Score + (ShareRules.LooksLikeFullPack(r.Title) ? 1 : 0) descending
			select r).FirstOrDefault();
	}
}
