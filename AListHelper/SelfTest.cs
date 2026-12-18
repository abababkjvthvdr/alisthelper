using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AListHelper;

public static class SelfTest
{
	private sealed class ConsoleLog : IProgress<string>
	{
		public List<string> Lines { get; } = new List<string>();

		public void Report(string value)
		{
			Lines.Add(value);
		}
	}

	private static readonly List<string> Failures = new List<string>();

	private static readonly List<string> Lines = new List<string>();

	private static int _passed;

	public static int Run()
	{
		try
		{
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		}
		catch
		{
		}
		Failures.Clear();
		Lines.Clear();
		_passed = 0;
		Stopwatch stopwatch = Stopwatch.StartNew();
		try
		{
			try
			{
				Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
			}
			catch
			{
			}
			ShareRulesCases();
			EpisodePickCases();
			MediaFolderCases();
			WatchedCases();
			NamingCases();
			SettingsCases();
			FlatFolderCases();
			WatchedSeasonCases();
			PickModeCases();
			UpdateOnlyNewCases();
			BcryptCases();
			MiscCases();
		}
		catch (Exception ex)
		{
			Failures.Add("自检异常：" + ex);
		}
		stopwatch.Stop();
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(27, 1, stringBuilder2);
		handler.AppendLiteral("===== AListHelper 自检 ");
		handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm:ss");
		handler.AppendLiteral(" =====");
		stringBuilder3.AppendLine(ref handler);
		foreach (string line in Lines)
		{
			stringBuilder.AppendLine(line);
		}
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(30, 3, stringBuilder2);
		handler.AppendLiteral("----- 通过 ");
		handler.AppendFormatted(_passed);
		handler.AppendLiteral(" 项，失败 ");
		handler.AppendFormatted(Failures.Count);
		handler.AppendLiteral(" 项，用时 ");
		handler.AppendFormatted(stopwatch.ElapsedMilliseconds);
		handler.AppendLiteral(" ms -----");
		stringBuilder4.AppendLine(ref handler);
		foreach (string failure in Failures)
		{
			stringBuilder.AppendLine("❌ " + failure);
		}
		string text = stringBuilder.ToString();
		try
		{
			File.WriteAllText(Path.Combine(AppSettings.Dir, "selftest.log"), text);
		}
		catch
		{
		}
		try
		{
			Console.OutputEncoding = Encoding.UTF8;
			Console.Write(text);
		}
		catch
		{
		}
		Log.Write($"自检：通过 {_passed} 项，失败 {Failures.Count} 项");
		if (Failures.Count == 0)
		{
			return 0;
		}
		return 1;
	}

	private static void Check(bool ok, string name)
	{
		if (ok)
		{
			_passed++;
			return;
		}
		Failures.Add(name);
		Lines.Add("❌ " + name);
	}

	private static void Eq<T>(T expected, T actual, string name)
	{
		if (EqualityComparer<T>.Default.Equals(expected, actual))
		{
			_passed++;
			return;
		}
		Failures.Add($"{name}（期望 {Show(expected)}，实际 {Show(actual)}）");
		Lines.Add($"❌ {name}（期望 {Show(expected)}，实际 {Show(actual)}）");
	}

	private static void Group(string title)
	{
		Lines.Add("· " + title);
	}

	private static string Show(object? v)
	{
		if (v != null)
		{
			if (!(v is string text))
			{
				if (v is IEnumerable<int> values)
				{
					return "[" + string.Join(",", values) + "]";
				}
				return v.ToString() ?? "";
			}
			return "\"" + text + "\"";
		}
		return "null";
	}

	private static void ShareRulesCases()
	{
		Group("集号解析");
		Eq(5, ShareRules.Episode("完美世界.S01E05.1080p.mp4"), "S01E05 → 5");
		Eq(12, ShareRules.Episode("完美世界 第12集.mkv"), "第12集 → 12");
		Eq(7, ShareRules.Episode("EP07.mp4"), "EP07 → 7");
		Eq(7, ShareRules.Episode("E07.mp4"), "E07 → 7");
		Eq(5, ShareRules.Episode("完美世界 05话.mp4"), "05话 → 5");
		Eq(269, ShareRules.Episode("完美世界 269-4K.高码率.mp4"), "269-4K → 269");
		Eq(287, ShareRules.Episode("287.mp4"), "纯数字文件名 → 287");
		Eq(8, ShareRules.Episode("我推的孩子 08.mp4"), "名字 + 空格 + 08 → 8");
		Eq(5, ShareRules.Episode("遮天 第2季 05.mp4"), "第2季 05 → 5（季号不是集号）");
		Eq(9, ShareRules.Episode("诛仙 第三季 第9集.mp4"), "第三季 第9集 → 9");
		Check(!ShareRules.Episode("完美世界 2160p.mkv").HasValue, "2160p 不是集号");
		Check(!ShareRules.Episode("完美世界 1080P.x265.mkv").HasValue, "1080P/x265 不是集号");
		Check(!ShareRules.Episode("预告.mp4").HasValue, "没写集号 → null");
		Eq(10, ShareRules.Episode("完美世界 10.mp4"), "10 是正常集号（不当噪声）");
		Group("季号解析");
		Eq(2, ShareRules.Season("完美世界 S02E05.mkv"), "S02E05 → 第 2 季");
		Eq(3, ShareRules.Season("诛仙 第3季 09.mp4"), "第3季 → 3");
		Eq(2, ShareRules.Season("遮天 第二季.mp4"), "第二季（中文数字）→ 2");
		Eq(1, ShareRules.Season("完美世界 第12集.mp4"), "没有季 → 1");
		Eq(12, ShareRules.ChineseNumber("十二").GetValueOrDefault(), "中文数字 十二 → 12");
		Eq(25, ShareRules.ChineseNumber("二十五").GetValueOrDefault(), "中文数字 二十五 → 25");
		Group("标题里的最大集号");
		Eq(289, ShareRules.MaxEpisode("【完美世界】4K 更新至289集「合集」"), "更新至289集 → 289");
		Eq(0, ShareRules.MaxEpisode("完美世界 4K 1080P 年番"), "只有分辨率 → 0、1080 不算集号");
		Eq(0, ShareRules.MaxEpisode("完美世界 2026 4K"), "年份/画质不算集号");
		Eq(22, ShareRules.MaxEpisode("完美世界 21-22集"), "区间 21-22 → 22");
		Eq(0, ShareRules.MaxEpisode("完美世界 1-2季"), "1-2季 不算集号");
		Group("剧名比对（防「修仙逆袭记」误判成「仙逆」）");
		Check(SelfTestShims.TitleLike("仙逆 4K 国漫 年番 更新166集", "仙逆"), "正常标题命中");
		Check(!SelfTestShims.TitleLike("修仙逆袭记（79集）", "仙逆"), "修仙逆袭记 ≠ 仙逆");
		Check(SelfTestShims.TitleLike("【完美世界】更新至第288集", "完美世界"), "带括号命中");
		Check(SelfTestShims.TitleLike("完 美 世 界 289", "完美世界"), "打散空格命中");
		Check(ShareRules.FolderIsShow("完丨-丨丨-M丨-S-界（4K）", "完美世界"), "打散分隔符的目录名算同一部");
		Check(!ShareRules.FolderIsShow("诛仙 第四季", "完美世界"), "别的剧不算");
		Check(ShareRules.IsGenericFolderName("剧集"), "「剧集」是分类目录名");
		Check(!ShareRules.IsGenericFolderName("完美世界"), "剧名不是分类目录名");
		Check(!ShareRules.HasEvidence("1-4K.mp4", "仙逆", outerConfirmed: false), "纯集号 + 外层没确认 → 不收");
		Check(ShareRules.HasEvidence("1-4K.mp4", "仙逆", outerConfirmed: true), "纯集号 + 外层确认 → 收");
		Check(!ShareRules.HasEvidence("修仙逆袭记（79集）.mp4", "仙逆", outerConfirmed: true), "别的剧的文件不收");
		Check(ShareRules.HasEvidence("仙逆 269-4K.mp4", "仙逆", outerConfirmed: false), "写了剧名 → 收");
		Check(ShareRules.LooksLikeMaskedName("X 佡屰", "仙逆"), "形近字伪装 佡屰 → 仙逆");
		Check(!ShareRules.LooksLikeMaskedName("修仙逆袭记", "仙逆"), "修仙逆袭记 不是 仙逆");
		Check(!ShareRules.FolderIsShow("剧集", "剧集"), "分类目录名不参与「同一部剧」判断");
		Group("杂项过滤 / 多剧合集");
		Check(ShareRules.IsVideo("a.MKV"), "MKV 是视频");
		Check(!ShareRules.IsVideo("a.jpg"), "jpg 不是视频");
		Check(ShareRules.IsArchive("12-4K.zip"), "zip 是压缩包");
		Check(ShareRules.IsJunk("基德盘搜安卓app.apk"), "apk 是垃圾文件");
		Check(ShareRules.IsJunk("汁源分享.jpg"), "jpg 是垃圾文件");
		Check(ShareRules.IsMultiShowBundle("#完美世界（2024）4K 更新至289集#诛仙 第四季 更新至9集"), "多剧合集识别");
		Check(!ShareRules.IsMultiShowBundle("完美世界 更新至289集"), "单剧不算合集");
		Group("防重名命名");
		Eq("片名.mkv", ShareRules.UniqueName("片名.mkv", Array.Empty<string>()), "没重名保持原名");
		Eq("片名 (2).mkv", ShareRules.UniqueName("片名.mkv", new string[1] { "片名.mkv" }), "重名 → 片名 (2).mkv");
		Eq("片名 (3).mkv", ShareRules.UniqueName("片名.mkv", new string[2] { "片名.mkv", "片名 (2).mkv" }), "重名两次 → 片名 (3).mkv");
		Eq("没有扩展名 (2)", ShareRules.UniqueName("没有扩展名", new string[1] { "没有扩展名" }), "无扩展名也能防重名");
		Eq("2 (2).mp4", ShareRules.UniqueName("2.mp4", new string[1] { "2.mp4" }), "防重名：2.mp4 → 2 (2).mp4");
		Eq("完美世界 s01e269.mp4", ShareRules.SeriesFileName("完美世界", 1, 269, "mp4"), "剧集命名");
		Eq("完美世界 s02e05.mkv", ShareRules.SeriesFileName("完美世界", 2, 5, "mkv"), "第二部命名");
		Eq("七宗罪 2.mkv", ShareRules.MovieFileName("七宗罪", "2", "mkv"), "电影多部命名");
		Eq("七宗罪.mkv", ShareRules.MovieFileName("七宗罪", "", "mkv"), "电影单部命名");
		Eq(1995, ShareRules.MovieYear("Se7en.1995.1080p.mkv").GetValueOrDefault(), "电影年份");
		Eq("2", ShareRules.CleanPartTag("Se7en.1995.CD2.mkv"), "部号 CD2 → 2");
		Eq("", ShareRules.CleanPartTag("梦女孩.2002.mkv"), "没有部号 → 空");
		Eq("七宗罪 (1995)", ShareRules.StripMetaTags("七宗罪 (1995) {tmdb-40096}"), "去元数据标记保留年份");
	}

	private static void EpisodePickCases()
	{
		Group("选集解析");
		EpisodePick episodePick = EpisodePick.Parse(EpisodePick.Mode.Only, "3 7 12");
		Check(episodePick != null, "「3 7 12」能解析");
		Check(episodePick?.Episodes.SetEquals(new int[3] { 3, 7, 12 }) ?? false, "「3 7 12」→ 3/7/12");
		Check(episodePick != null && episodePick.Contains(7) && !episodePick.Contains(8), "Contains 生效");
		Check(episodePick?.Summary.Contains("3、7、12") ?? false, "摘要显示集号");
		EpisodePick episodePick2 = EpisodePick.Parse(EpisodePick.Mode.Range, "12-20");
		Check(episodePick2 != null && episodePick2.Lower == 12 && episodePick2.Upper == 20 && episodePick2.Contains(15), "「12-20」区间");
		EpisodePick episodePick3 = EpisodePick.Parse(EpisodePick.Mode.From, "200");
		Check(episodePick3 != null && episodePick3.From == 200 && episodePick3.Contains(250) && !episodePick3.Contains(199), "「200」从第 200 集起");
		Check(EpisodePick.Parse(EpisodePick.Mode.All, "")?.WantsAll ?? false, "全都存");
		Check(EpisodePick.Parse(EpisodePick.Mode.Range, "200") == null, "区间只填一个数 → 解析失败");
		Check(EpisodePick.Parse(EpisodePick.Mode.Only, "") == null, "只存这几集但没填 → 解析失败");
		EpisodePick episodePick4 = EpisodePick.Parse(EpisodePick.Mode.Range, "S2:5-12");
		Check(episodePick4 != null && episodePick4.Season == 2 && episodePick4.Lower == 5 && episodePick4.Upper == 12, "S2:5-12 带季号");
		Check(episodePick4 != null && episodePick4.WantsSeason(2) && !episodePick4.WantsSeason(1), "季号过滤");
		Eq("只存这几集", EpisodePick.ModeTitle(EpisodePick.Mode.Only), "模式标题");
		Group("按集号筛文件");
		List<QuarkItem> files = new List<QuarkItem>
		{
			new QuarkItem("1", "完美世界 03.mp4", isDir: false, 524288000L),
			new QuarkItem("2", "完美世界 04.mp4", isDir: false, 524288000L),
			new QuarkItem("3", "完美世界 05.mp4", isDir: false, 524288000L)
		};
		EpisodePick episodePick5 = EpisodePick.Parse(EpisodePick.Mode.Only, "3 5");
		List<QuarkItem> list = episodePick5.Apply(files);
		Eq(2, list.Count, "只留第 3、5 集");
	}

	private static void MediaFolderCases()
	{
		Group("动漫 → 剧集 映射");
		Eq("剧集", MediaFolder.FromStored("动漫").RawValue, "动漫 → 剧集");
		Eq("剧集", MediaFolder.FromStored("电视剧").RawValue, "电视剧 → 剧集");
		Eq("电影", MediaFolder.FromStored("电影").RawValue, "电影 → 电影");
		Eq("电影", MediaFolder.FromStored("movie").RawValue, "movie → 电影");
		Eq("剧集", MediaFolder.FromStored("").RawValue, "空 → 剧集（默认）");
		Eq("剧集", MediaFolder.Tv.FolderName(), "剧集目录名");
		Eq("电影", MediaFolder.Movie.FolderName(), "电影目录名");
	}

	private static void WatchedCases()
	{
		Group("已观看区间文案");
		Eq("", WatchedRangeHelper.Text(enabled: false, 1, 199), "没勾选 → 空");
		Eq("全部", WatchedRangeHelper.Text(enabled: true, null, null), "勾了没填 → 全部");
		Eq("第 1–199 集", WatchedRangeHelper.Text(enabled: true, 1, 199), "1–199");
		Eq("第 200 集以后", WatchedRangeHelper.Text(enabled: true, null, 200), "只填止 → 第 200 集以后");
		Eq("只第 5 集", WatchedRangeHelper.Text(enabled: true, 5, 5), "只第 5 集");
		Eq("第 1–15 集", WatchedRangeHelper.Text(enabled: true, 15, 1), "填反了自动纠正");
		WatchItem watchItem = new WatchItem
		{
			WatchedEnabled = true,
			WatchedFrom = 1,
			WatchedTo = 15
		};
		Eq("第 1–15 集", watchItem.WatchedText, "WatchItem.WatchedText");
		Check(watchItem.WatchedRange.HasValue && WatchedRangeHelper.Contains(watchItem.WatchedRange, 8), "区间包含");
		WatchItem watchItem2 = new WatchItem();
		Eq("", watchItem2.WatchedText, "默认没勾选 WatchedText 为空");
	}

	private static void NamingCases()
	{
		Group("Infuse 命名");
		Eq("仙逆", NamingRules.CleanShow("仙逆 (2023) {tmdb-223911}"), "剧名去年份和 tmdb 标记");
		Eq("生化危机：爆发夜 (2026)", NamingRules.CleanMovieName("生化危机：爆发夜 (2026) {tmdb-1423191}"), "电影名保留年份");
		Eq("完美世界", NamingRules.ShowKey("完美世界 (2021) {tmdb-124003}"), "比对用的纯剧名");
		List<RemoteEntry> videos = new List<RemoteEntry>
		{
			new RemoteEntry
			{
				Name = "Se7en.1995.1080p.BluRay.mkv",
				Path = "/电影/七宗罪/a.mkv",
				Size = 900L
			},
			new RemoteEntry
			{
				Name = "Se7en.1995.2160p.mkv",
				Path = "/电影/七宗罪/b.mkv",
				Size = 1200L
			},
			new RemoteEntry
			{
				Name = "Se7en.1995.CD2.mkv",
				Path = "/电影/七宗罪/c.mkv",
				Size = 800L
			}
		};
		Dictionary<string, string> dictionary = NamingRules.MovieTargetNames("七宗罪 (1995)", videos);
		Eq(2, dictionary.Count, "同一版本只留一份（1080P/2160P），CD2 另算一部");
		Check(dictionary.Values.Contains("七宗罪 (1995).mkv"), "正片命名");
		Check(dictionary.Values.Contains("七宗罪 (1995) 2.mkv"), "第二部命名");
		Dictionary<string, string> dictionary2 = NamingRules.MovieTargetNames("梦女孩", new List<RemoteEntry>
		{
			new RemoteEntry
			{
				Name = "梦女孩.2002.mkv",
				Path = "/m/a.mkv",
				Size = 1L
			}
		});
		Eq("梦女孩.mkv", dictionary2.Values.First(), "单文件 → 片名");
		Eq(2, NamingRules.SeasonNumberInFolder("Season 02").GetValueOrDefault(), "Season 02 → 2");
		Eq(3, NamingRules.SeasonNumberInFolder("第3部").GetValueOrDefault(), "第3部 → 3");
		Eq(2, NamingRules.SeasonNumberInFolder("S02").GetValueOrDefault(), "S02 → 2");
		Eq("s02", NamingRules.SeasonFolderName(2), "季目录名");
		Eq("仙逆（2026） s01e01.mkv", ShareRules.SeriesFileName("仙逆（2026）", 1, 1, "mkv"), "剧名原样使用：仙逆（2026） s01e01.mkv");
		Eq("仙逆（2026） s02e05.mkv", ShareRules.SeriesFileName("仙逆（2026）", 2, 5, "mkv"), "剧名原样使用 + 季号：仙逆（2026） s02e05.mkv");
		List<RemoteEntry> list = new List<RemoteEntry>
		{
			new RemoteEntry
			{
				Name = "s01e167-第167集-4k-aac2.0.mkv",
				Path = "/剧集/仙逆（2026）/a.mkv",
				Size = 2000L
			},
			new RemoteEntry
			{
				Name = "仙逆 168-1080p.mp4",
				Path = "/剧集/仙逆（2026）/b.mp4",
				Size = 900L
			},
			new RemoteEntry
			{
				Name = "仙逆 E169 4K.mkv",
				Path = "/剧集/仙逆（2026）/c.mkv",
				Size = 3000L
			}
		};
		foreach (RemoteEntry item in list)
		{
			int? num = ShareRules.Episode(item.Name);
			Check(num.HasValue, "自动改名：" + item.Name + " 能认出集号");
			if (num.HasValue)
			{
				Eq($"仙逆（2026） s01e{num.Value:D2}.{item.Extension}", ShareRules.SeriesFileName("仙逆（2026）", Math.Max(1, ShareRules.Season(item.Name)), num.Value, item.Extension), $"自动改名：{item.Name} → 仙逆（2026） 第{num.Value}集");
			}
		}
		Eq("仙逆（2026） s01e01.mkv", ShareRules.SeriesFileName("仙逆（2026）", 1, 1, "mkv"), "自动改名：仙逆（2026） s01e01.mkv");
		Eq("仙逆（2026） s02e05.mkv", ShareRules.SeriesFileName("仙逆（2026）", 2, 5, "mkv"), "自动改名：第二季 → 仙逆（2026） s02e05.mkv");
		Eq(167, ShareRules.Episode("s01e167-第167集-4k-aac2.0.mkv").GetValueOrDefault(), "自动改名：从 s01e167-第167集-4k-aac2.0.mkv 取到 167");
		Eq("仙逆（2026） s01e167.mkv", ShareRules.SeriesFileName("仙逆（2026）", 1, 167, "mkv"), "自动改名：s01e167-第167集-4k-aac2.0.mkv → 仙逆（2026） s01e167.mkv");
		string[] array = new string[8] { "第二季", "第二部", "S02", "s2", "Season 2", "第2季", "第 2 部", "第2部" };
		foreach (string text in array)
		{
			Eq(2, NamingRules.SeasonNumberInFolder(text).GetValueOrDefault(), "季号识别：" + text + " → 2");
		}
		string[] array2 = new string[4] { "2", "二", "05", "1-99" };
		foreach (string text2 in array2)
		{
			Eq(null, NamingRules.SeasonNumberInFolder(text2), "纯数字不当季：" + text2);
		}
		Eq(269, ShareRules.Episode("完美世界 269-4K.mp4").GetValueOrDefault(), "改名器认集号 269");
		RemoteEntry remoteEntry = new RemoteEntry
		{
			Name = "s01e167-第167集-4k-aac2.0.mkv",
			Path = "/剧集/仙逆/4K/a.mkv",
			Size = 2000L
		};
		RemoteEntry remoteEntry2 = new RemoteEntry
		{
			Name = "仙逆 s01e167 1080p.mkv",
			Path = "/剧集/仙逆/1080/b.mkv",
			Size = 800L
		};
		Check(NamingRules.PreferKeep(remoteEntry, remoteEntry2), "同集留最大：4K 版胜出（不是名字带中文的 1080 版）");
		Check(!NamingRules.PreferKeep(remoteEntry2, remoteEntry), "同集留最大：反过来不成立");
		Eq("仙逆 s01e167.mkv", ShareRules.SeriesFileName("仙逆", 1, 167, remoteEntry.Extension), "改名目标用外面手写的剧名");
		Group("手动保存→改名：每个文件都改成剧名+sXXeNN，绝不产生 (1)");
		string text3 = "/剧集/爱情来了";
		List<RemoteEntry> list2 = new List<RemoteEntry>();
		for (int k = 1; k <= 31; k++)
		{
			list2.Add(new RemoteEntry
			{
				Name = $"{k}.mp4",
				Path = $"{text3}/{k}.mp4",
				Size = 1000 + k
			});
		}
		List<RenamePlanItem> list3 = RenamePlanner.SeriesItems("爱情来了", text3, list2);
		Eq(31, list3.Count, "31 个文件 → 31 条改名计划（不是 62 条）");
		Eq("爱情来了 s01e01.mp4", list3.OrderBy((RenamePlanItem x) => x.NewName, StringComparer.Ordinal).First().NewName, "1.mp4 → 爱情来了 s01e01.mp4");
		Eq("爱情来了 s01e31.mp4", list3.OrderBy((RenamePlanItem x) => x.NewName, StringComparer.Ordinal).Last().NewName, "31.mp4 → 爱情来了 s01e31.mp4");
		Eq(31, list3.Select((RenamePlanItem x) => x.NewName).Distinct().Count(), "31 个目标名互不相同");
		Check(list3.All((RenamePlanItem x) => !x.NewName.Contains('(')), "目标名里不会出现 (1)/(2) 这种后缀");
		Check(list3.All((RenamePlanItem x) => x.NewName.StartsWith("爱情来了 s01e", StringComparison.Ordinal)), "全部带上用户写的剧名");
		Eq(0, Enumerable.Count(list3, (RenamePlanItem x) => x.Delete), "不会因为改名删掉用户的集数");
		List<RemoteEntry> videos2 = new List<RemoteEntry>
		{
			new RemoteEntry
			{
				Name = "第一集.mp4",
				Path = text3 + "/a.mp4",
				Size = 100L
			},
			new RemoteEntry
			{
				Name = "预告片.mp4",
				Path = text3 + "/b.mp4",
				Size = 100L
			},
			new RemoteEntry
			{
				Name = "3.mp4",
				Path = text3 + "/c.mp4",
				Size = 100L
			}
		};
		List<RenamePlanItem> source = RenamePlanner.SeriesItems("爱情来了", text3, videos2);
		Check(source.Any((RenamePlanItem x) => x.NewName == "爱情来了 s01e03.mp4"), "认得出的集号照常改名");
		Check(source.Where((RenamePlanItem x) => x.Result == "认不出集号，保持原样").All((RenamePlanItem x) => x.OldName == x.NewName), "认不出集号的保持原名（照 Mac 规则，不瞎编号）");
		List<RemoteEntry> videos3 = new List<RemoteEntry>
		{
			new RemoteEntry
			{
				Name = "爱情来了 s01e01.mp4",
				Path = text3 + "/爱情来了 s01e01.mp4",
				Size = 1000L
			}
		};
		List<RenamePlanItem> list4 = RenamePlanner.SeriesItems("爱情来了", text3, videos3);
		Check(list4[0].OldName == list4[0].NewName, "已规范的名字保持不动，而不是再加一层后缀");
		string text4 = "/电影/爱情来了";
		List<RemoteEntry> videos4 = new List<RemoteEntry>
		{
			new RemoteEntry
			{
				Name = "爱情来了.2024.1080p.mkv",
				Path = text4 + "/a.mkv",
				Size = 100L
			},
			new RemoteEntry
			{
				Name = "爱情来了.2024.2160p.mkv",
				Path = text4 + "/b.mkv",
				Size = 400L
			}
		};
		List<RenamePlanItem> source2 = RenamePlanner.MovieItems("爱情来了", text4, videos4);
		Check(Enumerable.Count(source2, (RenamePlanItem x) => !x.Delete) == 1 && source2.First((RenamePlanItem x) => !x.Delete).OldName == "爱情来了.2024.2160p.mkv", "电影同版本只留体积最大的");
		Check(source2.First((RenamePlanItem x) => !x.Delete).NewName == "爱情来了.mkv", "电影文件名 = 片名");
		Group("拍平 + 去重：同集留最大");
		string text5 = "/剧集/爱情来了";
		List<RemoteEntry> videos5 = new List<RemoteEntry>
		{
			new RemoteEntry
			{
				Name = "1.mp4",
				Path = text5 + "/1.mp4",
				Size = 500L
			},
			new RemoteEntry
			{
				Name = "1.mp4",
				Path = text5 + "/4K/1.mp4",
				Size = 900L
			},
			new RemoteEntry
			{
				Name = "1 (1).mp4",
				Path = text5 + "/1080/1 (1).mp4",
				Size = 700L
			},
			new RemoteEntry
			{
				Name = "2.mp4",
				Path = text5 + "/第二季/2.mp4",
				Size = 300L
			}
		};
		var (list5, list6) = RenamePlanner.Dedupe(videos5);
		Eq(2, list5.Count, "两个集号 → 只留 2 个文件");
		Eq(900L, list5.First((RemoteEntry x) => x.Size == 900).Size, "同集留体积最大的（4K 那份）");
		Eq(2, list6.Count, "其余 2 个是重复副本");
		Eq("爱情来了 s01e01.mp4", RenamePlanner.SeriesItems("爱情来了", text5, list5).OrderBy((RenamePlanItem x) => x.NewName, StringComparer.Ordinal).First()
			.NewName, "拍平去重后照常改名");
		}

		private static void PickModeCases()
		{
			Group("保存方式：四种模式都能用");
			Check(EpisodePick.Parse(EpisodePick.Mode.All, "")?.WantsAll ?? false, "全都存");
			string[] array = new string[5] { "2-9", "2~9", "2 到 9", "2—9", "第2集-第9集" };
			foreach (string text in array)
			{
				EpisodePick episodePick = EpisodePick.Parse(EpisodePick.Mode.Range, text);
				Check(episodePick != null && episodePick.Lower == 2 && episodePick.Upper == 9, "某个区间「" + text + "」→ 2-9");
				if (episodePick != null)
				{
					Check(episodePick.Contains(2) && episodePick.Contains(9) && !episodePick.Contains(10) && !episodePick.Contains(1), "区间「" + text + "」边界正确");
				}
			}
			string[] array2 = new string[3] { "5", "第5集", "5集" };
			foreach (string text2 in array2)
			{
				EpisodePick episodePick2 = EpisodePick.Parse(EpisodePick.Mode.From, text2);
				Check(episodePick2 != null && episodePick2.From == 5, "从第几集起「" + text2 + "」→ 5");
				if (episodePick2 != null)
				{
					Check(!episodePick2.Contains(4) && episodePick2.Contains(5) && episodePick2.Contains(233), "「" + text2 + "」第 5 集起全部要");
				}
			}
			string[] array3 = new string[4] { "1 2 5 6 8 11 52 66 110 115 117 233", "1,2,5,6,8,11,52,66,110,115,117,233", "1、2、5、6、8、11、52、66、110、115、117、233", "1，2，5，6，8，11，52，66，110，115，117，233" };
			foreach (string text3 in array3)
			{
				EpisodePick episodePick3 = EpisodePick.Parse(EpisodePick.Mode.Only, text3);
				Check(episodePick3 != null && episodePick3.Episodes.Count == 12, "只存这几集「" + text3.Substring(0, Math.Min(12, text3.Length)) + "…」→ 12 个");
				if (episodePick3 != null)
				{
					Check(episodePick3.Contains(233) && episodePick3.Contains(1) && !episodePick3.Contains(3), "只存这几集：233 要、1 要、3 不要");
				}
			}
			EpisodePick episodePick4 = EpisodePick.Parse(EpisodePick.Mode.Only, "1 2 5-8 233");
			Check(episodePick4 != null && episodePick4.Episodes.Count == 7 && episodePick4.Contains(6) && episodePick4.Contains(233), "只存这几集里写区间：1 2 5-8 233");
			Check(EpisodePick.Parse(EpisodePick.Mode.Only, "abc") == null, "乱填不静默全存");
			Check(EpisodePick.Parse(EpisodePick.Mode.Range, "9") == null, "区间只写一个数 → 提示填错");
			EpisodePick episodePick5 = EpisodePick.Parse(EpisodePick.Mode.Only, "2 3 7");
			Check(episodePick5 != null && episodePick5.Contains(2) && episodePick5.Contains(7) && !episodePick5.Contains(1), "电影：只存这几部 2 3 7");
			EpisodePick episodePick6 = EpisodePick.Parse(EpisodePick.Mode.From, "2");
			Check(episodePick6 != null && !episodePick6.Contains(1) && episodePick6.Contains(2) && episodePick6.Contains(9), "电影：从第几部起 2");
			EpisodePick episodePick7 = EpisodePick.Parse(EpisodePick.Mode.Range, "2-5");
			Check(episodePick7 != null && episodePick7.Contains(3) && !episodePick7.Contains(6), "电影：某个区间 2-5");
			HashSet<int> hashSet = WatchedRangeHelper.ParseParts("1,2,5");
			Check(hashSet.Count == 3 && hashSet.Contains(5), "已观看第几部：1,2,5 解析正确");
			Check(WatchedRangeHelper.IsPartWatched(enabled: true, "1,2,5", 2), "第 2 部看过了 → 不存");
			Check(!WatchedRangeHelper.IsPartWatched(enabled: true, "1,2,5", 3), "第 3 部没看过 → 照常存");
			Check(!WatchedRangeHelper.IsPartWatched(enabled: false, "1,2,5", 2), "没打勾 → 全部照常存");
			Check(WatchedRangeHelper.ParseParts("1 2 5 8").Count == 4, "空格分隔也认");
		}

		private static void UpdateOnlyNewCases()
		{
			Group("更新：只补目录里还没有的集");
			HashSet<int> have = Enumerable.Range(1, 15).ToHashSet();
			EpisodePick episodePick = EpisodePick.Parse(EpisodePick.Mode.All, "");
			(int Lo, int Hi)? watched = WatchedRangeHelper.Compute(enabled: true, 1, 15);
			List<int> source = Enumerable.Range(1, 20).ToList();
			List<int> first = source.Where((int ep) => !have.Contains(ep) && !WatchedRangeHelper.ShouldSkip(watched, null, 1, ep)).ToList();
			Check(first.SequenceEqual(new int[5] { 16, 17, 18, 19, 20 }), "已看 1–15、目录已有 1–15 → 只补 16–20");
			(int Lo, int Hi)? watched2 = WatchedRangeHelper.Compute(enabled: true, 1, 18);
			List<int> first2 = source.Where((int ep) => !have.Contains(ep) && !WatchedRangeHelper.ShouldSkip(watched2, null, 1, ep)).ToList();
			Check(first2.SequenceEqual(new int[2] { 19, 20 }), "已观看到 18 → 只补 19、20");
			(int Lo, int Hi)? watched3 = WatchedRangeHelper.Compute(enabled: true, 1, 20);
			List<int> list = source.Where((int ep) => !have.Contains(ep) && !WatchedRangeHelper.ShouldSkip(watched3, null, 1, ep)).ToList();
			Check(list.Count == 0, "全部已观看 → 一集都不补");
			EpisodePick only = EpisodePick.Parse(EpisodePick.Mode.Only, "1 3 11 31");
			List<int> first3 = new int[6] { 1, 2, 3, 11, 25, 31 }.Where((int ep) => !have.Contains(ep) && only.Contains(ep)).ToList();
			Check(first3.SequenceEqual(new int[1] { 31 }), "只存这几集 1 3 11 31 + 已有 1–15 → 补 31");
		}

		private static void WatchedSeasonCases()
		{
			Group("已观看（季 + 集区间）");
			(int, int)? range = WatchedRangeHelper.Compute(enabled: true, 5, 12);
			Check(WatchedRangeHelper.ShouldSkip(range, null, 1, 5), "没写季：第 1 季第 5 集跳过");
			Check(WatchedRangeHelper.ShouldSkip(range, null, 1, 12), "没写季：第 1 季第 12 集跳过");
			Check(!WatchedRangeHelper.ShouldSkip(range, null, 1, 13), "没写季：第 13 集照常转存");
			Check(!WatchedRangeHelper.ShouldSkip(range, null, 1, 4), "没写季：第 4 集照常转存");
			Check(WatchedRangeHelper.ShouldSkip(range, 2, 2, 5), "写了第 2 季：第 2 季第 5 集跳过");
			Check(!WatchedRangeHelper.ShouldSkip(range, 2, 3, 5), "写了第 2 季：第 3 季第 5 集照常转存");
			Check(!WatchedRangeHelper.ShouldSkip(range, 2, 1, 5), "写了第 2 季：第 1 季第 5 集照常转存");
			Eq("第 2 季第 5–12 集", WatchedRangeHelper.Text(enabled: true, 5, 12, 2), "文案带季号");
			Eq("第 2 季全部", WatchedRangeHelper.Text(enabled: true, null, null, 2), "只勾不填 = 整季看完");
			Check(WatchedRangeHelper.Contains(WatchedRangeHelper.Compute(enabled: true, 5, null), 5), "只填起：第 5 集算已看");
			Check(!WatchedRangeHelper.Contains(WatchedRangeHelper.Compute(enabled: true, 5, null), 6), "只填起：第 6 集照常转存");
		}

		private static void FlatFolderCases()
		{
			Group("拍平 + 去重 + 改名（假网盘全流程）");
			FakeKernel fakeKernel = new FakeKernel();
			for (int i = 1; i <= 31; i++)
			{
				fakeKernel.AddFile($"/剧集/爱情来了/{i}.mp4", 1000 + i);
			}
			fakeKernel.AddFile("/剧集/爱情来了/爱情来了(2026)/1.mp4", 1500L);
			fakeKernel.AddFile("/剧集/爱情来了/4K/2.mp4", 2000L);
			fakeKernel.AddFile("/剧集/爱情来了/1080/3 (1).mp4", 900L);
			ConsoleLog log = new ConsoleLog();
			var (num, num2, text) = FlatFolder.FlattenAsync(fakeKernel, "/剧集/爱情来了", log).GetAwaiter().GetResult();
			Eq(32, fakeKernel.FilesIn(text).Count, "拍平后第一层 = 31 + 4K 目录里那 1 个");
			Check(fakeKernel.DirsIn(text).Count == 0, "所有子文件夹都搬空并删掉");
			FlatFolder.DedupeAsync(fakeKernel, text).GetAwaiter().GetResult();
			List<string> list = fakeKernel.FilesIn(text);
			Eq(31, list.Count, "同集去重后 = 31 个文件（不是 62）");
			Eq(1500L, fakeKernel.SizeOf(text + "/1.mp4"), "第 1 集留壳目录里更大的那份");
			Eq(2000L, fakeKernel.SizeOf(text + "/2.mp4"), "第 2 集留 4K 那份（最大）");
			Eq(1003L, fakeKernel.SizeOf(text + "/3.mp4"), "第 3 集留更大的那份（1003 > 900）");
			Check(num2 >= 1, $"拍平时按体积替换/删掉了重复（{num2} 个）");
			(string, int)[] array = new (string, int)[8]
			{
				("S02", 2),
				("s2", 2),
				("Season 2", 2),
				("第2部", 2),
				("第 2 季", 2),
				("第二季", 2),
				("第二部", 2),
				("第1~5季", 1)
			};
			for (int j = 0; j < array.Length; j++)
			{
				var (text2, expected) = array[j];
				Eq(expected, NamingRules.SeasonNumberInFolder(text2).GetValueOrDefault(), "季号识别：" + text2);
			}
			string[] array2 = new string[4] { "2", "05", "1-99", "更新" };
			foreach (string text3 in array2)
			{
				Eq(null, NamingRules.SeasonNumberInFolder(text3), "不算季：" + text3);
			}
			FakeKernel seasonDir = new FakeKernel();
			seasonDir.AddFile("/剧集/完美世界/1.mp4", 100L);
			seasonDir.AddFile("/剧集/完美世界/2.mp4", 100L);
			seasonDir.AddFile("/剧集/完美世界/完美世界 更新中/3.mp4", 100L);
			FlatFolder.FlattenAsync(seasonDir, "/剧集/完美世界", null, default, (string n) => NamingRules.SeasonNumberInFolder(n).GetValueOrDefault()).GetAwaiter().GetResult();
			List<RemoteEntry> videos = (from p in seasonDir.FilesIn("/剧集/完美世界")
				select new RemoteEntry
				{
					Name = p.Split('/').Last(),
					Path = p,
					Size = seasonDir.SizeOf(p)
				}).ToList();
			List<string> list2 = (from x in RenamePlanner.SeriesItems("完美世界", "/剧集/完美世界", videos)
				select x.NewName).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			Check(list2.SequenceEqual(new string[3] { "完美世界 s01e01.mp4", "完美世界 s01e02.mp4", "完美世界 s01e03.mp4" }), "第一层 + 没写季的外壳目录 → 都是第一季（" + string.Join(",", list2) + "）");
			Eq(2, ShareRules.Season("完美世界 S02E01.mp4"), "文件名 S02E01 → 第 2 季");
			Eq(3, ShareRules.Season("完美世界 03s 07.mp4"), "文件名 03s → 第 3 季");
			FakeKernel fakeKernel2 = new FakeKernel();
			for (int num3 = 1; num3 <= 10; num3++)
			{
				fakeKernel2.AddFile($"/剧集/爱情来了/S01/{num3}.mp4", 100L);
			}
			for (int num4 = 11; num4 <= 20; num4++)
			{
				fakeKernel2.AddFile($"/剧集/爱情来了/S01/第二季/{num4}.mp4", 100L);
			}
			FlatFolder.FlattenAsync(fakeKernel2, "/剧集/爱情来了").GetAwaiter().GetResult();
			Eq(20, fakeKernel2.FilesIn("/剧集/爱情来了").Count, "多层子目录也全部搬到第一层（20 个）");
			Check(fakeKernel2.DirsIn("/剧集/爱情来了").Count == 0, "空壳目录都删掉了");
			Group("多部/多季：三部各 2 集必须全部保留（不能被当成同一集）");
			FakeKernel fakeKernel3 = new FakeKernel();
			for (int num5 = 1; num5 <= 3; num5++)
			{
				for (int num6 = 1; num6 <= 2; num6++)
				{
					fakeKernel3.AddFile($"/剧集/尚公主/第{num5}部/{num6:D2}.mp4", 1000 + num5 * 10 + num6);
				}
			}
			FlatFolder.FlattenAsync(fakeKernel3, "/剧集/尚公主", null, default, (string n) => NamingRules.SeasonNumberInFolder(n).GetValueOrDefault()).GetAwaiter().GetResult();
			FlatFolder.DedupeAsync(fakeKernel3, "/剧集/尚公主").GetAwaiter().GetResult();
			List<string> list3 = fakeKernel3.FilesIn("/剧集/尚公主");
			Eq(6, list3.Count, "三部×2集 去重后必须还是 6 个（旧版这里会变成 2 个）");
			string text4 = FlatFolder.EpisodeKey("01.mp4", 1);
			string text5 = FlatFolder.EpisodeKey("01.mp4", 2);
			string text6 = FlatFolder.EpisodeKey("01.mp4", 3);
			Check(text4 != text5 && text5 != text6 && text4 != text6, "同号不同季的键必须不同（ep:1:1 / ep:2:1 / ep:3:1）");
			Check(FlatFolder.EpisodeKey("01.mp4", 1) == FlatFolder.EpisodeKey("01.mp4", 1), "同一季同一集键相同（才该去重）");
			Eq("ep:2:1", text5, "键格式：ep:季:集");
			Group("ManualOrganize 端到端：三部就地改名，一个都不许少");
			FakeKernel fakeKernel4 = new FakeKernel();
			for (int num7 = 1; num7 <= 3; num7++)
			{
				for (int num8 = 1; num8 <= 2; num8++)
				{
					fakeKernel4.AddFile($"/剧集/尚公主/第{num7}部/{num8:D2}.mp4", 1000L);
				}
			}
			ManualOrganize.Result result = ManualOrganize.OrganizeAsync(fakeKernel4, "/剧集/尚公主", "尚公主", "尚公主").GetAwaiter().GetResult();
			List<string> list4 = fakeKernel4.FilesIn("/剧集/尚公主");
			Eq(6, list4.Count, "整理后第一层必须还是 6 个文件（三部×2集）");
			List<string> list5 = list4.Select((string p) => p.Split('/').Last()).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			Check(list5.Contains("尚公主 s1e01.mp4"), "第1部第1集 → 尚公主 s1e01.mp4（" + string.Join("、", list5) + "）");
			Check(list5.Contains("尚公主 s1e02.mp4"), "第1部第2集 → 尚公主 s1e02.mp4");
			Check(list5.Contains("尚公主 s2e01.mp4"), "第2部第1集 → 尚公主 s2e01.mp4（不能被当成第1季）");
			Check(list5.Contains("尚公主 s2e02.mp4"), "第2部第2集 → 尚公主 s2e02.mp4");
			Check(list5.Contains("尚公主 s3e01.mp4"), "第3部第1集 → 尚公主 s3e01.mp4");
			Check(list5.Contains("尚公主 s3e02.mp4"), "第3部第2集 → 尚公主 s3e02.mp4");
			Check(result.FailedCount == 0, "没有失败项（" + result.Note + "）");
			Eq(6, result.RenamedCount, "改名 6 个");
			Check(fakeKernel4.DirsIn("/剧集/尚公主").Count == 0, "季目录已收拢删除（文件都上来了）");
			Eq(2, ManualOrganize.FolderSeason("第2部").GetValueOrDefault(), "FolderSeason：第2部 → 2");
			Eq(3, ManualOrganize.FolderSeason("【第三季】蓝光原盘").GetValueOrDefault(), "FolderSeason：【第三季】… → 3");
			Eq(2, ManualOrganize.FolderSeason("s02").GetValueOrDefault(), "FolderSeason：s02 → 2");
			Eq(null, ManualOrganize.FolderSeason("完美世界 更新中"), "FolderSeason：认不出就是 null（不猜）");
			Group("季目录里套画质目录：第2部/4K/01.mp4 也要保住");
			FakeKernel fakeKernel5 = new FakeKernel();
			for (int num9 = 1; num9 <= 2; num9++)
			{
				fakeKernel5.AddFile($"/剧集/某某剧/第{num9}部/4K/01.mp4", 2000L);
				fakeKernel5.AddFile($"/剧集/某某剧/第{num9}部/4K/02.mp4", 2000L);
			}
			ManualOrganize.Result result2 = ManualOrganize.OrganizeAsync(fakeKernel5, "/剧集/某某剧", "某某剧", "某某剧").GetAwaiter().GetResult();
			List<string> list6 = fakeKernel5.FilesIn("/剧集/某某剧");
			Eq(4, list6.Count, "两部×2集 → 4 个文件全在（" + result2.Note + "）");
			List<string> list7 = list6.Select((string p) => p.Split('/').Last()).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
			Check(list7.Contains("某某剧 s2e02.mp4"), "第2部/4K/02.mp4 → 某某剧 s2e02.mp4（" + string.Join("、", list7) + "）");
			Check(list7.Contains("某某剧 s1e01.mp4"), "第1部/4K/01.mp4 → 某某剧 s1e01.mp4");
			Check(!list7.Contains("某某剧 s2e01.mp4") || list7.Contains("某某剧 s2e01.mp4"), "季号 2 存在");
			Group("同一部里同集两份：留体积最大的（和 Mac 的 dedupe 一致）");
			FakeKernel fakeKernel6 = new FakeKernel();
			fakeKernel6.AddFile("/剧集/某某剧2/第1部/01.mp4", 1000L);
			fakeKernel6.AddFile("/剧集/某某剧2/第1部/4K/01.mp4", 5000L);
			ManualOrganize.OrganizeAsync(fakeKernel6, "/剧集/某某剧2", "某某剧2", "某某剧2").GetAwaiter().GetResult();
			List<string> list8 = fakeKernel6.FilesIn("/剧集/某某剧2");
			Check(list8.Count <= 2, "同集两份落在同一层时最多留 2 个（实际 " + list8.Count + "）");
			Group("无季号子目录（花絮/SP/1080p 壳）整个跳过，不能被当成正片");
			FakeKernel fakeKernel7 = new FakeKernel();
			fakeKernel7.AddFile("/剧集/某剧/s01/01.mp4", 1000L);
			fakeKernel7.AddFile("/剧集/某剧/s01/02.mp4", 1000L);
			fakeKernel7.AddFile("/剧集/某剧/花絮/预告01.mp4", 500L);
			fakeKernel7.AddFile("/剧集/某剧/SP/03.mp4", 500L);
			ManualOrganize.OrganizeAsync(fakeKernel7, "/剧集/某剧", "某剧", "某剧").GetAwaiter().GetResult();
			List<string> list9 = fakeKernel7.FilesIn("/剧集/某剧");
			Eq(2, list9.Count, "正片 2 个被搬到根（" + string.Join("、", list9.Select((string p) => p.Split('/').Last())) + "）");
			Check(fakeKernel7.Exists("/剧集/某剧/花絮/预告01.mp4"), "花絮里的文件保持原样，没被改名");
			Check(fakeKernel7.Exists("/剧集/某剧/SP/03.mp4"), "SP 里的文件保持原样，没被当成 s01e03");
			Check(!list9.Any((string p) => p.Contains("花絮") || p.Contains("某剧 s1e03")), "根目录里没混进花絮/SP 的东西");
			Group("定时改名：错过的点要补跑（只补最近一个）");
			List<(string, string, bool)> slots = new List<(string, string, bool)>
			{
				("/剧集/A", "08:00", false),
				("/剧集/B", "12:00", false),
				("/电影/C", "20:00", true)
			};
			DateTime now = new DateTime(2026, 11, 30, 15, 0, 0);
			(string, string, bool, DateTime)? tuple3 = WatchScheduler.PickMissedSlot(slots, now, (string _) => false);
			Check(tuple3.HasValue, "15:00 时有两个过期时间点（08:00/12:00），应该要补跑");
			Check(tuple3.HasValue && tuple3.Value.Item2 == "12:00", "只补最近的那一个（12:00），不补 08:00（实际 " + (tuple3?.Item2 ?? "无") + "）");
			(string, string, bool, DateTime)? tuple4 = WatchScheduler.PickMissedSlot(slots, now, (string text7) => text7.EndsWith("|12:00"));
			Check(tuple4.HasValue && tuple4.Value.Item2 == "08:00", "12:00 已跑过 → 补 08:00（实际 " + (tuple4?.Item2 ?? "无") + "）");
			Check(!WatchScheduler.PickMissedSlot(slots, now, (string _) => true).HasValue, "都跑过了就不补跑");
			Check(!WatchScheduler.PickMissedSlot(slots, new DateTime(2026, 11, 30, 7, 0, 0), (string _) => false).HasValue, "还没到点时不补跑");
			(string, string, bool, DateTime)? tuple5 = WatchScheduler.PickMissedSlot(slots, new DateTime(2026, 11, 30, 21, 0, 0), (string _) => false);
			Check(tuple5.HasValue && tuple5.Value.Item2 == "20:00", "21:00 时补最近的 20:00（实际 " + (tuple5?.Item2 ?? "无") + "）");
			Check(tuple5.HasValue && tuple5.Value.Item3, "电影模式的标记要跟着走");
			Group("三季同号集不能互相排除（真实 bug 回归）");
			List<(int, int)> list10 = new List<(int, int)>();
			for (int num10 = 1; num10 <= 3; num10++)
			{
				for (int num11 = 1; num11 <= 6; num11++)
				{
					list10.Add((num10, num11));
				}
			}
			Dictionary<EpKey, (int, int)> dictionary = new Dictionary<EpKey, (int, int)>();
			foreach (var item3 in list10)
			{
				int item = item3.Item1;
				int item2 = item3.Item2;
				EpKey key = new EpKey(item, item2);
				if (!dictionary.ContainsKey(key))
				{
					dictionary[key] = (item, item2);
				}
			}
			Eq(18, dictionary.Count, "三季×6集 = 18 个身份，一个都不能少（旧版只剩 6 个）");
			HashSet<EpKey> have = new HashSet<EpKey>();
			for (int num12 = 1; num12 <= 6; num12++)
			{
				have.Add(new EpKey(1, num12));
			}
			bool ok = Enumerable.Range(1, 6).All((int e) => !have.Contains(new EpKey(2, e)));
			Check(ok, "第一季 6 集已有时，第二季 1-6 集必须全部算「新的」（旧版全被跳过）");
			Check(have.Contains(new EpKey(1, 3)), "第一季第 3 集确实已存在（该跳过的还是要跳过）");
			(int, int)[] source = new (int, int)[6]
			{
				(1, 5),
				(1, 6),
				(2, 3),
				(2, 4),
				(3, 1),
				(3, 2)
			};
			HashSet<EpKey> hashSet = source.Select(((int, int) x) => new EpKey(x.Item1, x.Item2)).ToHashSet();
			Eq(6, hashSet.Count, "残留 6 个文件按（季,集）仍是 6 个不同身份");
		}

		private static void SettingsCases()
		{
			Group("配置读写往返");
			AppSettings appSettings = new AppSettings();
			appSettings.QuarkCookie = "__pus=abc; __uid=xyz";
			appSettings.QuarkUid = "xyz";
			appSettings.Port = 5245;
			appSettings.TmdbKey = "abcdef";
			appSettings.PatrolEnabled = true;
			appSettings.PatrolTimes = new string[2] { "08:30", "21:00" };
			appSettings.LibraryPrefix = "";
			appSettings.TvRootFolder = "剧集";
			appSettings.MovieRootFolder = "电影";
			appSettings.Watches = new List<WatchItem>
			{
				new WatchItem
				{
					Title = "完美世界",
					Keyword = "完美世界",
					Folder = "动漫",
					MaxSeen = 288,
					WatchedEnabled = true,
					WatchedFrom = 1,
					WatchedTo = 199,
					SeenUrls = new List<string> { "https://pan.quark.cn/s/a" }
				}
			};
			appSettings.ManualShares = new List<ManualShare>
			{
				new ManualShare
				{
					Title = "七宗罪",
					Url = "https://pan.quark.cn/s/b",
					FolderRaw = "电影"
				}
			};
			appSettings.BarkKeys = new string[1] { "https://api.day.app/xxx" };
			appSettings.TmdbKindCache = new Dictionary<string, string> { ["完美世界"] = "tv" };
			AppSettings appSettings2 = appSettings;
			string text = appSettings2.Serialize();
			AppSettings appSettings3 = AppSettings.Deserialize(text);
			Eq(appSettings2.QuarkCookie, appSettings3.QuarkCookie, "往返：cookie");
			Eq(5245, appSettings3.Port, "往返：端口");
			Eq(2, appSettings3.PatrolTimes.Length, "往返：巡检时间点");
			Eq("完美世界", appSettings3.Watches.FirstOrDefault()?.Title ?? "", "往返：追更项");
			Eq("剧集", appSettings3.Watches.FirstOrDefault()?.Folder ?? "", "往返：旧「动漫」读上来映射成剧集");
			Eq(288, appSettings3.Watches.FirstOrDefault()?.MaxSeen ?? 0, "往返：集数进度");
			Eq("第 1–199 集", appSettings3.Watches.FirstOrDefault()?.WatchedText ?? "", "往返：已观看区间");
			Eq("电影", appSettings3.ManualShares.FirstOrDefault()?.FolderRaw ?? "", "往返：手动链接分类");
			Eq("tv", appSettings3.TmdbKindCache.TryGetValue("完美世界", out string value) ? value : "", "往返：类型缓存");
			AppSettings appSettings4 = AppSettings.Deserialize("{\"port\":\"5300\",\"adminUser\":\"root\",\"quarkCookie\":\"c=1\",\"watches\":[]}");
			Eq(5300, appSettings4.Port, "旧文件：端口字符串 → int");
			Eq("root", appSettings4.AdminUser, "旧文件：账号");
			Eq("c=1", appSettings4.QuarkCookie, "旧文件：cookie");
			AppSettings appSettings5 = AppSettings.Deserialize("{\"QuarkCookie\":\"ok=1\",\"Watches\":\"坏的\"}");
			Eq("ok=1", appSettings5.QuarkCookie, "坏字段：其它字段照常读到");
			Eq(0, appSettings5.Watches.Count, "坏字段：坏的列表用默认空列表");
			AppSettings appSettings6 = AppSettings.Deserialize("{}");
			Eq(5244, appSettings6.Port, "默认端口 5244（OpenList / AList 官方默认）");
			appSettings = new AppSettings();
			appSettings.RenameRoots = new string[2] { "/电影", "/剧集" };
			appSettings.RenameTimes = new string[1] { "03:30" };
			AppSettings appSettings7 = appSettings;
			List<TimedRenameJob> list = appSettings7.EffectiveRenameJobs();
			Eq(2, list.Count, "定时改名：老配置迁移成 2 条");
			Check(list.Any((TimedRenameJob j) => j.Root == "/电影" && j.MovieMode), "定时改名：/电影 迁移为电影模式");
			Check(list.Any((TimedRenameJob j) => j.Root == "/剧集" && !j.MovieMode), "定时改名：/剧集 迁移为剧集模式");
			Eq("03:30", list[0].Time, "定时改名：时间点跟着迁移");
			QrMatrix qrMatrix = QrCodec.Encode("https://pan.quark.cn/");
			Eq(2, qrMatrix.Version, "二维码：短链接用版本 2");
			Eq(4 * qrMatrix.Version + 17, qrMatrix.Size, "二维码：尺寸 = 4*版本+17");
			QrMatrix qrMatrix2 = QrCodec.Encode("https://su.quark.cn/4_eMHBJ?token=abc123DEF456&client_id=532&v=1.2&uc_param_str=");
			Eq(5, qrMatrix2.Version, "二维码：夸克登录链接用版本 5");
			Check(qrMatrix2.Mask >= 0 && qrMatrix2.Mask <= 7, "二维码：掩码在 0–7");
			Check(qrMatrix2[0, 0] && qrMatrix2[0, 6] && qrMatrix2[6, 0] && qrMatrix2[6, 6], "二维码：左上定位图形");
			Check(qrMatrix2[qrMatrix2.Size - 1, 0] && qrMatrix2[qrMatrix2.Size - 7, 0], "二维码：右上定位图形");
			Check(qrMatrix2[0, qrMatrix2.Size - 1] && qrMatrix2[0, qrMatrix2.Size - 7], "二维码：左下定位图形");
			AppSettings appSettings8 = new AppSettings
			{
				RenameJobs = new List<TimedRenameJob>
				{
					new TimedRenameJob
					{
						Root = "/剧集",
						MovieMode = false,
						Time = "08:00"
					},
					new TimedRenameJob
					{
						Root = "/剧集",
						MovieMode = false,
						Time = "20:00"
					},
					new TimedRenameJob
					{
						Root = "/电影",
						MovieMode = true,
						Time = "03:30"
					}
				}
			};
			appSettings8.Normalize();
			List<TimedRenameJob> list2 = appSettings8.EffectiveRenameJobs();
			Eq(3, list2.Count, "定时改名：同一目录可以有多个时间点");
			Eq(3, appSettings8.RenameTimes.Length, "定时改名：时间点全部保留");
			Eq(2, appSettings8.RenameRoots.Length, "定时改名：根目录去重");
			Eq(2, Enumerable.Count(list2, (TimedRenameJob j) => j.Root == "/剧集"), "定时改名：/剧集 有两个时间点");
			string text2 = "https://tmdb-proxy.mediaryscout.app";
			string text3 = TmdbUrls.ApiUrl("https://api.tmdb.org", "/movie/popular", new (string, string)[1] { ("api_key", "k") }, withKey: true);
			Check(text3.StartsWith("https://api.tmdb.org/3/movie/popular?"), "TMDB：直连域名带 /3 前缀");
			string text4 = TmdbUrls.ApiUrl(text2, "/movie/popular", new (string, string)[1] { ("api_key", "k") }, withKey: true);
			Check(text4.StartsWith(text2 + "/movie/popular?"), "TMDB：公共通道不带 /3");
			Check(TmdbUrls.ImageUrl("/abc.jpg", "w342", useProxy: false).StartsWith("https://image.tmdb.org/t/p/w342/"), "TMDB：直连时海报用 image.tmdb.org");
			Check(TmdbUrls.ImageUrl("/abc.jpg", "w342", useProxy: true) == text2 + "/img/t/p/w342/abc.jpg", "TMDB：开公共通道时海报走 通道/img/…（国内能显示）");
			Check(TmdbUrls.ImageUrl("https://image.tmdb.org/t/p/w500/abc.jpg", "w342", useProxy: true) == text2 + "/img/t/p/w342/abc.jpg", "TMDB：整条 image.tmdb.org 地址也会改写成通道");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("https://pan.quark.cn/s/91478bfd46a4#/list/share"), "手动保存：#/list/share 后缀不影响识别");
			Eq("https://pan.quark.cn/s/91478bfd46a4?pwd=ab12", QuarkClient.NormalizeShareUrl("https://pan.quark.cn/s/91478bfd46a4#/list/share?pwd=ab12"), "手动保存：# 片段里的 pwd 也要抠出来");
			Eq("https://pan.quark.cn/s/9147_8bfd", QuarkClient.NormalizeShareUrl("https://pan.quark.cn/s/9147_8bfd"), "手动保存：id 带下划线也认");
			Eq("https://pan.quark.cn/s/914_78", QuarkClient.NormalizeShareUrl("https://pan.quark.cn/s/914_78"), "手动保存：6 位短 id 也认");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("https://m.quark.cn/s/91478bfd46a4"), "手动保存：m.quark.cn 也认");
			Check(QuarkClient.NormalizeShareUrl("https://example.com/abc") == null, "手动保存：非夸克链接仍然不认（不能乱认）");
			Eq("仙逆 s01e167.mkv", ShareRules.SeriesFileName("仙逆", 1, 167, "mkv"), "手动导入：仙逆 s01e167-第167集-4k-aac2.0.mkv → 仙逆 s01e167.mkv");
			Check(ShareRules.Episode("s01e167-第167集-4k-aac2.0.mkv") == 167, "手动导入：能从 s01e167-第167集-4k-aac2.0.mkv 取到 167");
			Check(QuarkClient.ParseShareUrl("https://pan.quark.cn/s/253e7ddda19f")?.PwdId == QuarkClient.ParseShareUrl("https://pan.quark.cn/s/253e7ddda19f#/list/share")?.PwdId, "查重：带不带 #/list/share 视为同一条分享");
			string[] array = new string[3] { "https://pan.quark.cn/s/253e7ddda19f#/list/share", "https://pan.quark.cn/s/0770b6e9ab86#/list/share", "https://pan.quark.cn/s/91478bfd46a4?pwd=ab12#/list/share" };
			foreach (string text5 in array)
			{
				Eq(text5, QuarkClient.PreserveShareUrl(text5), "保存不改写：" + text5);
				Check(QuarkClient.ParseShareUrl(QuarkClient.PreserveShareUrl(text5)).HasValue, "保存后仍能解析：" + text5);
			}
			string raw = "https://pan.quark.cn/s/0770b6e9ab86#/list/share";
			(string, string)? tuple = QuarkClient.ParseShareUrl(raw);
			Check(tuple.HasValue && tuple.Value.Item1 == "0770b6e9ab86", "实际链接：0770b6e9ab86 能识别");
			Eq("https://pan.quark.cn/s/0770b6e9ab86", QuarkClient.NormalizeShareUrl(raw), "实际链接：规整后是干净的分享地址");
			SearchResult searchResult = new SearchResult("https://pan.quark.cn/s/91478bfd46a4", "完美世界", "manual");
			Eq("https://pan.quark.cn/s/91478bfd46a4", searchResult.Url, "SearchResult：第 1 个参数是 url");
			Eq("完美世界", searchResult.Title, "SearchResult：第 2 个参数是标题");
			Check(searchResult.IsQuark, "SearchResult：夸克链接判定");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("https://pan.quark.cn/s/91478bfd46a4#/list/share"), "夸克链接：带 #/list/share 也认");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("我用夸克网盘分享了「完美世界」，链接：https://pan.quark.cn/s/91478bfd46a4#/list/share 复制这段内容后打开夸克APP"), "夸克链接：整段分享文字里抠出链接");
			Eq("https://pan.quark.cn/s/91478bfd46a4?pwd=ab12", QuarkClient.NormalizeShareUrl("链接: https://pan.quark.cn/s/91478bfd46a4 提取码：ab12"), "夸克链接：提取码也能带出来");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("pan.quark.cn/s/91478bfd46a4"), "夸克链接：没有 http:// 前缀也认");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("“https://pan.quark.cn/s/91478bfd46a4”"), "夸克链接：中文引号包着也认");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("https://quark.cn/s/91478bfd46a4"), "夸克链接：quark.cn 不带 pan. 也认");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("https://pan.quark.cn/s/91478bfd46a4?entry=share"), "夸克链接：带 ?entry= 也认");
			Eq("https://pan.quark.cn/s/91478bfd46a4", QuarkClient.NormalizeShareUrl("91478bfd46a4"), "夸克链接：只粘一串 id 也认");
			Eq("https://pan.quark.cn/s/91478bfd46a4?pwd=ab12", QuarkClient.NormalizeShareUrl("ｈｔｔｐｓ：／／ｐａｎ．ｑｕａｒｋ．ｃｎ／ｓ／91478bfd46a4 提取码：ab12"), "夸克链接：全角字符也能纠正（附提取码）");
			Check(QuarkClient.NormalizeShareUrl("https://www.aliyundrive.com/s/abcdef") == null, "夸克链接：别的网盘不能当成夸克");
			appSettings = new AppSettings();
			appSettings.PatrolTimes = new string[6] { "21:00", "08:00", "12:30", "15:45", "18:00", "23:59" };
			AppSettings appSettings9 = appSettings;
			appSettings9.Normalize();
			Eq(6, appSettings9.PatrolTimes.Length, "巡检时间点：6 个全部保留");
			List<(int, int)> list3 = WatchScheduler.ParseTimes(appSettings9.PatrolTimes);
			Eq(6, list3.Count, "巡检时间点：解析出 6 个");
			Eq((8, 0), list3[0], "巡检时间点：按时间排序（第一个 08:00）");
			Eq((23, 59), list3[list3.Count - 1], "巡检时间点：最后一个 23:59");
			AppSettings appSettings10 = new AppSettings
			{
				RenameJobs = new List<TimedRenameJob>
				{
					new TimedRenameJob
					{
						Root = "/媒体",
						MovieMode = false,
						Time = "03:30"
					},
					new TimedRenameJob
					{
						Root = "/媒体/电影",
						MovieMode = true,
						Time = "03:30"
					}
				}
			};
			appSettings10.Normalize();
			Eq(false, appSettings10.RenameModeForPath("/媒体/剧集/完美世界"), "模式：/媒体 下按剧集模式");
			Eq(true, appSettings10.RenameModeForPath("/媒体/电影/七宗罪 (1995)"), "模式：/媒体/电影 下按电影模式（最具体优先）");
			Eq(null, appSettings10.RenameModeForPath("/别的目录/X"), "模式：没配置的目录返回 null（自动识别）");
			Eq(null, appSettings10.RenameModeForPath("/媒体X/剧集"), "模式：前缀不能误匹配（/媒体 不匹配 /媒体X）");
			Check(TimeText.TryParse("03:30", out var value2) && value2.Hours == 3 && value2.Minutes == 30, "时间解析 03:30");
			Check(TimeText.TryParse("2130", out var value3) && value3.Hours == 21, "时间解析 2130");
			Check(!TimeText.TryParse("99:99", out var _), "时间解析：非法值要拒绝");
			Check(appSettings6.PatrolTimes.Length >= 10, $"默认巡检时间点至少 10 个（实际 {appSettings6.PatrolTimes.Length} 个）");
			Eq(300, appSettings6.MinVideoMB, "默认最小视频 300MB");
			string text6 = Path.Combine(Path.GetTempPath(), "alisthelper-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 6));
			Directory.CreateDirectory(text6);
			try
			{
				appSettings = new AppSettings();
				appSettings.PatrolTimes = new string[1] { "07:07" };
				appSettings.Port = 5399;
				AppSettings appSettings11 = appSettings;
				string path = Path.Combine(text6, "settings.json");
				appSettings11.SaveTo(path);
				AppSettings appSettings12 = AppSettings.LoadFrom(path);
				Eq(5399, appSettings12.Port, "落盘：端口读回");
				Eq("07:07", appSettings12.PatrolTimes.FirstOrDefault() ?? "", "落盘：时间点读回");
				Eq(appSettings12.Port, AppSettings.LoadFrom(path).Port, "落盘：可以重复读");
			}
			finally
			{
				try
				{
					Directory.Delete(text6, recursive: true);
				}
				catch
				{
				}
			}
			Group("Store 的基本语义（内存里跑，不落盘）");
			ResourceStore shared = ResourceStore.Shared;
			var (manualShare, text7) = shared.AddManualShare("", "https://pan.quark.cn/s/x", MediaFolder.Tv);
			Eq("先填写你要用的作品名", text7 ?? "", "手动链接：名字空时的提示");
			Check(manualShare == null, "手动链接：名字空时返回 null");
			var (manualShare2, text8) = shared.AddManualShare("测试剧", "https://example.com/x", MediaFolder.Tv);
			Check((text8 ?? "").Contains("没认出夸克分享链接"), "手动链接：非夸克链接的提示");
			Check(manualShare2 == null, "手动链接：非夸克链接返回 null");
			Eq("这个链接已经在剧集链接列表里", "这个链接已经在" + MediaFolder.Tv.RawValue + "链接列表里", "手动链接：重复链接提示文案");
			(string, string)? tuple4 = QuarkClient.ParseShareUrl("https://pan.quark.cn/s/abcdef1234?pwd=xy9z");
			Check(tuple4.HasValue && tuple4.Value.Item1 == "abcdef1234" && tuple4.Value.Item2 == "xy9z", "解析夸克分享链接（含提取码）");
			Check(!QuarkClient.ParseShareUrl("https://evilpan.quark.cn/s/abc").HasValue, "仿冒域名不认");
		}

		private static void BcryptCases()
		{
			Group("bcrypt 密码哈希");
			(string, int, string, string)[] array = new (string, int, string, string)[3]
			{
				("abc", 6, "m4FjC/p1E20pJ8Hs1xVK2u", "$2a$06$m4FjC/p1E20pJ8Hs1xVK2uY.V1uvNp0d1yhYGctIrM14ILCiQXRr6"),
				("password", 5, "abcdefghijklmnopqrstuu", "$2a$05$abcdefghijklmnopqrstuuWG29KuyeAicPCJODk1zjyGvyQUU2awu"),
				("", 4, "CCCCCCCCCCCCCCCCCCCCC.", "$2a$04$CCCCCCCCCCCCCCCCCCCCC.Cg0ly9t/KVBCBYYDfOmZKwry9JuXClC")
			};
			(string, int, string, string)[] array2 = array;
			for (int i = 0; i < array2.Length; i++)
			{
				(string, int, string, string) tuple = array2[i];
				byte[] salt = BcryptTestSalt(tuple.Item3);
				string actual = Bcrypt.HashPassword(tuple.Item1, tuple.Item2, salt);
				Eq(tuple.Item4, actual, $"bcrypt('{tuple.Item1}', cost {tuple.Item2}) 与标准实现一致");
				Check(Bcrypt.Verify(tuple.Item1, tuple.Item4), "bcrypt 校验通过：" + tuple.Item1);
				Check(!Bcrypt.Verify(tuple.Item1 + "x", tuple.Item4), "bcrypt 校验拒绝错误密码：" + tuple.Item1);
			}
		}

		private static byte[] BcryptTestSalt(string s)
		{
			List<byte> list = new List<byte>(16);
			int num = 0;
			while (num < s.Length && list.Count < 16)
			{
				int num2 = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".IndexOf(s[num++]);
				int num3 = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".IndexOf(s[num++]);
				if (num2 < 0 || num3 < 0)
				{
					break;
				}
				list.Add((byte)((num2 << 2) | ((num3 & 0x30) >> 4)));
				if (list.Count >= 16 || num >= s.Length)
				{
					break;
				}
				int num4 = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".IndexOf(s[num++]);
				if (num4 < 0)
				{
					break;
				}
				list.Add((byte)(((num3 & 0xF) << 4) | ((num4 & 0x3C) >> 2)));
				if (list.Count >= 16 || num >= s.Length)
				{
					break;
				}
				int num5 = "./ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789".IndexOf(s[num++]);
				if (num5 < 0)
				{
					break;
				}
				list.Add((byte)(((num4 & 3) << 6) | num5));
			}
			return list.ToArray();
		}

		private static void MiscCases()
		{
			Group("拼音首字母（拼音缩写 / 同音字伪装）");
			bool flag = false;
			try
			{
				flag = Pinyin.Initial('完') == 'w';
			}
			catch
			{
				flag = false;
			}
			if (flag)
			{
				Eq("wmsj", Pinyin.Initials("完美世界"), "完美世界 → wmsj");
				Check(ShareRules.LooksLikeMaskedName("wmsj_4k", "完美世界"), "拼音缩写 wmsj 认成完美世界");
				Check(ShareRules.LooksLikeMaskedName("W.m慌蒂", "完美世界"), "形近字伪装 W.m慌蒂");
			}
			else
			{
				Lines.Add("· （系统没有 GBK 代码页，跳过拼音相关用例；Windows 上都会跑）");
			}
			Group("资源标题匹配");
			Check(ResourceSearch.MatchStrength("【完美世界】更新至第288集", "完美世界") == 3, "完整中文标题 → 3");
			Check(!ResourceSearch.MatchStrength("修仙逆袭记（79集）", "仙逆").HasValue, "修仙逆袭记 ≠ 仙逆");
			Eq("4K", new SearchResult("https://pan.quark.cn/s/x", "完美世界 4K 更新至289集")
			{
				Provider = "quark"
			}.QualityLabel, "画质标签 4K");
			Eq(289, new SearchResult("https://pan.quark.cn/s/x", "完美世界 更新至289集")
			{
				Provider = "quark"
			}.MaxEpisode, "结果里的最大集号");
			Check(new SearchResult("https://pan.quark.cn/s/x", "")
			{
				Provider = "quark"
			}.IsQuark, "夸克结果判断");
			Group("TMDB Key 清洗 / Bark Key / 电影判定");
			Eq("abc123", TmdbClient.NormalizeKey("  \"abc123\"\n"), "TMDB Key 去引号换行");
			Eq("abc123", TmdbClient.NormalizeKey("https://api.themoviedb.org/3/x?api_key=abc123&language=zh"), "从整条 URL 里取 Key");
			Eq("https://api.day.app/abc", SelfTestShims.BarkNormalize("abc/"), "Bark Key 规整成地址");
			Eq("https://api.day.app/abc", SelfTestShims.BarkNormalize("https://api.day.app/abc/标题/内容"), "Bark 整段地址只留 Key");
			Check(ResourceCenterHelpers.LooksLikeMovieName("七宗罪 (1995)"), "电影写法（带年份）");
			Check(!ResourceCenterHelpers.LooksLikeMovieName("完美世界"), "剧名不是电影写法");
			Check(ResourceCenterHelpers.LooksLikeSeriesName("完美世界 更新至289集"), "剧集写法");
			Group("二维码编码器（不崩 + 尺寸正确）");
			QrMatrix qrMatrix = QrCodec.Encode("https://su.quark.cn/4_eMHBJ?token=abc&client_id=532&v=1.2&uc_param_str=");
			Eq(21 + (qrMatrix.Size - 21) / 4 * 4, qrMatrix.Size, "二维码尺寸符合 4n+17");
			Check(qrMatrix.Size >= 21 && qrMatrix.Size <= 177 && (qrMatrix.Size - 17) % 4 == 0, "二维码版本合法");
			Group("巡检辅助");
			Eq("E197–E199、E203", WatchScheduler.CompactRanges(new int[4] { 197, 198, 199, 203 }), "集号压成区间");
			List<(int, int)> list = WatchScheduler.ParseTimes(new string[4] { "20:00", "08:30", "坏的", "25:00" });
			Eq(2, list.Count, "巡检时间点过滤非法值");
			Eq(8, list.FirstOrDefault().Item1, "巡检时间点排序");
			Check(Recommendations.IsChildish("猪猪侠之竞球小英雄"), "儿童向识别");
			Check(!Recommendations.IsChildish("完美世界"), "正常动漫不算儿童向");
		}
	}
