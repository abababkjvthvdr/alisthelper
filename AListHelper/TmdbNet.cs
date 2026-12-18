using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class TmdbNet
{
	private static readonly HttpClient Http = Create();

	public static bool? ApiDirectOk { get; private set; }

	public static bool? ImageDirectOk { get; private set; }

	public static bool ApiViaProxy
	{
		get
		{
			bool? apiDirectOk = ApiDirectOk;
			if (apiDirectOk.HasValue)
			{
				if (apiDirectOk == true)
				{
					return false;
				}
				return true;
			}
			return AppServices.Settings.TmdbProxyEnabled;
		}
	}

	public static bool ImageViaProxy
	{
		get
		{
			bool? imageDirectOk = ImageDirectOk;
			if (imageDirectOk.HasValue)
			{
				if (imageDirectOk == true)
				{
					return false;
				}
				return true;
			}
			return AppServices.Settings.TmdbProxyEnabled;
		}
	}

	public static string Summary { get; private set; } = "还没检测";

	private static HttpClient Create()
	{
		HttpClient httpClient = new HttpClient(new HttpClientHandler
		{
			AllowAutoRedirect = true
		})
		{
			Timeout = TimeSpan.FromSeconds(4L)
		};
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "AListHelper-Windows/1.2");
		return httpClient;
	}

	public static async Task ProbeAsync(CancellationToken ct = default(CancellationToken))
	{
		try
		{
			string proxy = TmdbClient.ProxyUrl.TrimEnd('/');
			ApiDirectOk = await ReachableAsync("https://api.tmdb.org/3/configuration?api_key=" + TmdbClient.CurrentKey, ct).ConfigureAwait(continueOnCapturedContext: false);
			ImageDirectOk = await ReachableAsync("https://image.tmdb.org/t/p/w92/2LqaLgk4Z226KkgPJuiOQ58wvrm.jpg", ct).ConfigureAwait(continueOnCapturedContext: false);
			bool proxyImageOk = await ReachableAsync(proxy + "/img/t/p/w92/2LqaLgk4Z226KkgPJuiOQ58wvrm.jpg", ct).ConfigureAwait(continueOnCapturedContext: false);
			Summary = $"API 直连{((ApiDirectOk == true) ? "可用" : "不可用")}｜图片直连{((ImageDirectOk == true) ? "可用" : "不可用")}｜公共通道图片{(proxyImageOk ? "可用" : "不可用")}";
			Log.Write("TMDB 网络探测：" + Summary);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Summary = "检测失败：" + ex2.Message;
			Log.Warn("TMDB 网络探测失败：" + ex2.Message);
		}
	}

	private static async Task<bool> ReachableAsync(string url, CancellationToken ct)
	{
		try
		{
			using HttpResponseMessage resp = await Http.GetAsync(url, ct).ConfigureAwait(continueOnCapturedContext: false);
			return resp.IsSuccessStatusCode;
		}
		catch
		{
			return false;
		}
	}
}
