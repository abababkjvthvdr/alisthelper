using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class RankHealth
{
	public sealed class Report
	{
		public string Key { get; set; } = "";

		public string Name { get; set; } = "";

		public bool Ok { get; set; }

		public int Count { get; set; }

		public DateTime CheckedAt { get; set; } = DateTime.Now;

		public string Message { get; set; } = "";

		public string CheckedText => CheckedAt.ToString("MM-dd HH:mm");
	}

	private static readonly object Gate;

	private static Dictionary<string, Report> _reports;

	private static string StorePath => Path.Combine(AppSettings.Dir, "rank_health.json");

	static RankHealth()
	{
		Gate = new object();
		_reports = new Dictionary<string, Report>();
		try
		{
			if (!File.Exists(StorePath))
			{
				return;
			}
			List<Report> list = JsonSerializer.Deserialize<List<Report>>(File.ReadAllText(StorePath));
			if (list != null)
			{
				_reports = list.ToDictionary((Report r) => r.Key);
			}
		}
		catch
		{
		}
	}

	public static Report? Get(string key)
	{
		lock (Gate)
		{
			Report value;
			return _reports.TryGetValue(key, out value) ? value : null;
		}
	}

	public static bool IsBroken(string key)
	{
		Report? report = Get(key);
		return report != null && !report.Ok;
	}

	public static string? BrokenText(string key)
	{
		Report report = Get(key);
		if (report == null || report.Ok)
		{
			return null;
		}
		return $"{report.Name} 的抓取规则好像失效了（{report.CheckedText} 检测）\nHTML 失效，建议重新抓取。{report.Message}";
	}

	public static async Task<List<Report>> CheckAllAsync(bool announce = true, CancellationToken ct = default(CancellationToken))
	{
		List<Report> list = new List<Report> { await CheckBilibiliAsync(ct).ConfigureAwait(continueOnCapturedContext: false) };
		lock (Gate)
		{
			_reports = list.ToDictionary((Report r) => r.Key);
		}
		try
		{
			File.WriteAllText(StorePath, JsonSerializer.Serialize(_reports.Values.ToList()));
		}
		catch
		{
		}
		Log.Write("榜单自检：" + string.Join(" ", list.Select((Report r) => $"{r.Key}={(r.Ok ? "ok" : "FAIL")}/{r.Count}")));
		if (announce)
		{
			Report bad = list.FirstOrDefault((Report r) => !r.Ok);
			if (bad != null)
			{
				await Bark.SendAsync(bad.Name + "抓取失效了", "推荐页这一块会显示「HTML 失效，建议重新抓取」。原因：" + (string.IsNullOrEmpty(bad.Message) ? "拿不到数据" : bad.Message), "资源中心", ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		return list;
	}

	public static async Task<Report> CheckBilibiliAsync(CancellationToken ct = default(CancellationToken))
	{
		List<AnimePoster.Anime> items;
		try
		{
			items = await AnimePoster.RankListAsync(1, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			items = new List<AnimePoster.Anime>();
			Log.Warn("B 站国创榜自检失败：" + ex2.Message);
		}
		return new Report
		{
			Key = "bilibili",
			Name = "B 站国创榜",
			Ok = (items.Count > 0),
			Count = items.Count,
			Message = ((items.Count == 0) ? "接口没返回条目（可能改版或反爬）" : ""),
			CheckedAt = DateTime.Now
		};
	}
}
