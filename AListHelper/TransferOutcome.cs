using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AListHelper;

public sealed class TransferOutcome
{
	public bool Ok { get; set; }

	public string Message { get; set; } = "";

	public List<int> AddedEpisodes { get; set; } = new List<int>();

	public List<int> AllEpisodes { get; set; } = new List<int>();

	public long AddedBytes { get; set; }

	public string OrganizedAs { get; set; } = "";

	public bool Renamed { get; set; }

	public string UsedUrl { get; set; } = "";

	public int RemovedDuplicates { get; set; }

	public string Detail
	{
		get
		{
			List<string> list = new List<string>();
			if (Message.Length > 0)
			{
				list.Add(Message);
			}
			if (AddedEpisodes.Count == 0)
			{
				if (!Message.Contains("没有重复保存"))
				{
					list.Add("目录里本来就有这些集，没有重复保存。");
				}
			}
			else
			{
				string value = string.Join("、", AddedEpisodes.Take(12));
				list.Add((AddedEpisodes.Count > 12) ? $"新增 {AddedEpisodes.Count} 集：第 {value}… 集" : $"新增 {AddedEpisodes.Count} 集：第 {value} 集");
			}
			if (!string.IsNullOrEmpty(OrganizedAs))
			{
				list.Add("目录：" + OrganizedAs);
			}
			if (AllEpisodes.Count > 0)
			{
				list.Add($"目录里现在到第 {AllEpisodes.Max()} 集，共 {AllEpisodes.Count} 集");
			}
			if (!string.IsNullOrEmpty(UsedUrl))
			{
				list.Add("用的分享：" + UsedUrl);
			}
			return string.Join("\n", list);
		}
	}

	public static string SizeText(long bytes)
	{
		if (bytes <= 0)
		{
			return "";
		}
		double num = (double)bytes / 1073741824.0;
		return (num >= 1.0) ? (num.ToString("0.0", CultureInfo.InvariantCulture) + " GB") : (((double)bytes / 1048576.0).ToString("0", CultureInfo.InvariantCulture) + " MB");
	}
}
