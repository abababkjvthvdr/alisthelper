using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class Bark
{
	public const string DefaultGroup = "资源中心";

	private static HttpClient Http { get; } = new HttpClient(new HttpClientHandler
	{
		AutomaticDecompression = DecompressionMethods.All
	})
	{
		Timeout = TimeSpan.FromSeconds(15L)
	};

	public static bool IsConfigured => KeyUrls().Count > 0;

	public static List<string> KeyUrls()
	{
		string[] array = AppServices.Settings.BarkKeys ?? Array.Empty<string>();
		List<string> list = new List<string>();
		string[] array2 = array;
		foreach (string text in array2)
		{
			string text2 = (text ?? "").Trim();
			if (text2.Length != 0)
			{
				if (text2.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text2.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(text2.TrimEnd('/'));
				}
				else
				{
					list.Add("https://api.day.app/" + text2.Trim('/'));
				}
			}
		}
		return list;
	}

	public static async Task<int> SendAsync(string title, string body, string group = "资源中心", CancellationToken ct = default(CancellationToken))
	{
		List<string> urls = KeyUrls();
		if (urls.Count == 0)
		{
			Log.Write("推送跳过（没配置 Bark Key）：" + title);
			return 0;
		}
		string t = (title ?? "").Trim();
		string b = (body ?? "").Trim();
		if (t.Length == 0 || b.Length == 0)
		{
			Log.Write("推送跳过（内容为空）：title=" + t + " body=" + b);
			return 0;
		}
		Log.Write("推送 " + t + " | " + b.Replace("\n", " / "));
		int okCount = 0;
		string payload = JsonSerializer.Serialize(new Dictionary<string, string>
		{
			["title"] = t,
			["body"] = b,
			["group"] = (string.IsNullOrWhiteSpace(group) ? "资源中心" : group)
		});
		foreach (string baseUrl in urls)
		{
			string url = string.Concat(str1: new ReadOnlySpan<char>(baseUrl.Contains('?') ? '&' : '?'), str0: baseUrl, str2: "group=", str3: Uri.EscapeDataString(string.IsNullOrWhiteSpace(group) ? "资源中心" : group));
			try
			{
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url);
				req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
				using HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
				string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				if (resp.IsSuccessStatusCode)
				{
					okCount++;
				}
				Log.Write($"推送结果 {(int)resp.StatusCode} {Truncate(text, 120)}");
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex2)
			{
				Log.Warn("推送失败：" + ex2.Message);
			}
		}
		return okCount;
	}

	public static async Task<(bool Ok, string Message)> SendTestAsync(string? keyOrUrl = null, CancellationToken ct = default(CancellationToken))
	{
		List<string> urls = (string.IsNullOrWhiteSpace(keyOrUrl) ? KeyUrls() : (from u in KeyUrls()
			where u == keyOrUrl
			select u).ToList());
		string raw = (keyOrUrl ?? "").Trim();
		if (urls.Count == 0 && raw.Length > 0)
		{
			urls.Add(raw.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? raw.TrimEnd('/') : ("https://api.day.app/" + raw.Trim('/')));
		}
		if (urls.Count == 0)
		{
			return (Ok: false, Message: "还没填 Bark Key");
		}
		int failed = 0;
		string lastMessage = "";
		foreach (string baseUrl in urls)
		{
			try
			{
				using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, baseUrl);
				req.Content = new StringContent(JsonSerializer.Serialize(new Dictionary<string, string>
				{
					["title"] = "AListHelper 测试推送",
					["body"] = "能看到这条，追更/巡检推送就没问题。",
					["group"] = "资源中心"
				}), Encoding.UTF8, "application/json");
				using HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
				int code = (int)resp.StatusCode;
				string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				Log.Write($"Bark 测试 {code} {Truncate(text, 160)}");
				if (code != 200)
				{
					failed++;
					lastMessage = $"服务返回 {code}：{Truncate(text, 80)}";
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex2)
			{
				failed++;
				lastMessage = "网络不通：" + ex2.Message;
			}
		}
		return (failed == 0) ? (Ok: true, Message: "测试推送已发出，请在手机上确认") : (Ok: false, Message: lastMessage);
	}

	private static string Truncate(string? s, int n)
	{
		string text = s ?? "";
		return (text.Length <= n) ? text : (text.Substring(0, n) + "…");
	}
}
