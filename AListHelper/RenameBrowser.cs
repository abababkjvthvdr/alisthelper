using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class RenameBrowser
{
	private readonly HttpClient _http;

	private readonly string _base;

	// 修复：管理员账号/密码改为【每次请求动态读取】，不再在构造时缓存。
	// 原因：改名窗口(RenameContent/FolderPickerDialog)会长期持有同一个 RenameBrowser 实例，
	// 若在打开窗口后改了内核密码，构造时缓存的旧 _auth 会一直用旧密码，导致 WebDAV 401
	// 报「和仪表盘密码不一致」。改成动态读取后，改密码立即生效，无需重开窗口或重启程序。
	private string Auth => Convert.ToBase64String(Encoding.UTF8.GetBytes(AppServices.Settings.EffectiveAdminUser + ":" + AppServices.Settings.EffectiveAdminPass));

	public string Current { get; private set; } = "/";

	public RenameBrowser()
	{
		AppSettings settings = AppServices.Settings;
		_base = $"http://127.0.0.1:{settings.EffectivePort}/dav";
		HttpClientHandler handler = new HttpClientHandler
		{
			AutomaticDecompression = DecompressionMethods.All,
			UseCookies = false
		};
		_http = new HttpClient(handler)
		{
			Timeout = TimeSpan.FromSeconds(25L)
		};
		_http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "AListHelper-Windows/1.1.2");
	}

	public static string Normalize(string? path)
	{
		string text = (path ?? "/").Trim();
		if (text.StartsWith("/dav", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(4);
		}
		if (text.StartsWith("http", StringComparison.OrdinalIgnoreCase))
		{
			int num = text.IndexOf("/dav/", StringComparison.OrdinalIgnoreCase);
			text = ((num >= 0) ? text.Substring(num + 4) : "/");
		}
		text = text.Replace('\\', '/').Replace('"', ' ');
		text = Regex.Replace(text, "/{2,}", "/");
		if (!text.StartsWith('/'))
		{
			text = "/" + text;
		}
		if (text.Length > 1)
		{
			text = text.TrimEnd('/');
		}
		return (text.Length == 0) ? "/" : text;
	}

	public async Task<BrowseResult> ListAsync(string? path, CancellationToken ct = default(CancellationToken))
	{
		string dir = Normalize(path);
		using HttpRequestMessage req = new HttpRequestMessage(requestUri: _base + ((dir == "/") ? "/" : (Encode(dir) + "/")), method: new HttpMethod("PROPFIND"));
		req.Headers.TryAddWithoutValidation("Authorization", "Basic " + Auth);
		req.Headers.TryAddWithoutValidation("Depth", "1");
		string body = "<?xml version=\"1.0\"?><d:propfind xmlns:d=\"DAV:\"><d:prop><d:displayname/><d:getcontentlength/><d:getlastmodified/><d:resourcetype/></d:prop></d:propfind>";
		req.Content = new StringContent(body, Encoding.UTF8, "application/xml");
		try
		{
			using HttpResponseMessage resp = await _http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			string xml = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			if (resp.StatusCode == HttpStatusCode.Unauthorized)
			{
				return new BrowseResult
				{
					Ok = false,
					Message = "连接被拒绝（401）：App 里的管理员账号 / 密码和内核不一致。到「仪表盘」把密码重新填一次（点空白处保存）。"
				};
			}
			if (resp.StatusCode == HttpStatusCode.NotFound)
			{
				return new BrowseResult
				{
					Ok = false,
					Message = "目录不存在：" + dir
				};
			}
			if (!resp.IsSuccessStatusCode)
			{
				return new BrowseResult
				{
					Ok = false,
					Message = $"读取目录失败（HTTP {(int)resp.StatusCode}）"
				};
			}
			List<BrowseEntry> entries = Parse(xml, dir);
			if (entries.Count == 0)
			{
				return new BrowseResult
				{
					Ok = true,
					Message = "（空目录）",
					Entries = entries
				};
			}
			Current = dir;
			return new BrowseResult
			{
				Ok = true,
				Message = $"共 {entries.Count} 项",
				Entries = entries
			};
		}
		catch (TaskCanceledException)
		{
			return new BrowseResult
			{
				Ok = false,
				Message = "连接超时：内核可能还没启动，先到「仪表盘」点「启动」。"
			};
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			return new BrowseResult
			{
				Ok = false,
				Message = "连不上内核（" + ex3.Message + "）：确认「仪表盘」显示运行中。"
			};
		}
	}

	public static List<BrowseEntry> Parse(string xml, string selfPath)
	{
		List<BrowseEntry> list = new List<BrowseEntry>();
		string text = Normalize(selfPath);
		foreach (Match item in Regex.Matches(xml, "<(?:[A-Za-z0-9]+:)?response[\\s>][\\s\\S]*?</(?:[A-Za-z0-9]+:)?response>", RegexOptions.IgnoreCase))
		{
			string value = item.Value;
			Match match2 = Regex.Match(value, "<(?:[A-Za-z0-9]+:)?href[^>]*>([^<]+)<", RegexOptions.IgnoreCase);
			if (!match2.Success)
			{
				continue;
			}
			string href = WebUtility.HtmlDecode(match2.Groups[1].Value.Trim());
			string text2 = DecodeHref(href);
			if (text2.Length == 0)
			{
				continue;
			}
			bool isDirectory = value.Contains("collection", StringComparison.OrdinalIgnoreCase);
			if (Normalize(text2) == text)
			{
				continue;
			}
			string text3 = text2.TrimEnd('/');
			text3 = text3.Substring(text3.LastIndexOf('/') + 1);
			try
			{
				text3 = Uri.UnescapeDataString(text3);
			}
			catch
			{
			}
			if (text3.Length != 0)
			{
				long result = 0L;
				Match match3 = Regex.Match(value, "<(?:[A-Za-z0-9]+:)?getcontentlength[^>]*>\\s*([0-9]+)\\s*<", RegexOptions.IgnoreCase);
				if (match3.Success)
				{
					long.TryParse(match3.Groups[1].Value, out result);
				}
				DateTime? modified = null;
				Match match4 = Regex.Match(value, "<(?:[A-Za-z0-9]+:)?getlastmodified[^>]*>([^<]+)<", RegexOptions.IgnoreCase);
				if (match4.Success && DateTime.TryParse(match4.Groups[1].Value.Trim(), out var result2))
				{
					modified = result2;
				}
				list.Add(new BrowseEntry
				{
					Name = text3,
					Path = Normalize(text2),
					IsDirectory = isDirectory,
					Size = result,
					Modified = modified
				});
			}
		}
		return list.OrderByDescending((BrowseEntry e) => e.IsDirectory).ThenBy((BrowseEntry e) => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	private static string DecodeHref(string href)
	{
		try
		{
			if (Uri.TryCreate(href, UriKind.Absolute, out Uri result))
			{
				href = result.AbsolutePath;
			}
		}
		catch
		{
		}
		href = Uri.UnescapeDataString(href);
		int num = href.IndexOf("/dav", StringComparison.OrdinalIgnoreCase);
		if (num >= 0)
		{
			href = href.Substring(num + 4);
		}
		return href;
	}

	private static string Encode(string path)
	{
		IEnumerable<string> values = Normalize(path).Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString);
		string text = string.Join("/", values);
		return (text.Length == 0) ? "" : ("/" + text);
	}

	public static string Parent(string path)
	{
		string text = Normalize(path);
		int num = text.LastIndexOf('/');
		return (num <= 0) ? "/" : text.Substring(0, num);
	}

	public static string Join(string dir, string name)
	{
		return (Normalize(dir) == "/") ? ("/" + name) : (Normalize(dir) + "/" + name);
	}

	public static string FormatSize(long bytes)
	{
		if (bytes <= 0)
		{
			return "";
		}
		double num = (double)bytes / 1024.0 / 1024.0;
		return (num >= 1024.0) ? ((num / 1024.0).ToString("0.0") + " GB") : (num.ToString("0") + " MB");
	}
}
