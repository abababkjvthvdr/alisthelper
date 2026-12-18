using System;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace AListHelper;

public static class Quark
{
	public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124 Safari/537.36";

	public const string Referer = "https://pan.quark.cn/";

	public const string Origin = "https://pan.quark.cn";

	public const string BaseUrl = "https://drive-pc.quark.cn";

	public const string Query = "pr=ucpro&fr=pc&uc_param_str=";

	public static readonly string[] CookieKeys = new string[7] { "__pus", "__uid", "__kps", "__ktd", "__puus", "_UP_A4A_11_", "_UP_D_" };

	public static HttpClient SharedHttp { get; } = CreateHttp();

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

	private static HttpClient CreateHttp()
	{
		HttpClientHandler handler = new HttpClientHandler
		{
			AutomaticDecompression = DecompressionMethods.All,
			UseCookies = false,
			AllowAutoRedirect = true
		};
		HttpClient httpClient = new HttpClient(handler)
		{
			Timeout = TimeSpan.FromSeconds(60L)
		};
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
		return httpClient;
	}
}
