using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AListHelper;

public static class ShareRules
{
	public sealed class Filter
	{
		public bool HasPick { get; set; }

		public Func<int, bool> Wants { get; set; } = (int _) => true;

		public int MaxEpisode { get; set; }

		public int Season { get; set; }

		public bool Accepts(string? name, string? show)
		{
			if (!BelongsToShow(name, show))
			{
				return false;
			}
			if (Season > 0 && Season(name) != Season)
			{
				return false;
			}
			int? num = Episode(name);
			if (!num.HasValue)
			{
				return true;
			}
			if (MaxEpisode > 0 && num.Value > MaxEpisode)
			{
				return false;
			}
			return !HasPick || Wants(num.Value);
		}
	}

	private static readonly Dictionary<char, int> ChineseDigits = new Dictionary<char, int>
	{
		['零'] = 0,
		['〇'] = 0,
		['一'] = 1,
		['二'] = 2,
		['两'] = 2,
		['三'] = 3,
		['四'] = 4,
		['五'] = 5,
		['六'] = 6,
		['七'] = 7,
		['八'] = 8,
		['九'] = 9
	};

	private static readonly string[] QualityWords = new string[10] { "2160p", "1080p", "720p", "4k", "8k", "hdr", "uhd", "webdl", "web-dl", "bluray" };

	private static readonly char[] KeyNoise = new char[24]
	{
		'丨', '·', '•', '—', '–', '…', '【', '】', '（', '）',
		'(', ')', '[', ']', '-', '_', ' ', '.', '＆', '&',
		'/', '｜', '|', '\u3000'
	};

	private static readonly string[] GenericFolderNames = new string[16]
	{
		"剧集", "电影", "动漫", "国漫", "动画", "综艺", "连续剧", "tv", "movie", "movies",
		"anime", "shows", "series", "电视剧", "tvshows", "动漫剧集"
	};

	public static readonly IReadOnlyDictionary<char, char> Homoglyphs = new Dictionary<char, char>
	{
		['糘'] = '嫁',
		['嫁'] = '嫁',
		['稼'] = '嫁',
		['加'] = '嫁',
		['唫'] = '金',
		['钅'] = '金',
		['鑫'] = '金',
		['釵'] = '钗',
		['叉'] = '钗',
		['扠'] = '钗',
		['杈'] = '钗',
		['衩'] = '钗',
		['佡'] = '仙',
		['仟'] = '仙',
		['僊'] = '仙',
		['屰'] = '逆',
		['甡'] = '逆',
		['遂'] = '逆',
		['唍'] = '完',
		['姩'] = '完',
		['镁'] = '美',
		['渼'] = '美',
		['丗'] = '世',
		['卋'] = '世',
		['堺'] = '界',
		['畍'] = '界',
		['苍'] = '天',
		['兲'] = '天',
		['添'] = '天',
		['鬥'] = '斗',
		['鬬'] = '斗',
		['坡'] = '破',
		['頗'] = '破',
		['仓'] = '苍',
		['滄'] = '苍',
		['蒼'] = '苍',
		['窮'] = '穹',
		['穷'] = '穹'
	};

	private static readonly char[][] FuzzyInitialGroups = new char[10][]
	{
		new char[5] { 's', 'h', 'x', 'c', 'z' },
		new char[3] { 'z', 'j', 's' },
		new char[3] { 'c', 'q', 's' },
		new char[2] { 'n', 'l' },
		new char[2] { 'f', 'h' },
		new char[4] { 'd', 't', 'j', 'q' },
		new char[3] { 'g', 'k', 'h' },
		new char[2] { 'b', 'p' },
		new char[2] { 'm', 'n' },
		new char[2] { 'r', 'l' }
	};

	private static readonly string[] NoiseWords = new string[20]
	{
		"高码率", "高画质", "高帧率", "蓝光", "原盘", "中字", "中文字幕", "国语", "日语", "粤语",
		"双语", "无水印", "完整版", "未删减", "重制", "修复", "合集", "全集", "更新至", "更新"
	};

	private static readonly HashSet<int> EpisodeBlacklist = new HashSet<int>
	{
		480, 540, 720, 1080, 1440, 2160, 3600, 2023, 2024, 2025,
		2026, 2027
	};

	public static readonly string[] VideoExts = new string[13]
	{
		"mp4", "mkv", "avi", "mov", "m4v", "ts", "webm", "wmv", "flv", "m2ts",
		"mpg", "mpeg", "rmvb"
	};

	public static readonly string[] ArchiveExts = new string[7] { "zip", "rar", "7z", "tar", "gz", "bz2", "xz" };

	private static readonly string[] JunkExts = new string[18]
	{
		"apk", "ipa", "exe", "jpg", "jpeg", "png", "gif", "webp", "bmp", "txt",
		"url", "htm", "html", "pdf", "torrent", "swf", "ds_store", "nfo"
	};

	public static bool IsCjk(char ch)
	{
		return (ch >= '一' && ch <= '鿿') || (ch >= '㐀' && ch <= '䶿') || (ch >= '豈' && ch <= '\ufaff');
	}

	public static string CjkOnly(string? s, bool keepSpace = false)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			if (IsCjk(c))
			{
				stringBuilder.Append(c);
			}
			else if (keepSpace && (c == ' ' || c == '\u3000'))
			{
				stringBuilder.Append(c);
			}
		}
		return stringBuilder.ToString();
	}

	public static bool HasHan(string? s)
	{
		return !string.IsNullOrEmpty(s) && s.Any(IsCjk);
	}

	private static string Stem(string? fileName)
	{
		return Path.GetFileNameWithoutExtension(fileName ?? "") ?? "";
	}

	private static string Ext(string fileName)
	{
		return Path.GetExtension(fileName ?? "").TrimStart('.').ToLowerInvariant();
	}

	public static bool IsResolutionNoise(int v)
	{
		switch (v)
		{
		case 264:
		case 265:
		case 360:
		case 480:
		case 576:
		case 720:
		case 1080:
		case 1440:
		case 2160:
			return true;
		default:
			return false;
		}
	}

	public static int? Episode(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return null;
		}
		string input = Stem(name);
		input = Regex.Replace(input, "[Ss](?:eason)?\\s*\\d{1,2}(?=\\s|[-_.]|$)", " ", RegexOptions.IgnoreCase);
		input = Regex.Replace(input, "第\\s*[一二三四五六七八九十两\\d]{1,3}\\s*[季部]", " ");
		input = Regex.Replace(input, "[\\s\\[【(（_-]\\d{1,2}\\s*季", " ");
		string text = input.Trim();
		if (text.Length > 0 && text.All(char.IsAsciiDigit) && int.TryParse(text, out var result) && result > 0 && result < 3000)
		{
			return result;
		}
		(string, bool)[] array = new (string, bool)[7]
		{
			("[Ss]\\d{1,2}\\s*[Ee](\\d{1,4})", false),
			("\\bE[Pp]?\\.?\\s*0*(\\d{1,4})(?![\\dPp])", false),
			("第\\s*0*(\\d{1,4})\\s*[集话話期]", false),
			("(?:^|[\\s\\[【(（_\\-])0*(\\d{1,4})\\s*[集话話]", false),
			("^0*(\\d{1,4})(?=\\s*[-_.\\s]|$)", true),
			("[-_\\s]0*(\\d{1,4})(?!\\d)", true),
			("[\\s\\]】)）_\\-·]0*(\\d{1,4})\\s*$", true)
		};
		(string, bool)[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			(string, bool) tuple = array2[i];
			string item = tuple.Item1;
			bool item2 = tuple.Item2;
			Match match = Regex.Match(input, item);
			if (match.Success)
			{
				string s = new string(match.Groups[1].Value.Where(char.IsDigit).ToArray());
				if (int.TryParse(s, out var result2) && result2 > 0 && result2 < 3000 && (!item2 || !IsResolutionNoise(result2)))
				{
					return result2;
				}
			}
		}
		return null;
	}

	public static int Season(string? name)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return 1;
		}
		string input = Stem(name);
		// 季号格式（按优先级）：s5e2 / S05E12 / Season 3 / 3x05 / 第2季 / 2季 / 五季 / 0*数字+s
		string[] array = new string[9] { "[Ss](\\d{1,2})\\s*[Ee]\\d{1,4}", "[Ss]eason\\s*0*(\\d{1,2})", "(?:^|[\\s._\\-\\[【(（])0*(\\d{1,2})\\s*[Xx×]\\s*\\d{1,4}", "(?:^|[\\s._\\-\\[【(（])0*(\\d{1,2})\\s*[Ss](?![a-zA-Z])", "第\\s*([一二三四五六七八九十两\\d]{1,3})\\s*(?:部|季|辑|期)", "(?:第\\s*|E[Pp]?\\s*)([一二三四五六七八九十两\\d]{1,3})\\s*[季部]", "([一二三四五六七八九十两]|[0-9]{1,2})\\s*季", "[\\s\\[【(（_-]0*(\\d{1,2})\\s*季", "(?:^|[\\s._\\-\\[【(（])第?\\s*([一二三四五六七八九十两])\\s*季" };
		for (int i = 0; i < array.Length; i++)
		{
			Match match = Regex.Match(input, array[i], RegexOptions.IgnoreCase);
			if (!match.Success)
			{
				continue;
			}
			string value = match.Groups[1].Value;
			// 数字或中文季号都解析（中文只在这些模式里出现，解析不出就跳过不误判）
			if (int.TryParse(value, out int numeric) && numeric > 0 && numeric < 100)
			{
				return numeric;
			}
			int? cn = ChineseNumber(value);
			if (cn.HasValue && cn.Value > 0 && cn.Value < 100)
			{
				return cn.Value;
			}
		}
		return 1;
	}

	public static int? ChineseNumber(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return null;
		}
		if (s == "十")
		{
			return 10;
		}
		int num = 0;
		int num2 = 0;
		bool flag = false;
		foreach (char c in s)
		{
			if (ChineseDigits.TryGetValue(c, out var value))
			{
				num2 = value;
				flag = true;
				continue;
			}
			switch (c)
			{
			case '十':
				num += ((num2 == 0) ? 1 : num2) * 10;
				num2 = 0;
				flag = true;
				break;
			case '百':
				num += ((num2 == 0) ? 1 : num2) * 100;
				num2 = 0;
				flag = true;
				break;
			default:
				return null;
			}
		}
		return flag ? new int?(num + num2) : ((int?)null);
	}

	public static (int Season, int? Episode) SeasonEpisode(string? name)
	{
		return (Season: Season(name), Episode: Episode(name));
	}

	public static string PureName(string? folderName)
	{
		string input = folderName ?? "";
		input = Regex.Replace(input, "\\s*\\{[^}]*\\}", "");
		input = Regex.Replace(input, "\\s*[\\[【(（]\\s*(19|20)\\d{2}\\s*[\\]】)）]\\s*$", "");
		input = Regex.Replace(input, "\\s*(第.{1,3}[季部]|Season\\s*\\d+)", "");
		return input.Trim();
	}

	public static string Key(string? name)
	{
		string text = PureName(name).ToLowerInvariant();
		string[] qualityWords = QualityWords;
		foreach (string oldValue in qualityWords)
		{
			text = text.Replace(oldValue, "");
		}
		char[] keyNoise = KeyNoise;
		foreach (char c in keyNoise)
		{
			text = text.Replace(c.ToString(), "");
		}
		StringBuilder stringBuilder = new StringBuilder();
		string text2 = text;
		foreach (char c2 in text2)
		{
			if (c2 <= '\u007f')
			{
				if (char.IsLetterOrDigit(c2))
				{
					stringBuilder.Append(c2);
				}
			}
			else if (IsCjk(c2))
			{
				stringBuilder.Append(c2);
			}
		}
		return stringBuilder.ToString();
	}

	public static bool IsGenericFolderName(string? name)
	{
		string k = Key(name);
		if (k.Length == 0)
		{
			return false;
		}
		if (GenericFolderNames.Contains(k))
		{
			return true;
		}
		return GenericFolderNames.Any((string g) => k.StartsWith(g, StringComparison.Ordinal) && k.Length <= g.Length + 2);
	}

	public static bool FolderIsShow(string? folder, string? show)
	{
		string text = Key(folder);
		string text2 = Key(show);
		if (text2.Length < 2 || text.Length < 2)
		{
			return true;
		}
		if (IsGenericFolderName(folder))
		{
			return false;
		}
		if (text == text2 || text.Contains(text2) || text2.Contains(text))
		{
			return true;
		}
		string text3 = CjkOnly(text2);
		int result;
		if (text3.Length >= 3)
		{
			if (text[0] == text3[0])
			{
				if (text[text.Length - 1] == text3[text3.Length - 1] && text.Length >= text3.Length - 1)
				{
					result = ((text.Length <= text3.Length + 4) ? 1 : 0);
					goto IL_00d9;
				}
			}
			result = 0;
			goto IL_00d9;
		}
		return false;
		IL_00d9:
		return (byte)result != 0;
	}

	public static string Unmask(string s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			stringBuilder.Append(Homoglyphs.TryGetValue(c, out var value) ? value : c);
		}
		return stringBuilder.ToString();
	}

	public static bool SoundsAlike(char a, char b)
	{
		if (a == b)
		{
			return true;
		}
		char pa = Pinyin.Initial(a);
		char pb = Pinyin.Initial(b);
		if (pa == '\0' || pb == '\0')
		{
			return false;
		}
		if (FuzzyInitialGroups.Any((char[] g) => g.Contains(pa) && g.Contains(pb)))
		{
			return true;
		}
		string text = Pinyin.Full(a);
		string text2 = Pinyin.Full(b);
		if (text.Length > 0 && text == text2)
		{
			return true;
		}
		if (text.Length > 0 && text.Length == text2.Length && text.Zip(text2).Count(((char First, char Second) p) => p.First != p.Second) <= 1)
		{
			return true;
		}
		if (text.Length > 0 && (text.StartsWith(text2, StringComparison.Ordinal) || text2.StartsWith(text, StringComparison.Ordinal)))
		{
			return true;
		}
		return false;
	}

	public static bool LooksLikeMaskedName(string? name, string? show)
	{
		char[] array = CjkOnly(PureName(show)).ToCharArray();
		if (array.Length < 2)
		{
			return false;
		}
		string text = Unmask(name ?? "");
		List<char> list = new List<char>();
		string text2 = text;
		foreach (char c in text2)
		{
			if (c <= '\u007f' && char.IsLetter(c))
			{
				list.Add(char.ToLowerInvariant(c));
			}
			else if (IsCjk(c))
			{
				list.Add(c);
			}
		}
		if (list.Count == 0)
		{
			return false;
		}
		if (list.Count > array.Length * 2 + 1)
		{
			return false;
		}
		HashSet<int> hashSet = new HashSet<int>();
		int num = 0;
		foreach (char item in list)
		{
			for (int j = 0; j < array.Length; j++)
			{
				if (hashSet.Contains(j))
				{
					continue;
				}
				bool num2;
				if (item > '\u007f')
				{
					if (item == array[j])
					{
						goto IL_0142;
					}
					num2 = SoundsAlike(item, array[j]);
				}
				else
				{
					num2 = Pinyin.Initial(array[j]) == item;
				}
				if (!num2)
				{
					continue;
				}
				goto IL_0142;
				IL_0142:
				hashSet.Add(j);
				num++;
				break;
			}
		}
		int num3 = Math.Max(2, (int)Math.Ceiling((double)array.Length * 0.7));
		if (num < num3)
		{
			return false;
		}
		int num4 = list.Count - num;
		return num4 <= Math.Max(1, array.Length / 2);
	}

	public static int? NameAffinity(string? inner, string? show)
	{
		string s = PureName(show);
		string wantCn = CjkOnly(s);
		if (wantCn.Length < 2)
		{
			return null;
		}
		string text = Unmask(inner ?? "");
		bool flag = text != inner;
		string text2 = Key(text);
		string text3 = CjkOnly(text2);
		string text4 = new string(text2.Where((char c2) => c2 <= '\u007f').ToArray());
		if (text3.Length == 0 && text4.Length == 0)
		{
			return null;
		}
		bool flag2 = Regex.IsMatch(text, "[丨\\-_ ·|/｜—…【】（）()\\[\\]]");
		if (text3 == wantCn && text4.Length == 0)
		{
			int value = ((!flag) ? (flag2 ? 88 : 100) : (flag2 ? 82 : 90));
			return value;
		}
		if (text3.Contains(wantCn) || wantCn.Contains(text3))
		{
			if (text4.Length == 0)
			{
				return flag2 ? 84 : 92;
			}
			return flag2 ? 70 : 76;
		}
		if (flag && (text3.Contains(wantCn) || wantCn.Contains(text3)))
		{
			return flag2 ? 68 : 74;
		}
		if (text3.Length > 0 && text3[0] == wantCn[0])
		{
			char c = text3[text3.Length - 1];
			string text5 = wantCn;
			if (c == text5[text5.Length - 1] && Math.Abs(text3.Length - wantCn.Length) <= 2)
			{
				return flag2 ? 60 : 66;
			}
		}
		string text6 = Pinyin.Initials(wantCn);
		if (text6.Length > 0 && text4 == text6)
		{
			return flag2 ? 50 : 56;
		}
		if (text3.Length >= 2 && wantCn.Length - text3.Length <= 2 && text3.Zip(wantCn).All(((char First, char Second) p) => p.First == p.Second))
		{
			return flag2 ? 40 : 46;
		}
		int num = text3.Count((char ch) => wantCn.Contains(ch));
		if (num >= Math.Max(2, wantCn.Length - 1))
		{
			return flag2 ? 30 : 36;
		}
		if (LooksLikeMaskedName(inner, show))
		{
			return flag2 ? 22 : 28;
		}
		return null;
	}

	public static bool BelongsToShow(string? fileName, string? show, IEnumerable<string>? otherShows = null)
	{
		string text = CjkOnly(fileName);
		foreach (string item in otherShows ?? Enumerable.Empty<string>())
		{
			string text2 = CjkOnly(item);
			if (text2.Length >= 2 && text.Contains(text2, StringComparison.Ordinal))
			{
				return false;
			}
		}
		string text3 = CjkOnly(PureName(show));
		if (text3.Length < 2)
		{
			return true;
		}
		string text4 = fileName ?? "";
		string[] noiseWords = NoiseWords;
		foreach (string oldValue in noiseWords)
		{
			text4 = text4.Replace(oldValue, "");
		}
		string text5 = CjkOnly(text4);
		if (text5.Length == 0)
		{
			string text6 = new string((from c in text4.ToLowerInvariant()
				where c <= '\u007f' && (char.IsLetterOrDigit(c) || c == ' ')
				select c).ToArray());
			return text6.Length >= 3 && Regex.IsMatch(text4, "(19|20)\\d{2}");
		}
		if (text5.Contains(text3, StringComparison.Ordinal) && text5.Length <= text3.Length * 2 + 1)
		{
			int num = text5.Length - text3.Length;
			if (num <= Math.Max(1, text3.Length / 2))
			{
				return true;
			}
		}
		return false;
	}

	public static bool HasEvidence(string? fileName, string? show, bool outerConfirmed)
	{
		string text = CjkOnly(PureName(show));
		if (text.Length < 2)
		{
			return true;
		}
		if (BelongsToShow(fileName, show))
		{
			return true;
		}
		if (LooksLikeMaskedName(fileName, show))
		{
			return true;
		}
		string text2 = CjkOnly(fileName);
		if (text2.Length == 0)
		{
			return outerConfirmed;
		}
		return false;
	}

	public static bool IsMultiShowBundle(string? title)
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return false;
		}
		List<string> source = (from p in Regex.Split(title, "[#|｜:：]|\\s{3,}|uc[：:]|::")
			select p.Trim() into p
			where p.Length > 0
			select p).ToList();
		int num = Enumerable.Count(source, (string p) => Regex.IsMatch(p, "\\d{1,4}\\s*[集话]") && CjkOnly(p).Length >= 2);
		if (num >= 2)
		{
			return true;
		}
		return Regex.Matches(title, "更新至").Count > 1;
	}

	public static bool IsBundlePack(string? title)
	{
		string text = title ?? "";
		if (text.Length == 0)
		{
			return false;
		}
		if (IsMultiShowBundle(text))
		{
			return true;
		}
		string[] array = new string[3] { "合集", "打包", "全本" };
		foreach (string value in array)
		{
			if (text.Contains(value))
			{
				return true;
			}
		}
		if (Regex.IsMatch(text, "全\\s*\\d{1,2}\\s*季|\\d+\\s*[-~]\\s*\\d+\\s*部"))
		{
			return true;
		}
		if (text.Split("更新至").Length - 1 >= 2)
		{
			return true;
		}
		if (Regex.Matches(text, "[\\u4e00-\\u9fa5]{2,}\\s*\\(\\s*(19|20)\\d{2}\\s*\\)").Count >= 2)
		{
			return true;
		}
		return false;
	}

	public static bool LooksLikeFullPack(string? title)
	{
		string text = title ?? "";
		if (text.Contains("合集") || text.Contains("全集") || text.Contains("全本"))
		{
			return true;
		}
		return Regex.IsMatch(text, "全\\s*\\d{1,4}\\s*[集话]|\\d{1,4}\\s*集全");
	}

	public static int MaxEpisode(string? title)
	{
		if (string.IsNullOrWhiteSpace(title))
		{
			return 0;
		}
		string t = title;
		List<int> candidates = new List<int>();
		Collect("更新至\\s*(\\d{1,4})");
		Collect("更\\s*至\\s*(\\d{1,4})");
		Collect("第\\s*(\\d{1,4})\\s*[集话]");
		Collect("(?<![0-9A-Za-z])EP?\\s*(\\d{1,4})(?![0-9])");
		Collect("[Ss]\\d{1,2}\\s*[Ee](\\d{1,4})");
		Collect("全\\s*(\\d{1,4})\\s*[集话]");
		Collect("(\\d{1,4})\\s*[集话]");
		foreach (Match item in Regex.Matches(t, "(?<![0-9])(\\d{1,3})\\s*[-~～]\\s*(\\d{1,3})(?![0-9])"))
		{
			if (int.TryParse(item.Groups[1].Value, out var result) && int.TryParse(item.Groups[2].Value, out var result2))
			{
				int num = item.Index + item.Length;
				string text = ((num < t.Length) ? t[num].ToString() : "");
				if (!(text == "季") && !(text == "部") && result2 > result && result2 - result < 200 && result > 0)
				{
					candidates.Add(result2);
				}
			}
		}
		return candidates.Where((int v) => v > 0 && v < 3000 && !EpisodeBlacklist.Contains(v)).DefaultIfEmpty(0).Max();
		void Collect(string pattern, int group = 1)
		{
			foreach (Match item2 in Regex.Matches(t, pattern))
			{
				if (item2.Groups[group].Success && int.TryParse(item2.Groups[group].Value, out var result3))
				{
					candidates.Add(result3);
				}
			}
		}
	}

	public static bool IsVideo(string? name)
	{
		return !string.IsNullOrEmpty(name) && VideoExts.Contains(Ext(name));
	}

	public static bool IsArchive(string? name)
	{
		return !string.IsNullOrEmpty(name) && ArchiveExts.Contains(Ext(name));
	}

	public static bool IsJunk(string? name, bool skipArchives = true)
	{
		if (string.IsNullOrWhiteSpace(name))
		{
			return false;
		}
		string value = Ext(name);
		if (JunkExts.Contains(value))
		{
			return true;
		}
		if (skipArchives && IsArchive(name))
		{
			return true;
		}
		string text = name.ToLowerInvariant();
		return text.Contains("盘搜") || text.Contains("汁源") || text.Contains("公众号") || text.Contains("加群") || text.Contains("广告");
	}

	public static string PartTag(string? fileName)
	{
		string text = Stem(fileName);
		string text2 = text.ToLowerInvariant();
		(string, string)[] array = new (string, string)[6]
		{
			("上集", "上"),
			("下集", "下"),
			("前篇", "前篇"),
			("后篇", "后篇"),
			("part a", "上"),
			("part b", "下")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (value, result) = array[i];
			if (text2.Contains(value))
			{
				return result;
			}
		}
		string[] array2 = new string[3] { "\\b(cd|part|pt|disc|disk)[-_ .]?(\\d{1,2})\\b", "第\\s*(\\d{1,2})\\s*[部集]", "\\b(\\d{1,2})\\s*[部集]" };
		foreach (string pattern in array2)
		{
			Match match = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
			if (match.Success)
			{
				Group obj = ((match.Groups.Count > 2) ? match.Groups[2] : match.Groups[1]);
				if (obj.Success)
				{
					return obj.Value;
				}
			}
		}
		Match match2 = Regex.Match(text, "(?:^|[ ._-])(\\d{1,2})$");
		if (match2.Success && int.TryParse(match2.Groups[1].Value, out var result2) && result2 > 0 && (result2 < 1900 || result2 > 2099))
		{
			return result2.ToString();
		}
		return "";
	}

	public static string CleanPartTag(string? fileName)
	{
		string input = Stem(fileName);
		input = Regex.Replace(input, "\\s*\\(\\d{1,2}\\)\\s*$", "");
		return PartTag(input + ".mkv");
	}

	public static int? MovieYear(string? fileName)
	{
		string input = Stem(fileName);
		MatchCollection matchCollection = Regex.Matches(input, "(?<![0-9])(19[0-9]{2}|20[0-9]{2})(?![0-9])");
		if (matchCollection.Count == 0)
		{
			return null;
		}
		int result;
		return int.TryParse(matchCollection[matchCollection.Count - 1].Groups[1].Value, out result) ? new int?(result) : ((int?)null);
	}

	public static string StripMetaTags(string? raw)
	{
		string input = (raw ?? "").Trim();
		input = Regex.Replace(input, "\\s*\\{tmdb-?\\d+\\}\\s*$", "");
		input = Regex.Replace(input, "\\s*\\{tvdb-?\\d+\\}\\s*$", "");
		input = Regex.Replace(input, "\\s*\\{imdb-?[A-Za-z0-9]+\\}\\s*$", "");
		input = Regex.Replace(input, "\\s*\\{[A-Za-z]+-?[A-Za-z0-9]*\\}\\s*$", "");
		return input.Trim();
	}

	public static string UniqueName(string baseName, IEnumerable<string> taken)
	{
		HashSet<string> hashSet = new HashSet<string>(taken ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
		if (!hashSet.Contains(baseName))
		{
			return baseName;
		}
		int num = baseName.LastIndexOf('.');
		string text = ((num > 0 && num < baseName.Length - 1) ? baseName.Substring(num + 1) : "");
		string value = ((text.Length > 0) ? baseName.Substring(0, num) : baseName);
		for (int i = 2; i <= 99; i++)
		{
			string text2 = ((text.Length == 0) ? $"{value} ({i})" : $"{value} ({i}).{text}");
			if (!hashSet.Contains(text2))
			{
				return text2;
			}
		}
		return baseName;
	}

	public static string UniqueIn(string name, IEnumerable<string> taken)
	{
		HashSet<string> hashSet = new HashSet<string>(taken ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
		if (!hashSet.Contains(name))
		{
			return name;
		}
		string text = Path.GetExtension(name).TrimStart('.');
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name);
		for (int i = 2; i <= 99; i++)
		{
			string text2 = ((text.Length == 0) ? $"{fileNameWithoutExtension} ({i})" : $"{fileNameWithoutExtension} ({i}).{text}");
			if (!hashSet.Contains(text2))
			{
				return text2;
			}
		}
		return name;
	}

	public static bool IsSidecarExtension(string? ext)
	{
		switch ((ext ?? "").Trim().TrimStart('.').ToLowerInvariant())
		{
		case "sup":
		case "ass":
		case "ssa":
		case "srt":
		case "vtt":
		case "sub":
		case "idx":
		case "smi":
		case "ttml":
		case "dfxp":
			return true;
		default:
			return false;
		}
	}

	public static string? SidecarTargetName(string subFileName, string videoOldName, string videoNewName)
	{
		string text = Path.GetExtension(subFileName).TrimStart('.');
		if (!IsSidecarExtension(text))
		{
			return null;
		}
		string text2 = Path.GetFileNameWithoutExtension(subFileName).Trim();
		string text3 = Path.GetFileNameWithoutExtension(videoOldName).Trim();
		string text4 = Path.GetFileNameWithoutExtension(videoNewName).Trim();
		if (text4.Length == 0)
		{
			return null;
		}
		string text5;
		if (string.Equals(text2, text3, StringComparison.OrdinalIgnoreCase))
		{
			text5 = "";
		}
		else
		{
			if (!text2.StartsWith(text3, StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			text5 = text2.Substring(text3.Length);
		}
		return text4 + text5 + "." + text;
	}

	public static string SeriesFileName(string show, int season, int episode, string ext)
	{
		int value = Math.Max(1, season);
		int value2 = Math.Max(0, episode);
		string text = $"{show} s{value:D2}e{value2:D2}";
		return string.IsNullOrEmpty(ext) ? text : (text + "." + ext.TrimStart('.'));
	}

	public static string MovieFileName(string title, string part, string ext)
	{
		string text = (string.IsNullOrWhiteSpace(part) ? title : (title + " " + part));
		return string.IsNullOrEmpty(ext) ? text : (text + "." + ext.TrimStart('.'));
	}

	public static int EpisodeProgress(string? hint)
	{
		string text = (hint ?? "").Trim();
		if (text.Length == 0)
		{
			return 0;
		}
		bool flag = text.Contains("全") && !text.Contains("更新");
		Match match = Regex.Match(text, "\\d+");
		if (!match.Success)
		{
			return 0;
		}
		int num = (int.TryParse(match.Value, out var result) ? result : 0);
		return (!flag) ? num : 0;
	}

	public static int QualityRank(string? fileName)
	{
		string text = (fileName ?? "").ToLowerInvariant();
		if (text.Contains("2160") || text.Contains("4k") || text.Contains("uhd") || text.Contains("臻彩"))
		{
			return 4;
		}
		if (text.Contains("1080"))
		{
			return 3;
		}
		if (text.Contains("720"))
		{
			return 2;
		}
		if (text.Contains("hdr") || text.Contains("remux"))
		{
			return 4;
		}
		return 1;
	}

	public static string QualitySuffix(string? fileName)
	{
		return "";
	}

	public static Filter CreateFilter(EpisodePick? pick, int maxEpisode = 0)
	{
		Filter filter = new Filter
		{
			MaxEpisode = maxEpisode
		};
		if (pick == null || pick.WantsAll)
		{
			return filter;
		}
		filter.HasPick = true;
		filter.Season = pick.Season;
		filter.Wants = pick.Contains;
		return filter;
	}
}
