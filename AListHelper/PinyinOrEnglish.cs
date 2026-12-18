using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace AListHelper;

public static class PinyinOrEnglish
{
	private static readonly HashSet<string> Stop = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"s01", "s02", "s03", "1080p", "2160p", "720p", "h264", "h265", "x264", "x265",
		"web", "webrip", "webdl", "bluray", "hdr", "dv", "aac", "ac3", "ddp", "truehd",
		"10bit", "60fps", "hq", "panweb", "proper", "repack"
	};

	public static string? EnglishHint(string? title)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(title ?? "");
		if (fileNameWithoutExtension.Length == 0 || !Regex.IsMatch(fileNameWithoutExtension, "[A-Za-z]{3,}"))
		{
			return null;
		}
		List<string> list = new List<string>();
		string[] array = fileNameWithoutExtension.Split(new char[3] { '.', '_', ' ' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			string text2 = text.ToLowerInvariant();
			if (Regex.IsMatch(text2, "^s\\d{1,2}e\\d{1,4}$") || Regex.IsMatch(text2, "^(19|20)\\d{2}$") || Stop.Contains(text2) || !Regex.IsMatch(text, "^[A-Za-z][A-Za-z0-9'\\-]*$"))
			{
				break;
			}
			list.Add(text);
			if (list.Count >= 5)
			{
				break;
			}
		}
		return (list.Count >= 2) ? string.Join(" ", list) : null;
	}
}
