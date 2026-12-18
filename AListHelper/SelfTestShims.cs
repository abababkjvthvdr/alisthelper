using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace AListHelper;

internal static class SelfTestShims
{
	public static string BarkNormalize(string raw)
	{
		string text = (raw ?? "").Trim().Replace(" ", "").Replace("\n", "")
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
		return $"{result.Scheme}://{result.Authority}/{array[0]}";
	}

	public static bool TitleLike(string title, string show)
	{
		return ShareRules.BelongsToShow(title, show) || TitleContainsShow(title, show);
	}

	private static bool TitleContainsShow(string title, string show)
	{
		string text = Regex.Replace(title, "[\\s·•丨｜|/\\\\\\-_.,，。!！?？:：;；\"'“”‘’()（）\\[\\]【】{}<>《》#＃@＊*+&]", "");
		string text2 = Regex.Replace(ShareRules.PureName(show), "\\s", "");
		if (text2.Length == 0)
		{
			return true;
		}
		int num = text.IndexOf(text2, StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			return false;
		}
		string text3 = ShareRules.CjkOnly(text2);
		if (text3.Length < 2)
		{
			return true;
		}
		string text4 = ShareRules.CjkOnly(text.Substring(0, num));
		string text5 = ShareRules.CjkOnly(text.Substring(num + text2.Length));
		if (text4.Length > Math.Max(1, text3.Length / 2))
		{
			return false;
		}
		if (text5.Length > text3.Length)
		{
			string[] source = new string[23]
			{
				"更新至", "更新到", "更新", "更至", "全集", "完结", "年番", "国漫", "动漫", "动画",
				"剧集", "电影", "国语", "中字", "双语", "高清", "蓝光", "画质", "码率", "合集",
				"抢先", "在线看", "停播"
			};
			if (!source.Any(text5.Contains))
			{
				return false;
			}
		}
		return true;
	}
}
