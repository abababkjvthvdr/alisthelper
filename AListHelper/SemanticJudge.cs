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

public static class SemanticJudge
{
	public sealed class FileItem
	{
		public string Name { get; set; } = "";

		public int SizeMB { get; set; }

		public bool IsVideo { get; set; } = true;

		public FileItem()
		{
		}

		public FileItem(string name, int sizeMB, bool isVideo = true)
		{
			Name = name;
			SizeMB = sizeMB;
			IsVideo = isVideo;
		}
	}

	public enum VerdictKind
	{
		Target,
		Extra,
		OtherWork,
		Duplicate,
		Unclear
	}

	public sealed class Verdict
	{
		public string Name { get; set; } = "";

		public VerdictKind Kind { get; set; } = VerdictKind.Unclear;

		public int? Episode { get; set; }

		public string Reason { get; set; } = "";

		public string KindText => Kind switch
		{
			VerdictKind.Target => "target", 
			VerdictKind.Extra => "extra", 
			VerdictKind.OtherWork => "otherWork", 
			VerdictKind.Duplicate => "duplicate", 
			_ => "unclear", 
		};
	}

	public sealed class Config
	{
		public string BaseURL { get; set; } = "";

		public string Model { get; set; } = "";

		public string ApiKey { get; set; } = "";

		public bool Enabled { get; set; }

		public static Config? Load()
		{
			AppSettings settings = AppServices.Settings;
			if (!settings.AiEnabled)
			{
				return null;
			}
			string text = (settings.AiBaseUrl ?? "").Trim();
			string text2 = (settings.AiModel ?? "").Trim();
			if (text.Length == 0 || text2.Length == 0)
			{
				return null;
			}
			return new Config
			{
				BaseURL = text,
				Model = text2,
				ApiKey = NormalizeApiKey(settings.AiKey),
				Enabled = true
			};
		}

		public static void Save(Config c)
		{
			AppSettings settings = AppServices.Settings;
			settings.AiEnabled = c.Enabled;
			settings.AiBaseUrl = c.BaseURL;
			settings.AiModel = c.Model;
			settings.AiKey = NormalizeApiKey(c.ApiKey);
			AppServices.SaveSettings();
		}
	}

	private static int _consecutiveFailures;

	private static DateTime? _cooldownUntil;

	public static string? LastChatFailure { get; private set; }

	public static string? LastModelsFailure { get; private set; }

	public static bool IsCoolingDown => _cooldownUntil.HasValue && DateTime.Now < _cooldownUntil.Value;

	private static HttpClient Http { get; } = new HttpClient(new HttpClientHandler
	{
		AutomaticDecompression = DecompressionMethods.All
	})
	{
		Timeout = TimeSpan.FromSeconds(25L)
	};

	public static string NormalizeApiKey(string? raw)
	{
		IEnumerable<string> source = from l in (raw ?? "").Split('\n', '\r')
			select l.Trim() into l
			where l.Length > 0
			select l;
		return source.FirstOrDefault() ?? "";
	}

	private static void NoteFailure()
	{
		_consecutiveFailures++;
		if (_consecutiveFailures >= 2)
		{
			_cooldownUntil = DateTime.Now.AddMinutes(10.0);
			Log.Warn("AI 判定连续失败，冷却 10 分钟");
		}
	}

	private static void NoteSuccess()
	{
		_consecutiveFailures = 0;
		_cooldownUntil = null;
	}

	private static string ModelsUrl(string baseUrl)
	{
		string text = (baseUrl ?? "").Trim().TrimEnd('/');
		if (text.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		if (text.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
		{
			return text + "/models";
		}
		return text + "/v1/models";
	}

	public static async Task<List<string>?> ListModelsAsync(string baseUrl, string apiKey, CancellationToken ct = default(CancellationToken))
	{
		LastModelsFailure = null;
		string b = (baseUrl ?? "").Trim();
		if (b.Length == 0)
		{
			LastModelsFailure = "接口地址格式不正确。";
			return null;
		}
		string url = ModelsUrl(b);
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri _))
		{
			LastModelsFailure = "接口地址格式不正确。";
			return null;
		}
		string key = NormalizeApiKey(apiKey);
		for (int attempt = 0; attempt < 3; attempt++)
		{
			ct.ThrowIfCancellationRequested();
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url);
			req.Headers.TryAddWithoutValidation("Accept", "application/json");
			if (key.Length > 0)
			{
				req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
			}
			try
			{
				using HttpResponseMessage resp = await Http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
				int code = (int)resp.StatusCode;
				string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				if (code != 200)
				{
					string preview = ((body.Length > 180) ? body.Substring(0, 180) : body);
					LastModelsFailure = ((code == 401 || code == 403) ? $"API 密钥鉴权失败 (HTTP {code})。请更新密钥后重试。" : $"API 返回 HTTP {code}：{preview}");
					if (code >= 400 && code < 500 && code != 429)
					{
						return null;
					}
					if (attempt < 2)
					{
						await Task.Delay(800, ct).ConfigureAwait(continueOnCapturedContext: false);
					}
					continue;
				}
				JsonDocument doc;
				try
				{
					doc = JsonDocument.Parse(body);
				}
				catch
				{
					LastModelsFailure = "接口已响应，但返回的不是 JSON。";
					return null;
				}
				using (doc)
				{
					if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
					{
						LastModelsFailure = "接口已响应，但 JSON 中没有 data 模型列表。";
						return null;
					}
					List<string> models = (from x in data.EnumerateArray()
						select (x.ValueKind == JsonValueKind.Object && x.TryGetProperty("id", out var value)) ? (value.GetString() ?? "") : "" into x
						select x.Trim() into x
						where x.Length > 0
						select x).Distinct().OrderBy((string x) => x, StringComparer.Ordinal).ToList();
					if (models.Count == 0)
					{
						LastModelsFailure = "接口返回了空模型列表。";
						return null;
					}
					LastModelsFailure = null;
					return models;
				}
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex2)
			{
				LastModelsFailure = "网络/TLS 错误：" + ex2.Message;
				if (attempt < 2)
				{
					await Task.Delay(800, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
				goto end_IL_00e6;
			}
			end_IL_00e6:;
		}
		return null;
	}

	public static async Task<(bool Ok, string Message)> VerifyAsync(Config? cfg = null, CancellationToken ct = default(CancellationToken))
	{
		if (cfg == null)
		{
			cfg = Config.Load();
		}
		if (cfg == null)
		{
			return (Ok: false, Message: "AI 判定没开启，或接口地址 / 模型名没填完整");
		}
		string reply = await ChatAsync(cfg, "你是测试助手，只回 JSON。", "请只回复 {\"ok\":true} 这几个字符。", 30, bypassCooldown: true, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (reply == null)
		{
			return (Ok: false, Message: LastChatFailure ?? "调用失败");
		}
		return (Ok: true, Message: "调用成功：" + ((reply.Length > 120) ? (reply.Substring(0, 120) + "…") : reply));
	}

	public static async Task<List<Verdict>?> ClassifyAsync(string showName, string year, string kind, string outerTitle, IReadOnlyList<FileItem> files, int timeoutSeconds = 30, bool bypassCooldown = false, CancellationToken ct = default(CancellationToken))
	{
		if (!bypassCooldown && IsCoolingDown)
		{
			LastChatFailure = "AI 判定处于冷却中（之前连续失败过）。点「测试」会忽略冷却直接请求。";
			return null;
		}
		Config cfg = Config.Load();
		if (cfg == null)
		{
			return null;
		}
		if (files.Count == 0)
		{
			return new List<Verdict>();
		}
		List<Verdict> all = new List<Verdict>();
		foreach (List<FileItem> batch in files.Chunk(80))
		{
			ct.ThrowIfCancellationRequested();
			string content = await ClassifyBatchAsync(cfg, showName, year, kind, outerTitle, batch, timeoutSeconds, ct).ConfigureAwait(continueOnCapturedContext: false);
			List<Verdict> verdicts = ((content == null) ? null : ParseVerdicts(content));
			if (verdicts == null)
			{
				NoteFailure();
				return null;
			}
			all.AddRange(verdicts);
		}
		NoteSuccess();
		return all;
	}

	private static async Task<string?> ClassifyBatchAsync(Config cfg, string showName, string year, string kind, string outerTitle, IReadOnlyList<FileItem> files, int timeoutSeconds, CancellationToken ct)
	{
		string listed = string.Join("\n", files.Select((FileItem f, int i) => $"{i + 1}. {f.Name}  [{f.SizeMB}MB{(f.IsVideo ? " 视频" : "")}]"));
		string user = $"目标作品：《{showName}》  年份：{(string.IsNullOrEmpty(year) ? "未知" : year)}  类型：{((kind == "movie") ? "电影" : "剧集")}\n资源站外层标题：「{outerTitle}」\n\n分享里的真实文件（本批 {files.Count} 个）：\n{listed}\n\n必须覆盖上面列出的每一个文件。输出 JSON：\n{"{\"files\":[{\"name\":\"原文件名\",\"kind\":\"target|extra|otherWork|duplicate|unclear\",\"episode\":集号或null,\"reason\":\"一句话理由\"}]}"}";
		return await ChatAsync(cfg, "你是影视资源整理助手。你的唯一任务：判断分享里每个文件属于哪一类。\n你只输出 JSON，不输出任何解释文字。\n\n判定类别（kind 只能取这五个值之一）：\n- \"target\"    ：这就是目标剧/电影的正片内容（某一集，或整部电影）\n- \"extra\"     ：花絮、预告、NCOP/NCED、字幕文件、封面图、说明文件、种子等\n- \"otherWork\" ：别的作品、同名不同年、衍生剧、真人短剧、合集夹带内容\n- \"duplicate\" ：和另一个文件是同一集的重复版本\n- \"unclear\"   ：无法从名称和结构确认\n\n硬规则：\n1. 同名不同年一定是 otherWork。\n2. 同名 IP 的剧场版/特别篇/衍生作品一定是 otherWork，除非目标本身就是它。\n3. 一整套短剧/微短剧不是电影；几十个 6~30MB 小段是 otherWork。\n4. 文件名可能被伪装；要综合外层标题、目标年份、集号范围和整批文件结构。\n5. 纯数字文件名没有独立证据。只有外层标题明确目标、整个批次集号没有超界且命名结构一致时，才可判 target；拿不准必须判 unclear。\n6. 不要把含有目标两字、但明显是另一部更长标题的作品当 target，例如《修仙逆袭记》不是《仙逆》。", user, timeoutSeconds, bypassCooldown: false, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	private static async Task<string?> ChatAsync(Config cfg, string system, string user, int timeoutSeconds, bool bypassCooldown, CancellationToken ct)
	{
		string b = (cfg.BaseURL ?? "").Trim().TrimEnd('/');
		string url;
		if (b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
		{
			url = b;
		}
		else
		{
			url = ((!b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) ? (b + "/v1/chat/completions") : (b + "/chat/completions"));
		}
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri _))
		{
			LastChatFailure = "接口地址格式不正确";
			return null;
		}
		string payload = JsonSerializer.Serialize(new
		{
			model = cfg.Model,
			temperature = 0,
			messages = new object[2]
			{
				new
				{
					role = "system",
					content = system
				},
				new
				{
					role = "user",
					content = user
				}
			}
		});
		using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(5, timeoutSeconds)));
		for (int attempt = 0; attempt < 2; attempt++)
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, url);
			req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
			req.Headers.TryAddWithoutValidation("Accept", "application/json");
			if (!string.IsNullOrEmpty(cfg.ApiKey))
			{
				req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + cfg.ApiKey);
			}
			try
			{
				using HttpResponseMessage resp = await Http.SendAsync(req, cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				int code = (int)resp.StatusCode;
				string body = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(continueOnCapturedContext: false);
				if (code == 200)
				{
					try
					{
						JsonElement choices;
						JsonElement c2;
						JsonElement d2;
						JsonElement c3;
						using (JsonDocument doc = JsonDocument.Parse(body))
						{
							JsonElement root = doc.RootElement;
							if (root.TryGetProperty("choices", out choices) && choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() > 0)
							{
								if (choices[0].GetProperty("message").TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
								{
									LastChatFailure = null;
									return content.GetString();
								}
								content = default;
							}
							if (root.TryGetProperty("content", out c2) && c2.ValueKind == JsonValueKind.String)
							{
								return c2.GetString();
							}
							if (root.TryGetProperty("data", out d2) && d2.ValueKind == JsonValueKind.Object && d2.TryGetProperty("content", out c3) && c3.ValueKind == JsonValueKind.String)
							{
								return c3.GetString();
							}
						}
						choices = default;
						c2 = default;
						d2 = default;
						c3 = default;
					}
					catch
					{
					}
				}
				string preview = ((body.Length > 160) ? body.Substring(0, 160) : body);
				Log.Warn($"AI 判定第 {attempt + 1} 次 HTTP {code}：{preview}");
				if (code >= 400 && code < 500 && code != 429)
				{
					LastChatFailure = ((code == 401 || code == 403) ? $"密钥无效（HTTP {code}）。请重新复制 API Key，注意区分数字 0 和字母 O。" : $"服务返回 HTTP {code}：{preview}");
					return null;
				}
				LastChatFailure = $"服务返回 HTTP {code}：{preview}";
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex2)
			{
				LastChatFailure = "网络/TLS 错误：" + ex2.Message;
				Log.Warn($"AI 判定第 {attempt + 1} 次连接失败：{ex2.Message}");
			}
			if (attempt < 1)
			{
				await Task.Delay(1200, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		_ = bypassCooldown;
		return null;
	}

	public static List<Verdict>? ParseVerdicts(string text)
	{
		string text2 = text ?? "";
		int num = text2.IndexOf("```json", StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			text2 = text2.Substring(num + 7);
		}
		int num2 = text2.IndexOf("```", StringComparison.Ordinal);
		if (num2 >= 0)
		{
			text2 = text2.Substring(0, num2);
		}
		int num3 = text2.IndexOf('{');
		int num4 = text2.LastIndexOf('}');
		if (num3 < 0 || num4 <= num3)
		{
			return null;
		}
		string text3 = text2;
		int num5 = num3;
		text2 = text3.Substring(num5, num4 + 1 - num5);
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(text2);
			if (!jsonDocument.RootElement.TryGetProperty("files", out var value) || value.ValueKind != JsonValueKind.Array)
			{
				return null;
			}
			List<Verdict> list = new List<Verdict>();
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind != JsonValueKind.Object)
				{
					continue;
				}
				string text4 = ((item.TryGetProperty("name", out var value2) && value2.ValueKind == JsonValueKind.String) ? (value2.GetString() ?? "") : "");
				string raw = ((item.TryGetProperty("kind", out var value3) && value3.ValueKind == JsonValueKind.String) ? (value3.GetString() ?? "") : "");
				if (text4.Length == 0 || !TryParseKind(raw, out var kind))
				{
					continue;
				}
				int? episode = null;
				if (item.TryGetProperty("episode", out var value4))
				{
					int result;
					if (value4.ValueKind == JsonValueKind.Number && value4.TryGetInt32(out var value5))
					{
						episode = value5;
					}
					else if (value4.ValueKind == JsonValueKind.String && int.TryParse(value4.GetString(), out result))
					{
						episode = result;
					}
				}
				string reason = ((item.TryGetProperty("reason", out var value6) && value6.ValueKind == JsonValueKind.String) ? (value6.GetString() ?? "") : "");
				list.Add(new Verdict
				{
					Name = text4,
					Kind = kind,
					Episode = episode,
					Reason = reason
				});
			}
			return list;
		}
		catch
		{
			return null;
		}
	}

	private static bool TryParseKind(string raw, out VerdictKind kind)
	{
		switch (raw)
		{
		case "target":
			kind = VerdictKind.Target;
			return true;
		case "extra":
			kind = VerdictKind.Extra;
			return true;
		case "otherWork":
			kind = VerdictKind.OtherWork;
			return true;
		case "duplicate":
			kind = VerdictKind.Duplicate;
			return true;
		case "unclear":
			kind = VerdictKind.Unclear;
			return true;
		default:
			kind = VerdictKind.Unclear;
			return false;
		}
	}
}
