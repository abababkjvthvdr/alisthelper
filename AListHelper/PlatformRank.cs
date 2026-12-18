using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class PlatformRank
{
	public enum Source
	{
		Bilibili,
		Tencent,
		Iqiyi,
		Youku
	}

	public sealed class Item
	{
		public Source Source { get; set; } = Source.Bilibili;

		public string Title { get; set; } = "";

		public string Cover { get; set; } = "";

		public string Year { get; set; } = "";

		public double Score { get; set; }

		public string EpisodeHint { get; set; } = "";

		public string Overview { get; set; } = "";

		public int RankInSource { get; set; }

		public string NativeId { get; set; } = "";

		public string SourceId { get; set; } = "";

		public string Category { get; set; } = "动漫";

		public bool InRank { get; set; } = true;

		public string DetailUrl { get; set; } = "";

		public string NormalizedTitle
		{
			get
			{
				string text = Title ?? "";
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
				text = text.Normalize(NormalizationForm.FormKC);
				return new string((from ch in text.ToLowerInvariant()
					where char.IsLetterOrDigit(ch)
					select ch).ToArray());
			}
		}

		public HotItem ToHotItem()
		{
			bool flag = Source == Source.Bilibili;
			int num = (int.TryParse(NativeId, out var result) ? result : 0);
			return new HotItem
			{
				Id = (flag ? $"bili-{num}-tv" : (string.IsNullOrEmpty(SourceId) ? Title : SourceId)),
				Title = Title,
				Cover = Cover,
				Year = Year,
				Type = Category,
				Score = Score,
				Updated = EpisodeHint,
				Overview = Overview,
				TmdbKind = "tv",
				BiliSeasonId = (flag ? num : 0),
				TotalEpisodes = 0,
				BiliPlatform = (flag ? "" : SourceName(Source)),
				RankInSource = RankInSource,
				DetailUrl = DetailUrl
			};
		}
	}

	public sealed class Lookup
	{
		public Source Source { get; set; }

		public string SourceName { get; set; } = "";

		public string Title { get; set; } = "";

		public string Cover { get; set; } = "";

		public string Banner { get; set; } = "";

		public string Year { get; set; } = "";

		public double Score { get; set; }

		public string Kind { get; set; } = "";

		public string EpisodeHint { get; set; } = "";

		public string Overview { get; set; } = "";

		public string Cast { get; set; } = "";

		public string NativeId { get; set; } = "";

		public string DetailUrl { get; set; } = "";
	}

	private static readonly Dictionary<string, string> TencentChannels = new Dictionary<string, string>
	{
		["动漫"] = "100119",
		["剧集"] = "100113",
		["电影"] = "100114"
	};

	private static HttpClient Http => ResourceSearch.Http;

	public static string SourceName(Source s)
	{
		return s switch
		{
			Source.Bilibili => "B 站", 
			Source.Tencent => "腾讯视频", 
			Source.Iqiyi => "爱奇艺", 
			_ => "优酷", 
		};
	}

	private static async Task<JsonElement?> GetJsonAsync(string url, string? referer, CancellationToken ct)
	{
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
		if (referer != null)
		{
			req.Headers.TryAddWithoutValidation("Referer", referer);
		}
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

	public static async Task<List<Item>> TencentAsync(string channel = "动漫", CancellationToken ct = default(CancellationToken))
	{
		string cid = (TencentChannels.TryGetValue(channel, out string c) ? c : channel);
		var body = new
		{
			page_params = new Dictionary<string, object>
			{
				["page_type"] = "channel",
				["page_id"] = cid,
				["scene"] = "channel",
				["new_mark_label_enabled"] = "1",
				["vl_to_mvl"] = "",
				["ad_exp_ids"] = "",
				["ams_cookies"] = "",
				["ad_trans_data"] = "{\"ad_request_id\":\"alisthelper\",\"game_sessions\":[]}",
				["skip_privacy_types"] = "0",
				["support_click_scan"] = "1"
			},
			page_bypass_params = new Dictionary<string, object>
			{
				["params"] = new Dictionary<string, string>
				{
					["platform_id"] = "2",
					["caller_id"] = "3000010",
					["data_mode"] = "default",
					["user_mode"] = "default",
					["specified_strategy"] = "",
					["page_type"] = "channel",
					["page_id"] = cid,
					["scene"] = "channel",
					["new_mark_label_enabled"] = "1"
				},
				["scene"] = "channel",
				["app_version"] = "",
				["abtest_bypass_id"] = ""
			},
			page_context = (object)null
		};
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, "https://pbaccess.video.qq.com/trpc.vector_layout.page_view.PageService/getPage?video_appid=3000010&vversion_platform=2");
		req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
		req.Headers.TryAddWithoutValidation("Origin", "https://v.qq.com/");
		req.Headers.TryAddWithoutValidation("Referer", "https://v.qq.com/");
		JsonElement? root;
		try
		{
			using HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!resp.IsSuccessStatusCode)
			{
				return new List<Item>();
			}
			using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
			root = doc.RootElement.Clone();
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			return new List<Item>();
		}
		if (!root.HasValue || root.Value.ValueKind != JsonValueKind.Object)
		{
			return new List<Item>();
		}
		if (!root.Value.TryGetProperty("data", out var d) || d.ValueKind != JsonValueKind.Object)
		{
			return new List<Item>();
		}
		if (!d.TryGetProperty("CardList", out var cards) || cards.ValueKind != JsonValueKind.Array)
		{
			return new List<Item>();
		}
		List<Item> outList = new List<Item>();
		int cardIndex = 0;
		_003C_003Ec__DisplayClass7_1 CS_0024_003C_003E8__locals3 = default;
		foreach (JsonElement card in cards.EnumerateArray())
		{
			bool isRankModule = cardIndex < 3;
			cardIndex++;
			if (!card.TryGetProperty("children_list", out var children) || children.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			foreach (JsonProperty child in children.EnumerateObject())
			{
				if (child.Value.ValueKind != JsonValueKind.Object || !child.Value.TryGetProperty("cards", out var list) || list.ValueKind != JsonValueKind.Array)
				{
					continue;
				}
				foreach (JsonElement cc in list.EnumerateArray())
				{
					if (cc.ValueKind != JsonValueKind.Object || !cc.TryGetProperty("params", out CS_0024_003C_003E8__locals3.p) || CS_0024_003C_003E8__locals3.p.ValueKind != JsonValueKind.Object)
					{
						continue;
					}
					string title = S("title").Trim();
					string cidValue = S("cid");
					if (title.Length == 0 || cidValue.Length == 0)
					{
						continue;
					}
					string vertical = Https(S("image_url_vertical"));
					string banner = Https((S("pic_498x280").Length > 0) ? S("pic_498x280") : S("image_url"));
					if (vertical.Length == 0 && banner.Length == 0)
					{
						continue;
					}
					string hint = S("episode_updated");
					if (hint.Length == 0)
					{
						hint = S("marklabel_1_prime_text");
					}
					if (hint.Length == 0)
					{
						hint = S("marklabel_0_prime_text");
					}
					bool hasDate = S("publish_date").Length > 0;
					if (hint.Length != 0 || (((channel == "电影") & hasDate) && vertical.Length > 0))
					{
						string genre = S("main_genre");
						if (!(channel == "电影") || (!genre.Contains("综艺") && !genre.Contains("真人秀")))
						{
							int bar = title.IndexOf('|');
							string cleanTitle = ((bar >= 0) ? title.Substring(0, bar).Trim() : title);
							string year = S("publish_date");
							outList.Add(new Item
							{
								Source = Source.Tencent,
								Title = cleanTitle,
								Cover = ((vertical.Length > 0) ? vertical : banner),
								Year = ((year.Length >= 4) ? year.Substring(0, 4) : ""),
								Score = 0.0,
								EpisodeHint = hint,
								Overview = genre,
								RankInSource = outList.Count + 1,
								NativeId = cidValue,
								SourceId = cidValue,
								Category = channel,
								InRank = isRankModule,
								DetailUrl = "https://v.qq.com/x/cover/" + cidValue + ".html"
							});
							CS_0024_003C_003E8__locals3 = default;
						}
					}
					string S(string name)
					{
						JsonElement value;
						return (CS_0024_003C_003E8__locals3.p.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "") : "";
					}
				}
				list = default;
			}
			children = default;
		}
		HashSet<string> seen = new HashSet<string>();
		return outList.Where((Item i) => seen.Add(i.NativeId)).ToList();
	}

	public static async Task<List<Item>> IqiyiAsync(int block = 1, string channel = "动漫", CancellationToken ct = default(CancellationToken))
	{
		string text;
		if (channel == "剧集")
		{
			text = "tv";
		}
		else
		{
			text = ((!(channel == "电影")) ? "cartoon" : "film");
		}
		string slug = text;
		JsonElement? root = await GetJsonAsync("https://mesh.if.iqiyi.com/portal/lw/v5/channel/" + slug, "https://www.iqiyi.com/dongman/", ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!root.HasValue || root.Value.ValueKind != JsonValueKind.Object)
		{
			return new List<Item>();
		}
		if (!root.Value.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
		{
			return new List<Item>();
		}
		string wanted = "rank_list_" + block;
		_003C_003Ec__DisplayClass8_0 CS_0024_003C_003E8__locals4 = default;
		foreach (JsonElement item in items.EnumerateArray())
		{
			if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("video", out var videos) || videos.ValueKind != JsonValueKind.Array)
			{
				continue;
			}
			foreach (JsonElement vItem in videos.EnumerateArray())
			{
				JsonElement v = vItem;
				if (v.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string blockId = ((v.TryGetProperty("block_id", out var b) && b.ValueKind == JsonValueKind.String) ? b.GetString() : "");
				if (blockId != wanted || !v.TryGetProperty("data", out var list) || list.ValueKind != JsonValueKind.Array)
				{
					continue;
				}
				List<Item> outList = new List<Item>();
				int idx = 0;
				foreach (JsonElement item2 in list.EnumerateArray())
				{
					CS_0024_003C_003E8__locals4.x = item2;
					idx++;
					if (CS_0024_003C_003E8__locals4.x.ValueKind != JsonValueKind.Object)
					{
						continue;
					}
					string title = S("title");
					if (title.Length == 0)
					{
						title = S("display_name");
					}
					title = title.Trim();
					if (title.Length == 0)
					{
						continue;
					}
					string poster = Https((S("image_url_normal").Length > 0) ? S("image_url_normal") : S("image_cover"));
					if (poster.Length != 0)
					{
						string scoreText = S("sns_score");
						string showDate = S("showDate");
						string overview = S("description");
						if (overview.Length == 0)
						{
							overview = S("desc");
						}
						string albumId = ((CS_0024_003C_003E8__locals4.x.TryGetProperty("album_id", out var aid) && aid.ValueKind == JsonValueKind.Number) ? aid.GetInt64().ToString() : "");
						outList.Add(new Item
						{
							Source = Source.Iqiyi,
							Title = title,
							Cover = poster,
							Year = ((showDate.Length >= 4) ? showDate.Substring(0, 4) : ""),
							Score = (double.TryParse(scoreText, out var sc) ? sc : 0.0),
							EpisodeHint = "",
							Overview = overview,
							RankInSource = idx,
							NativeId = albumId,
							SourceId = albumId,
							Category = channel,
							DetailUrl = S("page_url")
						});
						aid = default;
						CS_0024_003C_003E8__locals4 = default;
					}
					string S(string name)
					{
						JsonElement value;
						return (CS_0024_003C_003E8__locals4.x.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "") : "";
					}
				}
				return outList;
			}
			videos = default;
		}
		return new List<Item>();
	}

	public static async Task<List<Lookup>> LookupAsync(string keyword, int limit = 8, CancellationToken ct = default(CancellationToken))
	{
		string kw = (keyword ?? "").Trim();
		if (kw.Length == 0)
		{
			return new List<Lookup>();
		}
		Task<List<Lookup>> biliTask = BilibiliLookupAsync(kw, limit, ct);
		Task<List<Lookup>> iqiyiTask = IqiyiLookupAsync(kw, limit, ct);
		Task<List<Lookup>> youkuTask = YoukuLookupAsync(kw, limit, ct);
		InlineArray3<Task<List<Lookup>>> buffer = default;
		buffer[0] = biliTask;
		buffer[1] = iqiyiTask;
		buffer[2] = youkuTask;
		await Task.WhenAll<List<Lookup>>(buffer).ConfigureAwait(continueOnCapturedContext: false);
		List<Lookup> all = biliTask.Result.Concat(iqiyiTask.Result).Concat(youkuTask.Result).ToList();
		Dictionary<string, Lookup> best = new Dictionary<string, Lookup>();
		List<string> order = new List<string>();
		foreach (Lookup l in all)
		{
			if (!best.TryGetValue(l.Title, out Lookup exist))
			{
				best[l.Title] = l;
				order.Add(l.Title);
				continue;
			}
			if ((!string.IsNullOrEmpty(l.Cast) && string.IsNullOrEmpty(exist.Cast)) || (l.Score > exist.Score && exist.Score == 0.0))
			{
				best[l.Title] = l;
			}
			else if (string.IsNullOrEmpty(exist.Cover) && !string.IsNullOrEmpty(l.Cover))
			{
				best[l.Title] = l;
			}
			exist = null;
		}
		return (from k in order
			select best[k] into lookup
			orderby Fit(lookup.Title) descending, lookup.Source == Source.Bilibili descending, lookup.Score descending
			select lookup).Take(limit).ToList();
		int Fit(string t)
		{
			if (t == kw)
			{
				return 3;
			}
			if (t.StartsWith(kw, StringComparison.Ordinal))
			{
				return 2;
			}
			if (t.Contains(kw, StringComparison.Ordinal))
			{
				return 1;
			}
			if (Math.Abs(t.Length - kw.Length) <= 2 && t.Length >= 4 && kw.Length >= 4 && t.Zip(kw).Count(((char First, char Second) p) => p.First != p.Second) <= 2)
			{
				return 1;
			}
			return 0;
		}
	}

	public static async Task<List<Lookup>> BilibiliLookupAsync(string keyword, int limit = 8, CancellationToken ct = default(CancellationToken))
	{
		List<AnimePoster.Anime> hits = await AnimePoster.SearchAllAsync(keyword, ct).ConfigureAwait(continueOnCapturedContext: false);
		AnimePoster.Anime first = hits.FirstOrDefault();
		if (first != null && first.Title != keyword && !hits.Any((AnimePoster.Anime h) => h.Title == keyword))
		{
			AnimePoster.Anime exact = (await AnimePoster.SearchAsync(first.Title, "media_bangumi", ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((AnimePoster.Anime h) => h.Title == first.Title && h.SeasonId == first.SeasonId);
			if (exact != null)
			{
				hits = new AnimePoster.Anime[1] { exact }.Concat(hits.Where((AnimePoster.Anime h) => h.SeasonId != first.SeasonId)).ToList();
			}
		}
		return hits.Take(limit).Select((AnimePoster.Anime a) =>
		{
			string category = a.Category;
			bool flag = category == "国创" || category == "番剧";
			return new Lookup
			{
				Source = Source.Bilibili,
				SourceName = "B 站",
				Title = a.Title,
				Cover = a.Cover,
				Banner = a.Banner,
				Year = a.Year,
				Score = a.Score,
				Kind = (flag ? "动漫" : "剧集"),
				EpisodeHint = a.EpisodeHint,
				Overview = a.Overview,
				Cast = a.VoiceActors,
				NativeId = a.SeasonId.ToString(),
				DetailUrl = $"https://www.bilibili.com/bangumi/play/ss{a.SeasonId}"
			};
		}).ToList();
	}

	public static async Task<List<Lookup>> IqiyiLookupAsync(string keyword, int limit = 8, CancellationToken ct = default(CancellationToken))
	{
		string kw = (keyword ?? "").Trim();
		if (kw.Length == 0)
		{
			return new List<Lookup>();
		}
		JsonElement? root = await GetJsonAsync("https://mesh.if.iqiyi.com/portal/lw/search/homePageV3?key=" + Uri.EscapeDataString(kw) + "&pageNum=1&pageSize=20&source=default", "https://so.iqiyi.com/", ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!root.HasValue || root.Value.ValueKind != JsonValueKind.Object)
		{
			return new List<Lookup>();
		}
		if (!root.Value.TryGetProperty("data", out var data) || !data.TryGetProperty("templates", out var templates) || templates.ValueKind != JsonValueKind.Array)
		{
			return new List<Lookup>();
		}
		List<Lookup> outList = new List<Lookup>();
		HashSet<string> seen = new HashSet<string>();
		_003C_003Ec__DisplayClass12_0 CS_0024_003C_003E8__locals9 = default;
		foreach (JsonElement t in templates.EnumerateArray())
		{
			if (t.ValueKind != JsonValueKind.Object || !t.TryGetProperty("template", out var tpl) || tpl.ValueKind != JsonValueKind.Number || tpl.GetInt32() != 101 || !t.TryGetProperty("albumInfo", out CS_0024_003C_003E8__locals9.a) || CS_0024_003C_003E8__locals9.a.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			string title = ((CS_0024_003C_003E8__locals9.a.TryGetProperty("title", out var tt) && tt.ValueKind == JsonValueKind.String) ? (tt.GetString() ?? "").Trim() : "");
			if (title.Length == 0)
			{
				continue;
			}
			string id;
			if (CS_0024_003C_003E8__locals9.a.TryGetProperty("qipuId", out var q))
			{
				if (q.ValueKind == JsonValueKind.Number)
				{
					id = q.GetInt64().ToString();
				}
				else
				{
					id = ((q.ValueKind == JsonValueKind.String) ? (q.GetString() ?? "") : "");
				}
			}
			else
			{
				id = "";
			}
			if (!seen.Add((id.Length > 0) ? id : title))
			{
				continue;
			}
			string channel = S("channel");
			string kind;
			if (channel.Contains("动漫"))
			{
				kind = "动漫";
			}
			else if (channel.Contains("电影"))
			{
				kind = "电影";
			}
			else
			{
				kind = ((channel.Contains("电视剧") || channel.Contains("剧集")) ? "剧集" : "");
			}
			string year = ((CS_0024_003C_003E8__locals9.a.TryGetProperty("year", out var y) && y.ValueKind == JsonValueKind.Object && y.TryGetProperty("value", out var yv) && yv.ValueKind == JsonValueKind.String) ? (yv.GetString() ?? "") : "");
			string brief = ((CS_0024_003C_003E8__locals9.a.TryGetProperty("brief", out var br) && br.ValueKind == JsonValueKind.Object && br.TryGetProperty("value", out var bv) && bv.ValueKind == JsonValueKind.String) ? (bv.GetString() ?? "") : "");
			string intro = S("introduction");
			List<string> people = new List<string>();
			string[] array = new string[2] { "directors", "actors" };
			foreach (string key in array)
			{
				if (CS_0024_003C_003E8__locals9.a.TryGetProperty(key, out var pk) && pk.ValueKind == JsonValueKind.Object && pk.TryGetProperty("value", out var pv) && pv.ValueKind == JsonValueKind.Array)
				{
					people.AddRange(from x in pv.EnumerateArray()
						where x.ValueKind == JsonValueKind.Object && x.TryGetProperty("title", out var value) && value.ValueKind == JsonValueKind.String
						select x.GetProperty("title").GetString() ?? "");
				}
				pk = default;
				pv = default;
			}
			string cats = ((CS_0024_003C_003E8__locals9.a.TryGetProperty("category", out var ct2) && ct2.ValueKind == JsonValueKind.Object && ct2.TryGetProperty("value", out var cv) && cv.ValueKind == JsonValueKind.String) ? (cv.GetString() ?? "") : "");
			outList.Add(new Lookup
			{
				Source = Source.Iqiyi,
				SourceName = "爱奇艺",
				Title = title,
				Cover = S("img"),
				Banner = S("imgH"),
				Year = year,
				Score = 0.0,
				Kind = kind,
				EpisodeHint = S("subscriptContent"),
				Overview = ((brief.Length > 0) ? brief : intro),
				Cast = string.Join("\n", new string[2]
				{
					string.Join("、", people),
					cats
				}.Where((string s) => s.Length > 0)),
				NativeId = id,
				DetailUrl = S("pageUrl")
			});
			CS_0024_003C_003E8__locals9 = default;
			tpl = default;
			tt = default;
			q = default;
			y = default;
			yv = default;
			br = default;
			bv = default;
			ct2 = default;
			cv = default;
			string S(string name)
			{
				JsonElement value;
				return (CS_0024_003C_003E8__locals9.a.TryGetProperty(name, out value) && value.ValueKind == JsonValueKind.String) ? (value.GetString() ?? "") : "";
			}
		}
		return outList.Take(limit).ToList();
	}

	public static async Task<List<Lookup>> YoukuLookupAsync(string keyword, int limit = 8, CancellationToken ct = default(CancellationToken))
	{
		string kw = (keyword ?? "").Trim();
		string wrapped = "'" + kw + "'";
		HashSet<string> seenTitle = new HashSet<string>();
		return (from y in (from y in await YoukuRank.SearchAsync(kw, ct).ConfigureAwait(continueOnCapturedContext: false)
				where !string.IsNullOrEmpty(y.Cover)
				where y.Title == kw || y.Title.StartsWith(kw, StringComparison.Ordinal) || y.Title.Contains(wrapped, StringComparison.Ordinal)
				where seenTitle.Add(y.Title)
				select y).Take(limit)
			select new Lookup
			{
				Source = Source.Youku,
				SourceName = "优酷",
				Title = y.Title,
				Cover = y.Cover,
				Banner = y.Banner,
				Year = y.Badge,
				Score = 0.0,
				Kind = y.Section,
				EpisodeHint = y.EpisodeHint,
				Overview = y.Desc,
				Cast = "",
				NativeId = y.Id,
				DetailUrl = "https://v.youku.com/v_show/id_" + y.Id + ".html"
			}).ToList();
	}

	public static List<Item> Clean(IEnumerable<Item> items)
	{
		HashSet<string> hashSet = new HashSet<string>();
		List<Item> list = new List<Item>();
		foreach (Item item in items)
		{
			if (!Recommendations.IsChildish(item.Title))
			{
				string normalizedTitle = item.NormalizedTitle;
				if (normalizedTitle.Length != 0 && hashSet.Add(normalizedTitle))
				{
					list.Add(item);
				}
			}
		}
		return list;
	}

	public static async Task<(List<(Source Source, List<Item> Items)> Sources, List<Source> Failed)> FetchAllAsync(Recommendations.Kind kind = Recommendations.Kind.Anime, int limitPerSource = 18, CancellationToken ct = default(CancellationToken))
	{
		string channel = Recommendations.KindName(kind);
		Task<List<Item>> tencentTask = Safe(() => TencentAsync(channel, ct));
		Task<List<Item>> iqiyiTask = Safe(() => IqiyiAsync(1, channel, ct));
		Task<List<YoukuRank.Show>> youkuTask = Safe(() => YoukuRank.RankListAsync(ct));
		Task<List<AnimePoster.Anime>> biliTask = Safe(() => AnimePoster.RankListAsync(1, ct));
		InlineArray4<Task> buffer = default;
		buffer[0] = tencentTask;
		buffer[1] = iqiyiTask;
		buffer[2] = youkuTask;
		buffer[3] = biliTask;
		await Task.WhenAll(buffer).ConfigureAwait(continueOnCapturedContext: false);
		List<Item> tencentItems = (from i in Clean(tencentTask.Result)
			where i.Category == channel
			select i).Take(limitPerSource).ToList();
		List<Item> iqiyiItems = (from i in Clean(iqiyiTask.Result)
			where i.Category == channel
			select i).Take(limitPerSource).ToList();
		List<(Source, List<Item>)> sources = new List<(Source, List<Item>)>();
		if (kind == Recommendations.Kind.Anime)
		{
			List<Item> bili = biliTask.Result.Take(limitPerSource).Select((AnimePoster.Anime a, int idx) => new Item
			{
				Source = Source.Bilibili,
				Title = a.Title,
				Cover = a.Cover,
				Year = a.Year,
				Score = a.Score,
				EpisodeHint = a.EpisodeHint,
				Overview = a.Overview,
				RankInSource = idx + 1,
				NativeId = a.SeasonId.ToString(),
				SourceId = a.SeasonId.ToString(),
				DetailUrl = $"https://www.bilibili.com/bangumi/play/ss{a.SeasonId}"
			}).ToList();
			List<Item> youku = youkuTask.Result.Where((YoukuRank.Show y) => y.InRank).Take(limitPerSource).Select((YoukuRank.Show y, int idx) => new Item
			{
				Source = Source.Youku,
				Title = y.Title,
				Cover = y.Cover,
				Year = "",
				Score = 0.0,
				EpisodeHint = y.EpisodeHint,
				Overview = y.Desc,
				RankInSource = idx + 1,
				NativeId = y.Id,
				SourceId = y.Id,
				Category = "动漫",
				DetailUrl = "https://v.youku.com/v_show/id_" + y.Id + ".html"
			})
				.ToList();
			sources.Add((Source.Bilibili, bili));
			sources.Add((Source.Tencent, tencentItems));
			sources.Add((Source.Iqiyi, iqiyiItems));
			sources.Add((Source.Youku, youku));
		}
		else
		{
			sources.Add((Source.Tencent, tencentItems));
			sources.Add((Source.Iqiyi, iqiyiItems));
		}
		return (Sources: sources, Failed: (from s in sources
			where s.Item2.Count == 0
			select s.Item1).ToList());
	}

	private static async Task<List<T>> Safe<T>(Func<Task<List<T>>> f)
	{
		try
		{
			return await f().ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Log.Warn("榜单抓取失败：" + ex3.Message);
			return new List<T>();
		}
	}

	public static List<Item> RoundRobin(IReadOnlyList<(Source Source, List<Item> Items)> sources, int limit)
	{
		List<Item> list = new List<Item>();
		HashSet<string> hashSet = new HashSet<string>();
		int num = ((sources.Count != 0) ? sources.Max(((Source Source, List<Item> Items) s) => s.Items.Count) : 0);
		for (int num2 = 0; num2 < num; num2++)
		{
			foreach (var source in sources)
			{
				List<Item> item = source.Items;
				if (num2 >= item.Count)
				{
					continue;
				}
				Item item2 = item[num2];
				if (hashSet.Add(item2.NormalizedTitle))
				{
					list.Add(item2);
					if (list.Count >= limit)
					{
						return list;
					}
				}
			}
		}
		return list;
	}

	public static string SourceLine(IReadOnlyList<(Source Source, List<Item> Items)> sources)
	{
		List<string> list = (from s in sources
			where s.Items.Count > 0
			select SourceName(s.Source)).ToList();
		return (list.Count == 0) ? "四家都没拿到数据" : string.Join(" · ", list);
	}

	private static string Https(string? s)
	{
		string text = s ?? "";
		return text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? ("https://" + text.Substring(7)) : text;
	}

	public static int EpisodeProgress(string? hint)
	{
		return ShareRules.EpisodeProgress(hint);
	}
}
