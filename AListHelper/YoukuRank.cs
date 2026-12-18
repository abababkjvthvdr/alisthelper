using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class YoukuRank
{
	public sealed class Show
	{
		public string Id { get; set; } = "";

		public string Title { get; set; } = "";

		public string Cover { get; set; } = "";

		public string Banner { get; set; } = "";

		public string EpisodeHint { get; set; } = "";

		public string Desc { get; set; } = "";

		public string Badge { get; set; } = "";

		public string Section { get; set; } = "";

		public string Category { get; set; } = "";

		public HashSet<string> AllSections { get; set; } = new HashSet<string>();

		public bool InRank { get; set; } = true;

		public string YearFromFeature { get; set; } = "";

		public string DirectedBy { get; set; } = "";

		public override string ToString()
		{
			return Title;
		}
	}

	public static async Task<string?> FetchHtmlAsync(CancellationToken ct = default(CancellationToken))
	{
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://www.youku.com/ku/webcomic");
			req.Headers.TryAddWithoutValidation("Accept-Language", "zh-CN,zh;q=0.9");
			using HttpResponseMessage resp = await ResourceSearch.Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!resp.IsSuccessStatusCode)
			{
				return null;
			}
			return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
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

	public static async Task<List<Show>> RankListAsync(CancellationToken ct = default(CancellationToken))
	{
		string html = await FetchHtmlAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		return (html == null) ? new List<Show>() : Parse(html);
	}

	public static JsonElement? InitialData(string? html, string endMarker = "</script>")
	{
		if (string.IsNullOrEmpty(html))
		{
			return null;
		}
		int num = html.IndexOf("window.__INITIAL_DATA__", StringComparison.Ordinal);
		if (num < 0)
		{
			return null;
		}
		string text = html.Substring(num + "window.__INITIAL_DATA__".Length);
		int num2 = text.IndexOf('{');
		if (num2 < 0)
		{
			return null;
		}
		int num3 = text.IndexOf(endMarker, num2, StringComparison.Ordinal);
		if (num3 < 0)
		{
			return null;
		}
		int num4 = num2;
		string text2 = text.Substring(num4, num3 - num4);
		int num5 = text2.LastIndexOf(';');
		if (num5 >= 0)
		{
			text2 = text2.Substring(0, num5);
		}
		text2 = text2.Replace("undefined", "null");
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(text2);
			return jsonDocument.RootElement.Clone();
		}
		catch
		{
			return null;
		}
	}

	public static List<Show> Parse(string html, IReadOnlySet<int>? playlistModules = null)
	{
		IReadOnlySet<int> allowed = playlistModules ?? new HashSet<int> { 0, 1 };
		JsonElement? jsonElement = InitialData(html);
		if (!jsonElement.HasValue || jsonElement.Value.ValueKind != JsonValueKind.Object)
		{
			return new List<Show>();
		}
		if (!jsonElement.Value.TryGetProperty("moduleList", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return new List<Show>();
		}
		List<string> list = new List<string>();
		Dictionary<string, Show> byKey = new Dictionary<string, Show>();
		int num = -1;
		foreach (JsonElement item in value.EnumerateArray())
		{
			num++;
			if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("components", out var value2) || value2.ValueKind != JsonValueKind.Array)
			{
				continue;
			}
			foreach (JsonElement item2 in value2.EnumerateArray())
			{
				if (item2.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string section = ((item2.TryGetProperty("title", out var value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "") : "");
				List<JsonElement> list2 = new List<JsonElement>();
				if (item2.TryGetProperty("itemList", out var value4) && value4.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item3 in value4.EnumerateArray())
					{
						if (item3.ValueKind == JsonValueKind.Object)
						{
							list2.Add(item3);
						}
						else
						{
							if (item3.ValueKind != JsonValueKind.Array)
							{
								continue;
							}
							foreach (JsonElement item4 in item3.EnumerateArray())
							{
								if (item4.ValueKind == JsonValueKind.Object)
								{
									list2.Add(item4);
								}
							}
						}
					}
				}
				foreach (JsonElement item5 in list2)
				{
					Show show = ParseShow(item5, section);
					if (show == null)
					{
						continue;
					}
					if (string.IsNullOrEmpty(show.Category))
					{
						show.Category = CategoryGuess(section);
					}
					show.AllSections.Add(num.ToString());
					show.InRank = show.InRank || num == 1;
					if (byKey.TryGetValue(show.Id, out Show value5))
					{
						value5.AllSections.UnionWith(show.AllSections);
						value5.InRank = value5.InRank || show.InRank;
						if (string.IsNullOrEmpty(value5.Cover))
						{
							value5.Cover = show.Cover;
						}
						if (string.IsNullOrEmpty(value5.EpisodeHint))
						{
							value5.EpisodeHint = show.EpisodeHint;
						}
						if (string.IsNullOrEmpty(value5.Desc))
						{
							value5.Desc = show.Desc;
						}
					}
					else
					{
						byKey[show.Id] = show;
						list.Add(show.Id);
					}
				}
			}
		}
		return (from k in list
			where byKey[k].AllSections.Any((string s) => allowed.Contains(int.TryParse(s, out var result) ? result : (-1)))
			select byKey[k]).ToList();
	}

	private static string CategoryGuess(string section)
	{
		if (section.Length == 0)
		{
			return "";
		}
		return "动漫";
	}

	private static Show? ParseShow(JsonElement d, string section)
	{
		string text = S("title").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		string text2 = S("img");
		if (text2.Length == 0)
		{
			return null;
		}
		if (S("action_type") != "JUMP_TO_SHOW")
		{
			return null;
		}
		string text3 = S("action_value");
		string badge;
		if (d.TryGetProperty("mark", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			badge = ((value.TryGetProperty("text", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : "");
		}
		else
		{
			badge = "";
		}
		return new Show
		{
			Id = ((text3.Length == 0) ? text : text3),
			Title = text,
			Cover = Https(text2),
			Banner = Https(S("hImg")),
			EpisodeHint = S("lbTexts"),
			Desc = S("desc"),
			Badge = badge,
			Section = section
		};
		string S(string name)
		{
			JsonElement value3;
			return (d.TryGetProperty(name, out value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "") : "";
		}
	}

	public static async Task<List<Show>> SearchAsync(string keyword, CancellationToken ct = default(CancellationToken))
	{
		string kw = (keyword ?? "").Trim();
		if (kw.Length == 0)
		{
			return new List<Show>();
		}
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://so.youku.com/search/q_" + Uri.EscapeDataString(kw));
			using HttpResponseMessage resp = await ResourceSearch.Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!resp.IsSuccessStatusCode)
			{
				return new List<Show>();
			}
			return ParseSearch(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch
		{
			return new List<Show>();
		}
	}

	public static List<Show> ParseSearch(string html)
	{
		List<Show> outList = new List<Show>();
		int num = html.IndexOf("window.__INITIAL_DATA__", StringComparison.Ordinal);
		if (num < 0)
		{
			return outList;
		}
		int num2 = html.IndexOf('{', num);
		if (num2 < 0)
		{
			return outList;
		}
		int num3 = html.IndexOf(";window.__", num2, StringComparison.Ordinal);
		if (num3 < 0)
		{
			num3 = html.IndexOf("</script>", num2, StringComparison.Ordinal);
		}
		if (num3 < 0)
		{
			return outList;
		}
		int num4 = num2;
		string json = html.Substring(num4, num3 - num4).Replace("undefined", "null").Trim();
		JsonElement jsonElement;
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			jsonElement = jsonDocument.RootElement.Clone();
		}
		catch
		{
			return outList;
		}
		if (jsonElement.ValueKind != JsonValueKind.Object || !jsonElement.TryGetProperty("data", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return outList;
		}
		HashSet<string> seen = new HashSet<string>();
		if (value.TryGetProperty("nodes", out var value2))
		{
			Walk(value2);
		}
		return outList;
		void Walk(JsonElement node)
		{
			if (node.ValueKind == JsonValueKind.Object)
			{
				if (node.TryGetProperty("showId", out var value3) && value3.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(value3.GetString()) && node.TryGetProperty("action", out var value4) && value4.ValueKind == JsonValueKind.Object && value4.TryGetProperty("report", out var value5) && value5.ValueKind == JsonValueKind.Object && value5.TryGetProperty("trackInfo", out var value6) && value6.ValueKind == JsonValueKind.Object && value6.TryGetProperty("object_title", out var value7) && value7.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(value7.GetString()) && seen.Add(value3.GetString()))
				{
					string text = ((node.TryGetProperty("featureDTO", out var value8) && value8.ValueKind == JsonValueKind.Object && value8.TryGetProperty("text", out var value9) && value9.ValueKind == JsonValueKind.String) ? (value9.GetString() ?? "") : "");
					string[] array = text.Split(" · ");
					string text2 = ((node.TryGetProperty("info", out var value10) && value10.ValueKind == JsonValueKind.String) ? (value10.GetString() ?? "") : "");
					int num5 = (node.TryGetProperty("episodeTotal", out var value11) ? ((value11.ValueKind != JsonValueKind.Number) ? ((value11.ValueKind == JsonValueKind.String && int.TryParse(value11.GetString(), out var result)) ? result : 0) : (value11.TryGetInt32(out var value12) ? value12 : 0)) : 0);
					string text3 = ((value6.TryGetProperty("recommend_title", out var value13) && value13.ValueKind == JsonValueKind.String) ? (value13.GetString() ?? "") : "");
					outList.Add(new Show
					{
						Id = value3.GetString(),
						Title = value7.GetString(),
						Cover = Https((node.TryGetProperty("thumbUrl", out var value14) && value14.ValueKind == JsonValueKind.String) ? value14.GetString() : ""),
						Banner = "",
						EpisodeHint = ((num5 > 0) ? $"{num5} 集" : ""),
						Desc = text2.Replace("简介：", ""),
						Badge = ((array.Length > 1) ? array[1].Substring(0, Math.Min(4, array[1].Length)) : ""),
						Section = ((array.Length != 0) ? array[0] : ""),
						Category = ((array.Length != 0) ? array[0] : ""),
						YearFromFeature = ((array.Length > 1) ? array[1].Substring(0, Math.Min(4, array[1].Length)) : ""),
						DirectedBy = (text3.StartsWith("导演", StringComparison.Ordinal) ? text3.Substring(2).Trim() : "")
					});
				}
				{
					foreach (JsonProperty item in node.EnumerateObject())
					{
						Walk(item.Value);
					}
					return;
				}
			}
			if (node.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item2 in node.EnumerateArray())
				{
					Walk(item2);
				}
			}
		}
	}

	private static string Https(string? s)
	{
		string text = s ?? "";
		return text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? ("https://" + text.Substring(7)) : text;
	}

	public static int Progress(string? hint)
	{
		return ShareRules.EpisodeProgress(hint);
	}

	public static bool IsJapaneseAnime(string? section)
	{
		return !string.IsNullOrEmpty(section) && Regex.IsMatch(section, "日漫|新番");
	}
}
