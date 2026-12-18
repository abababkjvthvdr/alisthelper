using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace AListHelper;

public sealed class DavClient
{
	private readonly HttpClient _http;

	private readonly string _user;

	private readonly string _pass;

	private readonly string _base;

	public string BaseUrl => _base;

	public DavClient(string baseUrl, string user, string pass)
	{
		_base = (string.IsNullOrWhiteSpace(baseUrl) ? "http://127.0.0.1:5244/dav/" : baseUrl).TrimEnd('/') + "/";
		_user = (string.IsNullOrEmpty(user) ? "admin" : user);
		_pass = (string.IsNullOrEmpty(pass) ? "admin" : pass);
		_http = new HttpClient(new HttpClientHandler
		{
			AutomaticDecompression = DecompressionMethods.All,
			PreAuthenticate = true
		})
		{
			Timeout = TimeSpan.FromSeconds(60L)
		};
	}

	public static string NormalizePath(string? raw)
	{
		string text = (raw ?? "").Trim();
		if (text.StartsWith("/dav/", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(4);
		}
		else if (text.Equals("/dav", StringComparison.OrdinalIgnoreCase))
		{
			text = "";
		}
		text = text.Replace('\\', '/');
		text = Regex.Replace(text, "/{2,}", "/");
		if (!text.StartsWith('/'))
		{
			text = "/" + text;
		}
		while (text.Length > 1 && text.EndsWith('/'))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 1);
		}
		return (text.Length == 0) ? "/" : text;
	}

	public static string EncodePath(string? path)
	{
		string text = NormalizePath(path);
		IEnumerable<string> values = text.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString);
		return "/" + string.Join("/", values);
	}

	public string UrlFor(string? path)
	{
		return _base + EncodePath(path).TrimStart('/');
	}

	private HttpRequestMessage NewRequest(HttpMethod method, string? path)
	{
		HttpRequestMessage httpRequestMessage = new HttpRequestMessage(method, UrlFor(path));
		string parameter = Convert.ToBase64String(Encoding.UTF8.GetBytes(_user + ":" + _pass));
		httpRequestMessage.Headers.Authorization = new AuthenticationHeaderValue("Basic", parameter);
		return httpRequestMessage;
	}

	public async Task<List<RemoteEntry>> ListAsync(string? path, CancellationToken ct = default(CancellationToken))
	{
		using HttpRequestMessage req = NewRequest(new HttpMethod("PROPFIND"), path);
		req.Headers.TryAddWithoutValidation("Depth", "1");
		req.Content = new StringContent("<?xml version=\"1.0\" encoding=\"utf-8\"?><d:propfind xmlns:d=\"DAV:\"><d:prop><d:displayname/><d:resourcetype/><d:getcontentlength/><d:getlastmodified/></d:prop></d:propfind>", Encoding.UTF8, "application/xml");
		using HttpResponseMessage resp = await _http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
		string xml = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!resp.IsSuccessStatusCode)
		{
			throw new OpenListException((int)resp.StatusCode, $"读取目录失败（HTTP {(int)resp.StatusCode}）：{NormalizePath(path)}");
		}
		List<RemoteEntry> parsed = ParsePropfind(xml, NormalizePath(path));
		if (Environment.GetEnvironmentVariable("ALH_DAV_TRACE") == "1")
		{
			Log.Write($"【列目录】{NormalizePath(path)} HTTP {(int)resp.StatusCode}，解析出 {parsed.Count} 项，XML {xml.Length} 字节");
		}
		return parsed;
	}

	public async Task<List<RemoteEntry>> TryListAsync(string? path, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			return await ListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Log.Warn("【列目录失败】" + NormalizePath(path) + "：" + ex3.Message);
			return new List<RemoteEntry>();
		}
	}

	public async Task<bool> ExistsAsync(string? path, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			await ListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return false;
		}
	}

	public async Task<bool> MakeCollectionAsync(string? path, CancellationToken ct = default(CancellationToken))
	{
		using HttpRequestMessage req = NewRequest(new HttpMethod("MKCOL"), path);
		try
		{
			using HttpResponseMessage resp = await _http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
			int code = (int)resp.StatusCode;
			if (code < 300)
			{
				return true;
			}
			if (code == 405)
			{
				return await ExistsAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
		}
		return await ExistsAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	public static List<RemoteEntry> ParsePropfind(string xml, string selfPath)
	{
		List<RemoteEntry> list = new List<RemoteEntry>();
		if (string.IsNullOrWhiteSpace(xml))
		{
			return list;
		}
		XDocument xDocument;
		try
		{
			xDocument = XDocument.Parse(xml);
		}
		catch
		{
			return ParsePropfindLoose(xml, selfPath);
		}
		string self = NormalizePath(selfPath);
		foreach (XElement item in from e in xDocument.Descendants()
			where e.Name.LocalName == "response"
			select e)
		{
			string href = item.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName == "href")?.Value?.Trim() ?? "";
			RemoteEntry remoteEntry = BuildEntry(href, item, self);
			if (remoteEntry != null)
			{
				list.Add(remoteEntry);
			}
		}
		return list;
	}

	private static List<RemoteEntry> ParsePropfindLoose(string xml, string selfPath)
	{
		List<RemoteEntry> list = new List<RemoteEntry>();
		IEnumerable<string> enumerable = Regex.Split(xml, "<[a-zA-Z]*:?response[ >]", RegexOptions.IgnoreCase).Skip(1);
		foreach (string item in enumerable)
		{
			Match match = Regex.Match(item, "<[a-zA-Z]*:?href[^>]*>([^<]+)<", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				RemoteEntry remoteEntry = BuildEntry(WebUtility.HtmlDecode(match.Groups[1].Value.Trim()), null, NormalizePath(selfPath), item);
				if (remoteEntry != null)
				{
					list.Add(remoteEntry);
				}
			}
		}
		return list;
	}

	private static RemoteEntry? BuildEntry(string href, XElement? node, string self, string? rawBlock = null)
	{
		if (string.IsNullOrEmpty(href))
		{
			return null;
		}
		string text;
		try
		{
			text = Uri.UnescapeDataString(href);
		}
		catch
		{
			text = href;
		}
		int num = text.IndexOf("/dav/", StringComparison.OrdinalIgnoreCase);
		string raw;
		if (num >= 0)
		{
			raw = text.Substring(num + 4);
		}
		else
		{
			raw = ((!text.StartsWith("http", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(text, UriKind.Absolute, out Uri result)) ? text : result.AbsolutePath);
		}
		raw = NormalizePath(raw);
		if (raw == self)
		{
			return null;
		}
		string text2 = raw.Split('/').LastOrDefault() ?? "";
		if (text2.Length == 0)
		{
			return null;
		}
		bool isDirectory = node?.Descendants().Any((XElement e) => e.Name.LocalName == "collection") ?? rawBlock?.Contains("collection", StringComparison.OrdinalIgnoreCase) ?? false;
		long size = 0L;
		DateTime? modified = null;
		if (node != null)
		{
			string text3 = node.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName == "getcontentlength")?.Value;
			if (long.TryParse((text3 ?? "").Trim(), out var result2))
			{
				size = result2;
			}
			if (DateTime.TryParse((node.Descendants().FirstOrDefault((XElement e) => e.Name.LocalName == "getlastmodified")?.Value)?.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var result3))
			{
				modified = result3;
			}
		}
		else if (rawBlock != null)
		{
			Match match = Regex.Match(rawBlock, "<[a-zA-Z]*:?getcontentlength[^>]*>([0-9]+)<", RegexOptions.IgnoreCase);
			if (match.Success && long.TryParse(match.Groups[1].Value, out var result4))
			{
				size = result4;
			}
			Match match2 = Regex.Match(rawBlock, "<[a-zA-Z]*:?getlastmodified[^>]*>([^<]+)<", RegexOptions.IgnoreCase);
			if (match2.Success && DateTime.TryParse(match2.Groups[1].Value.Trim(), out var result5))
			{
				modified = result5;
			}
		}
		return new RemoteEntry
		{
			Name = text2,
			Path = raw,
			IsDirectory = isDirectory,
			Size = size,
			Modified = modified
		};
	}
}
