using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class DailyReport
{
	public sealed class Item
	{
		public int Renamed { get; set; }

		public int Skipped { get; set; }

		public int Removed { get; set; }

		public int Failed { get; set; }
	}

	private sealed class Store
	{
		public string Day { get; set; } = "";

		public Dictionary<string, Item> Items { get; set; } = new Dictionary<string, Item>();
	}

	private static readonly object Gate = new object();

	private static string StorePath => Path.Combine(AppSettings.Dir, "daily.json");

	private static string Today => DateTime.Now.ToString("yyyy-MM-dd");

	public static Dictionary<string, Item> Load()
	{
		lock (Gate)
		{
			try
			{
				if (!File.Exists(StorePath))
				{
					return new Dictionary<string, Item>();
				}
				Store store = JsonSerializer.Deserialize<Store>(File.ReadAllText(StorePath));
				if (store == null || store.Day != Today)
				{
					return new Dictionary<string, Item>();
				}
				return store.Items ?? new Dictionary<string, Item>();
			}
			catch
			{
				return new Dictionary<string, Item>();
			}
		}
	}

	public static void Add(string show, int renamed, int skipped, int removed, int failed)
	{
		lock (Gate)
		{
			Dictionary<string, Item> dictionary = Load();
			if (!dictionary.TryGetValue(show, out var value))
			{
				value = (dictionary[show] = new Item());
			}
			value.Renamed += renamed;
			value.Skipped += skipped;
			value.Removed += removed;
			value.Failed += failed;
			try
			{
				File.WriteAllText(StorePath, JsonSerializer.Serialize(new Store
				{
					Day = Today,
					Items = dictionary
				}));
			}
			catch (Exception ex)
			{
				Log.Warn("保存日报失败：" + ex.Message);
			}
		}
	}

	public static void Reset()
	{
		lock (Gate)
		{
			try
			{
				File.WriteAllText(StorePath, JsonSerializer.Serialize(new Store
				{
					Day = Today
				}));
			}
			catch
			{
			}
		}
	}

	public static string Summary()
	{
		Dictionary<string, Item> dictionary = Load();
		if (dictionary.Count == 0)
		{
			return "今天没有任务执行";
		}
		List<string> list = new List<string>();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (var (text2, item2) in dictionary.OrderBy((KeyValuePair<string, Item> kv) => kv.Key, StringComparer.Ordinal))
		{
			num += item2.Renamed;
			num2 += item2.Failed;
			num3 += item2.Removed;
			List<string> list2 = new List<string>();
			if (item2.Renamed > 0)
			{
				list2.Add($"改名 {item2.Renamed}");
			}
			if (item2.Removed > 0)
			{
				list2.Add($"删重复 {item2.Removed}");
			}
			if (item2.Skipped > 0)
			{
				list2.Add($"跳过 {item2.Skipped}");
			}
			list2.Add($"失败 {item2.Failed}");
			list.Add("· " + text2 + "：" + string.Join("，", list2));
		}
		string text3 = $"共 {dictionary.Count} 部剧，改名 {num} 个，失败 {num2} 个";
		if (num3 > 0)
		{
			text3 += $"，删除重复 {num3} 个";
		}
		return text3 + "\n" + string.Join("\n", list);
	}

	public static Task PushSummaryAsync(CancellationToken ct = default(CancellationToken))
	{
		return Bark.SendAsync("改名日报", Summary(), "Infuse 改名", ct);
	}
}
