using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class QuarkClient
{
	private readonly string _cookie;

	private readonly HttpClient _http;

	private static readonly Regex ShareRe = new Regex("(?:https?://)?(?:[a-z0-9-]+\\.)*(?:pan\\.|drive\\.|www\\.)?quark\\.cn/s/([A-Za-z0-9_\\-]{6,})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex AnySharePathRe = new Regex("/s/([A-Za-z0-9_\\-]{6,})", RegexOptions.Compiled);

	private static readonly Regex BareIdRe = new Regex("^\\s*([A-Za-z0-9_\\-]{6,64})\\s*$", RegexOptions.Compiled);

	private static readonly Regex PasscodeRe = new Regex("(?:pwd|passcode|提取码|密码)\\s*[=:：]?\\s*([0-9a-zA-Z]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public string Cookie => _cookie;

	public bool HasCookie => !string.IsNullOrWhiteSpace(_cookie);

	public QuarkClient(string cookie)
		: this(cookie, Quark.SharedHttp)
	{
	}

	public QuarkClient(string cookie, HttpClient? http)
	{
		string text = (cookie ?? "").Trim();
		if (text.Length > 2 && text.StartsWith("\"") && text.EndsWith("\""))
		{
			string text2 = text;
			text = text2.Substring(1, text2.Length - 1 - 1).Trim();
		}
		_cookie = text;
		_http = http ?? Quark.SharedHttp;
	}

	private static HttpRequestMessage NewRequest(HttpMethod method, string url)
	{
		HttpRequestMessage httpRequestMessage = new HttpRequestMessage(method, url);
		httpRequestMessage.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124 Safari/537.36");
		httpRequestMessage.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
		httpRequestMessage.Headers.TryAddWithoutValidation("Origin", "https://pan.quark.cn");
		httpRequestMessage.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
		return httpRequestMessage;
	}

	private static string Escape(string? v)
	{
		return Uri.EscapeDataString(v ?? "");
	}

	private async Task<JsonElement?> GetData(string path, IEnumerable<(string K, string V)>? parameters, CancellationToken ct)
	{
		StringBuilder sb = new StringBuilder("https://drive-pc.quark.cn").Append(path).Append('?').Append("pr=ucpro&fr=pc&uc_param_str=");
		if (parameters != null)
		{
			foreach (var (k, v) in parameters)
			{
				sb.Append('&').Append(Escape(k)).Append('=')
					.Append(Escape(v));
			}
		}
		using HttpRequestMessage req = NewRequest(HttpMethod.Get, sb.ToString());
		req.Headers.TryAddWithoutValidation("Cookie", _cookie);
		return await Send(req, path, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	private async Task<JsonElement?> GetRaw(string pathWithQuery, string genericPrefix, CancellationToken ct)
	{
		using HttpRequestMessage req = NewRequest(HttpMethod.Get, "https://drive-pc.quark.cn" + pathWithQuery);
		req.Headers.TryAddWithoutValidation("Cookie", _cookie);
		return await Send(req, genericPrefix, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	private async Task<JsonElement?> PostData(string path, object body, CancellationToken ct)
	{
		using HttpRequestMessage req = NewRequest(HttpMethod.Post, "https://drive-pc.quark.cn" + path + "?pr=ucpro&fr=pc&uc_param_str=");
		req.Headers.TryAddWithoutValidation("Cookie", _cookie);
		req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
		return await Send(req, path, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	private async Task<JsonElement?> Send(HttpRequestMessage req, string path, CancellationToken ct)
	{
		HttpResponseMessage resp;
		string text;
		try
		{
			resp = await _http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			throw new QuarkException(-2, "夸克请求失败（网络不通）：" + ex3.Message, path);
		}
		int status = (int)resp.StatusCode;
		resp.Dispose();
		JsonElement root;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
			root = doc.RootElement.Clone();
		}
		catch
		{
			if (status == 401 || status == 403)
			{
				throw new QuarkAuthException("夸克 Cookie 已失效，请重新扫码登录", path);
			}
			throw new QuarkException(-1, $"夸克接口返回异常（HTTP {status}）：{Truncate(text, 120)}", path);
		}
		int code = ((root.TryGetProperty("code", out var cEl) && cEl.TryGetInt32(out var ci)) ? ci : (-1));
		string message;
		if (root.TryGetProperty("message", out var mEl) && mEl.ValueKind == JsonValueKind.String)
		{
			message = mEl.GetString() ?? "";
		}
		else
		{
			message = ((root.TryGetProperty("msg", out var mEl2) && mEl2.ValueKind == JsonValueKind.String) ? (mEl2.GetString() ?? "") : "");
		}
		JsonElement data;
		if (code == 0)
		{
			return root.TryGetProperty("data", out data) ? new JsonElement?(data) : ((JsonElement?)null);
		}
		if (code == 31001 || status == 401 || Regex.IsMatch(message, "require login|未登录|登录|登陆|relogin", RegexOptions.IgnoreCase))
		{
			throw new QuarkAuthException("夸克 Cookie 已失效：" + message, path);
		}
		throw new QuarkException(code, string.IsNullOrEmpty(message) ? $"夸克接口失败（code={code}）" : message, path);
	}

	public async Task<List<QuarkItem>> ListItemsAsync(string directoryId, int page = 1, int size = 50, CancellationToken ct = default(CancellationToken))
	{
		return ParseItems(await GetData("/1/clouddrive/file/sort", new (string, string)[5]
		{
			("pdir_fid", string.IsNullOrEmpty(directoryId) ? "0" : directoryId),
			("_page", page.ToString()),
			("_size", size.ToString()),
			("_fetch_total", "1"),
			("_sort", "file_type:asc,updated_at:desc")
		}, ct).ConfigureAwait(continueOnCapturedContext: false));
	}

	public async Task<List<QuarkItem>> ListAllItemsAsync(string directoryId, int pageSize = 100, CancellationToken ct = default(CancellationToken))
	{
		List<QuarkItem> all = new List<QuarkItem>();
		for (int page = 1; page <= 10; page++)
		{
			List<QuarkItem> batch = await ListItemsAsync(directoryId, page, pageSize, ct).ConfigureAwait(continueOnCapturedContext: false);
			all.AddRange(batch);
			if (batch.Count < pageSize)
			{
				break;
			}
		}
		return all;
	}

	public async Task<QuarkItem> FileInfoAsync(string fid, CancellationToken ct = default(CancellationToken))
	{
		JsonElement? data = await GetData("/1/clouddrive/file/info", new (string, string)[1] { ("fid", fid) }, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!data.HasValue || data.Value.ValueKind != JsonValueKind.Object)
		{
			return new QuarkItem();
		}
		JsonElement rec = data.Value;
		JsonElement d;
		return new QuarkItem
		{
			Fid = Str(rec, "fid"),
			Name = Str(rec, "file_name"),
			IsDir = (rec.TryGetProperty("dir", out d) && d.ValueKind == JsonValueKind.True),
			Size = Long(rec, "size"),
			PdirFid = Str(rec, "pdir_fid")
		};
	}

	public async Task<(long Total, long Used)?> SpaceAsync(CancellationToken ct = default(CancellationToken))
	{
		JsonElement? data = await GetData("/1/clouddrive/member", Array.Empty<(string, string)>(), ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!data.HasValue || data.Value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		long total = Long(data.Value, "total_capacity");
		long used = Long(data.Value, "use_capacity");
		return (total > 0) ? new (long, long)?((total, used)) : (((long, long)?)null);
	}

	public async Task<string> CreateFolderAsync(string name, string parentId, CancellationToken ct = default(CancellationToken))
	{
		JsonElement? data = await PostData("/1/clouddrive/file", new
		{
			pdir_fid = (string.IsNullOrEmpty(parentId) ? "0" : parentId),
			file_name = name,
			dir_path = "",
			dir_init_lock = false
		}, ct).ConfigureAwait(continueOnCapturedContext: false);
		string fid = (data.HasValue ? Str(data.Value, "fid") : "");
		if (string.IsNullOrEmpty(fid))
		{
			throw new QuarkException(-1, "夸克没有返回目录 ID");
		}
		return fid;
	}

	public async Task<(string Id, bool Created)> FindOrCreateFolderAsync(string name, string parentId, CancellationToken ct = default(CancellationToken))
	{
		QuarkItem hit = (await ListAllItemsAsync(parentId, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((QuarkItem x) => x.IsDir && x.Name == name);
		if (hit != null && !string.IsNullOrEmpty(hit.Fid))
		{
			return (Id: hit.Fid, Created: false);
		}
		return (Id: await CreateFolderAsync(name, parentId, ct).ConfigureAwait(continueOnCapturedContext: false), Created: true);
	}

	public async Task RenameAsync(string fid, string newName, CancellationToken ct = default(CancellationToken))
	{
		await PostData("/1/clouddrive/file/rename", new
		{
			fid = fid,
			file_name = newName
		}, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task MoveAsync(IEnumerable<string> fids, string toDirectoryId, CancellationToken ct = default(CancellationToken))
	{
		List<string> list = (fids ?? Enumerable.Empty<string>()).Where((string x) => !string.IsNullOrEmpty(x)).ToList();
		if (list.Count != 0)
		{
			await PollIfTaskAsync(await PostData("/1/clouddrive/file/move", new
			{
				filelist = list,
				to_pdir_fid = (string.IsNullOrEmpty(toDirectoryId) ? "0" : toDirectoryId),
				exclude_fids = Array.Empty<string>(),
				action_type = 1
			}, ct).ConfigureAwait(continueOnCapturedContext: false), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	public async Task DeleteAsync(IEnumerable<string> fids, CancellationToken ct = default(CancellationToken))
	{
		List<string> list = (fids ?? Enumerable.Empty<string>()).Where((string x) => !string.IsNullOrEmpty(x)).ToList();
		if (list.Count != 0)
		{
			await PollIfTaskAsync(await PostData("/1/clouddrive/file/delete", new
			{
				action_type = 2,
				filelist = list,
				exclude_fids = Array.Empty<string>()
			}, ct).ConfigureAwait(continueOnCapturedContext: false), ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	public async Task<string> ShareTokenAsync(string pwdId, string passcode, CancellationToken ct = default(CancellationToken))
	{
		JsonElement? data = await PostData("/1/clouddrive/share/sharepage/token", new
		{
			pwd_id = pwdId,
			passcode = (passcode ?? "")
		}, ct).ConfigureAwait(continueOnCapturedContext: false);
		string stoken = (data.HasValue ? Str(data.Value, "stoken") : "");
		if (string.IsNullOrEmpty(stoken))
		{
			throw new QuarkException(-1, "夸克没有返回分享 stoken（分享可能已失效）");
		}
		return stoken;
	}

	public async Task<List<QuarkItem>> ShareDetailAsync(string pwdId, string stoken, string pdirFid = "0", int maxPages = 12, CancellationToken ct = default(CancellationToken))
	{
		List<QuarkItem> all = new List<QuarkItem>();
		for (int page = 1; page <= maxPages; page++)
		{
			string query = string.Join("&", new (string, string)[12]
			{
				("pr", "ucpro"),
				("fr", "pc"),
				("pwd_id", pwdId),
				("stoken", stoken),
				("pdir_fid", pdirFid),
				("force", "0"),
				("_page", page.ToString()),
				("_size", "50"),
				("_fetch_banner", "0"),
				("_fetch_share", "0"),
				("_fetch_total", "1"),
				("_sort", "file_type:asc,updated_at:desc")
			}.Select(((string K, string V) p) => Escape(p.K) + "=" + Escape(p.V)));
			JsonElement? data = await GetRaw("/1/clouddrive/share/sharepage/detail?" + query, "/1/clouddrive/share/sharepage/detail", ct).ConfigureAwait(continueOnCapturedContext: false);
			List<QuarkItem> batch = ParseItems(data);
			all.AddRange(batch);
			if (batch.Count < 50)
			{
				break;
			}
			long total = ((data.HasValue && data.Value.ValueKind == JsonValueKind.Object && data.Value.TryGetProperty("total", out var t) && t.TryGetInt64(out var tv)) ? tv : 0);
			if (total > 0 && all.Count >= total)
			{
				break;
			}
			t = default;
		}
		return all;
	}

	public async Task<List<QuarkItem>> ShareTreeAsync(string pwdId, string stoken, int maxDepth = 3, CancellationToken ct = default(CancellationToken))
	{
		List<QuarkItem> root = await ShareDetailAsync(pwdId, stoken, "0", 12, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (root.Count == 1 && root[0].IsDir)
		{
			List<QuarkItem> inner;
			try
			{
				inner = await ShareDetailAsync(pwdId, stoken, root[0].Fid, 12, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (QuarkException)
			{
				inner = new List<QuarkItem>();
			}
			if (inner.Count > 0)
			{
				return await FlattenAsync(inner, pwdId, stoken, 1, maxDepth, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		return await FlattenAsync(root, pwdId, stoken, 0, maxDepth, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	private async Task<List<QuarkItem>> FlattenAsync(List<QuarkItem> items, string pwdId, string stoken, int depth, int maxDepth, CancellationToken ct)
	{
		if (depth >= maxDepth)
		{
			return items;
		}
		List<QuarkItem> output = new List<QuarkItem>();
		foreach (QuarkItem item in items)
		{
			if (item.IsDir)
			{
				try
				{
					List<QuarkItem> kids = await ShareDetailAsync(pwdId, stoken, item.Fid, 12, ct).ConfigureAwait(continueOnCapturedContext: false);
					List<QuarkItem> list = output;
					list.AddRange(await FlattenAsync(kids, pwdId, stoken, depth + 1, maxDepth, ct).ConfigureAwait(continueOnCapturedContext: false));
				}
				catch (QuarkException ex)
				{
					QuarkException ex2 = ex;
					Log.Warn("读取分享子目录「" + item.Name + "」失败：" + ex2.Message);
				}
			}
			else
			{
				output.Add(item);
			}
		}
		return output;
	}

	public async Task<string> SaveShareAsync(string pwdId, string stoken, IReadOnlyList<QuarkItem> items, string toDirectoryId, CancellationToken ct = default(CancellationToken))
	{
		List<string> fids = (from x in items
			select x.Fid into x
			where !string.IsNullOrEmpty(x)
			select x).ToList();
		List<string> tokens = (from x in items
			where !string.IsNullOrEmpty(x.Fid)
			select x.ShareFidToken ?? "" into x
			where !string.IsNullOrEmpty(x)
			select x).ToList();
		if (fids.Count == 0)
		{
			throw new QuarkException(-1, "分享里没有可转存的文件");
		}
		JsonElement? data = await PostData("/1/clouddrive/share/sharepage/save", new
		{
			fid_list = fids,
			fid_token_list = tokens,
			to_pdir_fid = (string.IsNullOrEmpty(toDirectoryId) ? "0" : toDirectoryId),
			pwd_id = pwdId,
			stoken = stoken,
			pdir_fid = "0",
			scene = "link"
		}, ct).ConfigureAwait(continueOnCapturedContext: false);
		string taskId = (data.HasValue ? Str(data.Value, "task_id") : "");
		if (string.IsNullOrEmpty(taskId))
		{
			throw new QuarkException(-1, "夸克没有返回任务 ID");
		}
		return taskId;
	}

	public async Task<bool> PollTaskAsync(string taskId, int attempts = 12, int delayMs = 800, CancellationToken ct = default(CancellationToken))
	{
		for (int i = 0; i < attempts; i++)
		{
			JsonElement? data = await GetData("/1/clouddrive/task", new (string, string)[2]
			{
				("task_id", taskId),
				("retry_index", i.ToString())
			}, ct).ConfigureAwait(continueOnCapturedContext: false);
			long status = ((data.HasValue && data.Value.ValueKind == JsonValueKind.Object && data.Value.TryGetProperty("status", out var s) && s.TryGetInt64(out var sv)) ? sv : 0);
			if (status == 2)
			{
				return true;
			}
			try
			{
				await Task.Delay(delayMs, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
				return false;
			}
			s = default;
		}
		return false;
	}

	private async Task PollIfTaskAsync(JsonElement? data, CancellationToken ct)
	{
		string taskId = (data.HasValue ? Str(data.Value, "task_id") : "");
		if (!string.IsNullOrEmpty(taskId))
		{
			await PollTaskAsync(taskId, 12, 800, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	public static List<QuarkItem> ParseItems(JsonElement? data)
	{
		List<QuarkItem> list = new List<QuarkItem>();
		if (!data.HasValue || data.Value.ValueKind != JsonValueKind.Object)
		{
			return list;
		}
		if (!data.Value.TryGetProperty("list", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind == JsonValueKind.Object)
			{
				list.Add(new QuarkItem
				{
					Fid = Str(item, "fid"),
					Name = Str(item, "file_name"),
					IsDir = (item.TryGetProperty("dir", out var value2) && value2.ValueKind == JsonValueKind.True),
					Size = Long(item, "size"),
					ShareFidToken = Str(item, "share_fid_token"),
					PdirFid = Str(item, "pdir_fid"),
					CreatedAt = ((Dbl(item, "created_at") > 0.0) ? Dbl(item, "created_at") : Dbl(item, "updated_at"))
				});
			}
		}
		return list;
	}

	public static string Str(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value))
		{
			return "";
		}
		long value2;
		return value.ValueKind switch
		{
			JsonValueKind.String => value.GetString() ?? "", 
			JsonValueKind.Number => value.TryGetInt64(out value2) ? value2.ToString() : value.GetDouble().ToString(CultureInfo.InvariantCulture), 
			JsonValueKind.True => "true", 
			JsonValueKind.False => "false", 
			_ => "", 
		};
	}

	public static long Long(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value))
		{
			return 0L;
		}
		long value2;
		if (value.ValueKind == JsonValueKind.Number)
		{
			return value.TryGetInt64(out value2) ? value2 : ((long)value.GetDouble());
		}
		if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out var result))
		{
			return result;
		}
		return 0L;
	}

	public static double Dbl(JsonElement e, string name)
	{
		if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var value))
		{
			return 0.0;
		}
		if (value.ValueKind == JsonValueKind.Number)
		{
			return value.GetDouble();
		}
		if (value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return result;
		}
		return 0.0;
	}

	private static string Truncate(string s, int n)
	{
		return (s.Length <= n) ? s : (s.Substring(0, n) + "…");
	}

	private static string Clean(string raw)
	{
		StringBuilder stringBuilder = new StringBuilder(raw.Length);
		foreach (char c in raw)
		{
			char c2 = c;
			if (c2 >= '！' && c2 <= '～')
			{
				c2 = (char)(c2 - 65248);
			}
			if (c2 == '\u3000')
			{
				c2 = ' ';
			}
			bool flag;
			switch (c2)
			{
			case '\u200b':
			case '\u200c':
			case '\u200d':
			case '\ufeff':
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				stringBuilder.Append(c2);
			}
		}
		return stringBuilder.ToString().Replace("“", "\"").Replace("”", "\"")
			.Replace("‘", "'")
			.Replace("’", "'")
			.Trim();
	}

	public static (string PwdId, string Passcode)? ParseShareUrl(string? raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			return null;
		}
		List<string> list = new List<string> { raw };
		string text = raw;
		for (int i = 0; i < 3; i++)
		{
			try
			{
				string text2 = Uri.UnescapeDataString(text);
				if (text2 == text)
				{
					break;
				}
				text = text2;
				list.Add(text);
				continue;
			}
			catch
			{
			}
			break;
		}
		foreach (string item in list.Select(Clean))
		{
			Match match = ShareRe.Match(item);
			string value;
			if (match.Success)
			{
				value = match.Groups[1].Value;
			}
			else
			{
				if (item.Contains("quark", StringComparison.OrdinalIgnoreCase))
				{
					Match match2 = AnySharePathRe.Match(item);
					if (match2 != null && match2.Success)
					{
						value = match2.Groups[1].Value;
						goto IL_015f;
					}
				}
				Match match3 = BareIdRe.Match(item);
				if (!match3.Success)
				{
					continue;
				}
				value = match3.Groups[1].Value;
			}
			goto IL_015f;
			IL_015f:
			string text3 = "";
			foreach (Match item2 in Regex.Matches(item, "[?&#](?:pwd|passcode)=([A-Za-z0-9]{1,16})", RegexOptions.IgnoreCase))
			{
				text3 = item2.Groups[1].Value;
			}
			if (text3.Length == 0)
			{
				Match match5 = PasscodeRe.Match(item);
				if (match5.Success)
				{
					text3 = match5.Groups[1].Value;
				}
			}
			return (value, text3);
		}
		return null;
	}

	public static bool IsShareUrl(string? raw)
	{
		return ParseShareUrl(raw).HasValue;
	}

	public static string PreserveShareUrl(string? raw)
	{
		return (raw ?? "").Trim();
	}

	public static string? NormalizeShareUrl(string? raw)
	{
		(string, string)? tuple = ParseShareUrl(raw);
		if (!tuple.HasValue)
		{
			return null;
		}
		(string, string) value = tuple.Value;
		string item = value.Item1;
		string item2 = value.Item2;
		string text = "https://pan.quark.cn/s/" + item;
		if (!string.IsNullOrEmpty(item2))
		{
			text = text + "?pwd=" + Uri.EscapeDataString(item2);
		}
		return text;
	}

	public static async Task<(string PwdId, string Passcode)?> ResolveShareAsync(string? raw, CancellationToken ct = default(CancellationToken))
	{
		(string PwdId, string Passcode)? direct = ParseShareUrl(raw);
		if (direct.HasValue)
		{
			return direct;
		}
		string url = (raw ?? "").Trim();
		if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		try
		{
			using HttpClientHandler handler = new HttpClientHandler
			{
				AllowAutoRedirect = true,
				MaxAutomaticRedirections = 8
			};
			using HttpClient http = new HttpClient(handler)
			{
				Timeout = TimeSpan.FromSeconds(12L)
			};
			http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124 Safari/537.36");
			using HttpResponseMessage resp = await http.GetAsync(url, ct).ConfigureAwait(continueOnCapturedContext: false);
			string finalUrl = resp.RequestMessage?.RequestUri?.ToString() ?? "";
			(string PwdId, string Passcode)? byFinal = ParseShareUrl(finalUrl);
			if (byFinal.HasValue)
			{
				return byFinal;
			}
			string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			if (body.Length > 0)
			{
				return ParseShareUrl(body);
			}
		}
		catch
		{
		}
		return null;
	}

	public static string AccountUid(string? cookie)
	{
		string[] array = new string[2] { "__uid", "__kps" };
		foreach (string str in array)
		{
			Match match = Regex.Match(cookie ?? "", "(?:^|;|\\s)" + Regex.Escape(str) + "=([^;]+)");
			if (match.Success)
			{
				return match.Groups[1].Value.Trim();
			}
		}
		return "";
	}
}
