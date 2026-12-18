using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class BarkService
{
	private static AppSettings Cfg => AppServices.Settings;

	public static string NormalizeKey(string? raw)
	{
		string text = (raw ?? "").Trim();
		text = text.Replace("\u200b", "").Replace("\ufeff", "").Replace(" ", "")
			.Replace("\n", "")
			.Replace("\r", "");
		if (text.Length == 0)
		{
			return "";
		}
		if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			return "https://api.day.app/" + text.Trim('/');
		}
		if (!Uri.TryCreate(text, UriKind.Absolute, out Uri result))
		{
			return text;
		}
		string[] array = result.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return text;
		}
		string value = array[0];
		return $"{result.Scheme}://{result.Authority}/{value}";
	}

	public static async Task<string> SendAsync(string title, string body, string? group = null)
	{
		List<string> keys = (from k in (Cfg.BarkKeys ?? Array.Empty<string>()).Select(NormalizeKey)
			where k.Length > 0
			select k).Distinct().ToList();
		if (keys.Count == 0)
		{
			return "还没配置 Bark Key（到「设置 → 推送通知」添加一个）";
		}
		if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
		{
			return "推送内容为空，没有发送";
		}
		try
		{
			int ok = await Bark.SendAsync(title, body, group ?? "资源中心", CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
			return (ok > 0) ? $"推送成功（{ok} 台设备）" : "推送失败：所有 Key 都没发出去，详情见日志";
		}
		catch (Exception ex)
		{
			Log.Warn("推送失败：" + ex.Message);
			return "推送失败：" + ex.Message;
		}
	}

	public static async Task<string> SendRawAsync(string key, string title, string body, string? group = null)
	{
		string url = NormalizeKey(key);
		if (url.Length == 0)
		{
			return "Key 是空的";
		}
		try
		{
			(bool Ok, string Message) r = await Bark.SendTestAsync(url).ConfigureAwait(continueOnCapturedContext: false);
			return r.Ok ? ("✅ 推送成功：" + r.Message) : ("推送失败：" + r.Message);
		}
		catch (Exception ex)
		{
			return "推送失败：" + ex.Message;
		}
	}
}
