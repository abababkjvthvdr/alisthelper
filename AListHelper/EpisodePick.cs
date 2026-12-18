using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AListHelper;

public sealed class EpisodePick
{
	public enum Mode
	{
		All,
		Only,
		From,
		Range
	}

	private static readonly Regex SeasonHead = new Regex("^\\s*(?:[Ss](\\d{1,2})|第\\s*(\\d{1,2})\\s*季|[Ss]eason\\s*(\\d{1,2}))\\s*[:：]?\\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public Mode Picked { get; set; } = Mode.All;

	public HashSet<int> Episodes { get; } = new HashSet<int>();

	public int From { get; set; }

	public int Lower { get; set; }

	public int Upper { get; set; }

	public int Season { get; set; }

	public string Text { get; set; } = "";

	public bool WantsAll => Picked == Mode.All;

	public string Summary
	{
		get
		{
			string text = ((Season > 0) ? $"第 {Season} 季 " : "");
			switch (Picked)
			{
			case Mode.All:
				return (Season > 0) ? (text + "全部") : "全部";
			case Mode.Only:
			{
				List<int> list = Episodes.OrderBy((int x) => x).ToList();
				if (list.Count == 0)
				{
					return "全部";
				}
				string text2 = string.Join("、", list.Take(8));
				return (list.Count > 8) ? $"{text}第 {text2}… 等 {list.Count} 集" : (text + "第 " + text2 + " 集");
			}
			case Mode.From:
				return $"{text}从第 {From} 集起";
			default:
				return $"{text}第 {Lower}–{Upper} 集";
			}
		}
	}

	public string ModeName => Picked switch
	{
		Mode.All => "all", 
		Mode.Only => "only", 
		Mode.From => "from", 
		_ => "range", 
	};

	public bool WantsSeason(int season)
	{
		return Season == 0 || season == Season;
	}

	public bool Contains(int ep)
	{
		return Picked switch
		{
			Mode.All => true, 
			Mode.Only => Episodes.Contains(ep), 
			Mode.From => From > 0 && ep >= From, 
			Mode.Range => ep >= Lower && ep <= Upper, 
			_ => true, 
		};
	}

	public Mode ModeFromName()
	{
		return (ModeName ?? "all").ToLowerInvariant() switch
		{
			"only" => Mode.Only, 
			"from" => Mode.From, 
			"range" => Mode.Range, 
			_ => Mode.All, 
		};
	}

	public static string ModeTitle(Mode m)
	{
		return m switch
		{
			Mode.All => "全都存", 
			Mode.Only => "只存这几集", 
			Mode.From => "从第几集起", 
			Mode.Range => "某个区间", 
			_ => "全都存", 
		};
	}

	public static EpisodePick FromModeName(string? modeName, string? text)
	{
		return Parse((modeName ?? "all").ToLowerInvariant() switch
		{
			"only" => Mode.Only, 
			"from" => Mode.From, 
			"range" => Mode.Range, 
			_ => Mode.All, 
		}, text) ?? new EpisodePick
		{
			Picked = Mode.All,
			Text = (text ?? "")
		};
	}

	public static EpisodePick? Parse(Mode mode, string? text)
	{
		EpisodePick episodePick = new EpisodePick
		{
			Picked = mode
		};
		string text2 = text ?? "";
		Match match = SeasonHead.Match(text2);
		if (match.Success)
		{
			string s = new string(match.Value.Where(char.IsDigit).ToArray());
			if (int.TryParse(s, out var result) && result > 0 && result < 100)
			{
				episodePick.Season = result;
			}
			text2 = text2.Substring(match.Length);
		}
		if (mode == Mode.All)
		{
			episodePick.Text = text ?? "";
			return episodePick;
		}
		text2 = Regex.Replace(text2, "第\\s*(?=\\d)", "");
		text2 = Regex.Replace(text2, "(?<=\\d)\\s*[集话話期部]", "");
		text2 = Regex.Replace(text2, "[,，、;；|/\\s]+", " ").Trim();
		List<int> list = new List<int>();
		string[] array = text2.Split(new char[2] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text3 in array)
		{
			string[] array2 = text3.Split('.', StringSplitOptions.RemoveEmptyEntries);
			foreach (string s2 in array2)
			{
				if (int.TryParse(s2, out var result2) && result2 > 0 && result2 < 5000)
				{
					list.Add(result2);
				}
			}
		}
		bool flag = Regex.IsMatch(text2, "\\d\\s*[-~～—–]\\s*\\d");
		Match match2 = Regex.Match(text2, "(\\d{1,4})\\s*[-~～—–]\\s*(\\d{1,4})");
		switch (mode)
		{
		case Mode.Only:
			if (list.Count == 0)
			{
				return null;
			}
			foreach (Match item in Regex.Matches(text2, "(\\d{1,4})\\s*[-~～—–]\\s*(\\d{1,4})").Cast<Match>())
			{
				if (!int.TryParse(item.Groups[1].Value, out var result5) || !int.TryParse(item.Groups[2].Value, out var result6))
				{
					continue;
				}
				if (result5 > result6)
				{
					int num = result6;
					result6 = result5;
					result5 = num;
				}
				if (result6 - result5 <= 2000)
				{
					for (int k = result5; k <= result6; k++)
					{
						episodePick.Episodes.Add(k);
					}
				}
			}
			foreach (int item2 in list)
			{
				episodePick.Episodes.Add(item2);
			}
			if (episodePick.Episodes.Count == 0)
			{
				return null;
			}
			break;
		case Mode.From:
			if (list.Count == 0)
			{
				return null;
			}
			episodePick.From = list[0];
			break;
		case Mode.Range:
		{
			if (match2.Success && int.TryParse(match2.Groups[1].Value, out var result3) && int.TryParse(match2.Groups[2].Value, out var result4))
			{
				episodePick.Lower = Math.Min(result3, result4);
				episodePick.Upper = Math.Max(result3, result4);
			}
			else
			{
				if (list.Count < 2)
				{
					return null;
				}
				episodePick.Lower = Math.Min(list[0], list[1]);
				episodePick.Upper = Math.Max(list[0], list[1]);
			}
			if (episodePick.Upper - episodePick.Lower >= 3000)
			{
				return null;
			}
			break;
		}
		}
		episodePick.Text = text ?? "";
		return episodePick;
	}

	public static int? EpisodeFromName(string? name)
	{
		return ShareRules.Episode(name);
	}

	public List<QuarkItem> Apply(IEnumerable<QuarkItem> files)
	{
		List<QuarkItem> list = files.ToList();
		if (WantsAll)
		{
			return list;
		}
		return list.Where((QuarkItem it) =>
		{
			if (it.IsDir)
			{
				return true;
			}
			if (!WantsSeason(ShareRules.Season(it.Name)))
			{
				return false;
			}
			int? num = EpisodeFromName(it.Name);
			return num.HasValue && Contains(num.Value);
		}).ToList();
	}
}
