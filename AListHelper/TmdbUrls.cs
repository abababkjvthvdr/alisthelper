using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace AListHelper;

public static class TmdbUrls
{
	public const string DefaultProxyUrl = "https://tmdb-proxy.mediaryscout.app";

	public static bool IsProxyHost(string? host, string? proxyUrl = null)
	{
		if (string.IsNullOrWhiteSpace(host))
		{
			return false;
		}
		string s;
		if (proxyUrl != null && proxyUrl.Length > 0)
		{
			s = proxyUrl;
		}
		else
		{
			s = "https://tmdb-proxy.mediaryscout.app";
		}
		string value = Strip(s);
		string text = Strip(host);
		return text.StartsWith(value, StringComparison.OrdinalIgnoreCase);
	}

	private static string Strip(string? s)
	{
		return (s ?? "").Trim().Replace("https://", "").Replace("http://", "")
			.TrimEnd('/')
			.ToLowerInvariant();
	}

	public static string ApiUrl(string host, string path, IEnumerable<(string Key, string Value)> query, bool withKey, string? proxyUrl = null)
	{
		string text = path ?? "";
		while (text.StartsWith("/3/", StringComparison.Ordinal))
		{
			text = text.Substring(2);
		}
		if (!text.StartsWith('/'))
		{
			text = "/" + text;
		}
		string text2;
		if (IsProxyHost(host, proxyUrl))
		{
			text2 = host.TrimEnd('/');
		}
		else
		{
			text2 = (withKey ? (host.TrimEnd('/') + "/3") : host.TrimEnd('/'));
		}
		StringBuilder stringBuilder = new StringBuilder(text2 + text).Append('?');
		bool flag = true;
		foreach (var (text3, text4) in query)
		{
			if (!string.IsNullOrEmpty(text3))
			{
				if (!flag)
				{
					stringBuilder.Append('&');
				}
				flag = false;
				stringBuilder.Append(Uri.EscapeDataString(text3)).Append('=').Append(Uri.EscapeDataString(text4 ?? ""));
			}
		}
		return stringBuilder.ToString();
	}

	public static string ImageUrl(string? posterPathOrUrl, string size, bool useProxy, string? proxyUrl = null)
	{
		if (string.IsNullOrWhiteSpace(posterPathOrUrl))
		{
			return "";
		}
		string text;
		if (proxyUrl != null && proxyUrl.Length > 0)
		{
			text = proxyUrl;
		}
		else
		{
			text = "https://tmdb-proxy.mediaryscout.app";
		}
		string text2 = text.TrimEnd('/');
		string text3 = posterPathOrUrl.Trim();
		if (text3.StartsWith("http", StringComparison.OrdinalIgnoreCase))
		{
			text3 = Regex.Replace(text3, "/t/p/[^/]+/", "/t/p/" + size + "/");
			if (useProxy)
			{
				text3 = Regex.Replace(text3, "^https?://image\\.tmdb\\.org", text2 + "/img");
			}
			return text3;
		}
		return useProxy ? (text2 + "/img/t/p/" + size + text3) : ("https://image.tmdb.org/t/p/" + size + text3);
	}
}
