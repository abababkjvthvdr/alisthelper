using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class ManualOrganize
{
	public sealed class Result
	{
		public string FinalName = "";

		public bool Renamed;

		public List<string> Lines = new List<string>();

		public string Note = "";

		public int RenamedCount;

		public int SkippedCount;

		public int FailedCount;

		public int MovedCount;

		public int RemovedDirCount;

		public int KeptByName;
	}

	private sealed class FolderInfo
	{
		public string Path = "";

		public int? Season;

		public string Name = "";

		public int Depth;
	}

	public static int? FolderSeason(string? raw)
	{
		if (string.IsNullOrWhiteSpace(raw))
		{
			return null;
		}
		int? num = SeasonIn(raw);
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			if (true)
			{
				return valueOrDefault;
			}
		}
		string[] array = new string[2] { "^[【\\[（(「]([^】\\]）)」]{1,40})[】\\]）)」]", "[【\\[（(「]([^】\\]）)」]{1,40})[】\\]）)」]" };
		foreach (string pattern in array)
		{
			Match match = Regex.Match(raw, pattern);
			if (!match.Success)
			{
				continue;
			}
			num = SeasonIn(match.Groups[1].Value);
			if (num.HasValue)
			{
				int valueOrDefault2 = num.GetValueOrDefault();
				if (true)
				{
					return valueOrDefault2;
				}
			}
		}
		return null;
	}

	private static int? SeasonIn(string raw)
	{
		char[] array = raw.ToCharArray();
		for (int i = 0; i < array.Length; i++)
		{
			char c = array[i];
			if (c >= '！' && c <= '～')
			{
				array[i] = (char)(c - 65248);
			}
			else if (c == '\u3000')
			{
				array[i] = ' ';
			}
		}
		string text = new string(array);
		string[] array2 = new string[5] { "^s\\s*0*(\\d{1,3})(?![0-9])", "^season\\s*0*(\\d{1,3})(?![0-9])", "part\\s*0*(\\d{1,3})(?![0-9])", "第\\s*0*(\\d{1,3})\\s*[季部]", "(?:^|[\\s\\[【(（_-])0*(\\d{1,3})\\s*[季部]" };
		foreach (string pattern in array2)
		{
			Match match = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
			if (match.Success && int.TryParse(match.Groups[1].Value, out var result) && result > 0 && result < 100)
			{
				return result;
			}
		}
		if (text.Contains('季') || text.Contains('部'))
		{
			string s = text.Replace("第", "").Replace("季", "").Replace("部", "")
				.Replace("【", "")
				.Replace("】", "")
				.Trim();
			int? num = ShareRules.ChineseNumber(s);
			if (num.HasValue)
			{
				int valueOrDefault = num.GetValueOrDefault();
				if (valueOrDefault > 0 && valueOrDefault < 100)
				{
					return valueOrDefault;
				}
			}
		}
		return null;
	}

	public static string CleanShowBase(string? raw)
	{
		string text = raw ?? "";
		string[] array = new string[9] { "\\d+\\s*[-~－—]\\s*\\d+\\s*季(全集)?", "全\\s*\\d+\\s*季", "\\d+\\s*季(全集)?", "全集", "\\+\\s*电影(版)?", "电影版", "中英双字|中英字幕|中文字幕|双语字幕|简繁字幕|简中|繁中|双字|中字", "(美剧|英剧|韩剧|日剧|泰剧|国产剧|港剧|台剧)", "(?i)\\b(4k|8k|2160p?|1080p?|720p?|hdr|web-?dl|bluray|remux)\\b" };
		foreach (string pattern in array)
		{
			text = Regex.Replace(text, pattern, " ");
		}
		text = text.Trim(new char[12]
		{
			' ', '+', '-', '_', '·', '、', ',', '，', '.', '。',
			'~', '～'
		});
		text = Regex.Replace(text, "\\s{2,}", " ");
		return string.IsNullOrEmpty(text) ? (raw ?? "") : text;
	}

	public static async Task<Result> OrganizeAsync(IFileOps client, string root, string showName, string officialName, bool moveToRoot = true, IProgress<string>? log = null, CancellationToken ct = default(CancellationToken))
	{
		Result res = new Result();
		string cur = (root ?? "").TrimEnd('/');
		if (cur.Length == 0)
		{
			res.Note = "路径为空";
			return res;
		}
		if (!string.IsNullOrWhiteSpace(officialName))
		{
		}
		string currentName = (res.FinalName = (showName ?? "").Trim());
		string fileBase = Regex.Replace(currentName, "\\s*\\{[^}]*\\}\\s*$", "").Trim();
		if (fileBase.Length == 0)
		{
			fileBase = currentName;
		}
		List<FolderInfo> folders = new List<FolderInfo>();
		HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
		folders.Add(new FolderInfo
		{
			Path = cur,
			Season = null,
			Name = currentName,
			Depth = 0
		});
		visited.Add(cur);
		int head = 0;
		while (head < folders.Count && folders.Count < 200)
		{
			FolderInfo folder = folders[head];
			head++;
			List<RemoteEntry> items;
			try
			{
				items = await client.TryListAsync(folder.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
				continue;
			}
			foreach (RemoteEntry item in items.Where((RemoteEntry i) => i.IsDirectory))
			{
				string full = folder.Path.TrimEnd('/') + "/" + item.Name;
				if (visited.Add(full))
				{
					int? season = FolderSeason(item.Name) ?? folder.Season;
					if (season.HasValue)
					{
						folders.Add(new FolderInfo
						{
							Path = full,
							Season = season,
							Name = item.Name,
							Depth = folder.Depth + 1
						});
					}
				}
			}
		}
		log?.Report($"【整理】{cur}：共 {folders.Count} 层目录");
		foreach (FolderInfo folder2 in folders)
		{
			List<RemoteEntry> files;
			try
			{
				files = await client.TryListAsync(folder2.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
				continue;
			}
			List<RemoteEntry> videos = files.Where((RemoteEntry remoteEntry) => !remoteEntry.IsDirectory && ShareRules.IsVideo(remoteEntry.Name)).ToList();
			int? season2 = folder2.Season;
			Dictionary<string, string> videoTargets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			Dictionary<EpKey, string> episodeTargets = new Dictionary<EpKey, string>();
			List<(string Path, string From, string To)> plans = new List<(string, string, string)>();
			foreach (RemoteEntry v in videos)
			{
				EpKey? key = EpKey.FromFileName(v.Name, season2);
				if (!key.HasValue)
				{
					res.SkippedCount++;
					continue;
				}
				string ext = Path.GetExtension(v.Name).TrimStart('.');
				string stem = fileBase + " " + key.Value.Tag;
				string target = ((ext.Length == 0) ? stem : (stem + "." + ext));
				videoTargets[Path.GetFileNameWithoutExtension(v.Name)] = stem;
				episodeTargets[key.Value] = stem;
				if (string.Equals(target, v.Name, StringComparison.Ordinal) || IsNormalizedName(v.Name, fileBase, key.Value))
				{
					res.SkippedCount++;
				}
				else
				{
					plans.Add((v.Path, v.Name, target));
				}
			}
			foreach (RemoteEntry f in files.Where((RemoteEntry remoteEntry) => !remoteEntry.IsDirectory && IsSubtitleName(remoteEntry.Name)))
			{
				string ext2 = Path.GetExtension(f.Name).TrimStart('.');
				string stem2 = Path.GetFileNameWithoutExtension(f.Name);
				string want = (videoTargets.TryGetValue(stem2, out string w1) ? w1 : null);
				if (want == null)
				{
					EpKey? k = EpKey.FromFileName(f.Name, season2);
					if (k.HasValue && episodeTargets.TryGetValue(k.Value, out string w2))
					{
						want = w2;
					}
					w2 = null;
				}
				if (want != null)
				{
					string target2 = ((ext2.Length == 0) ? want : (want + "." + ext2));
					if (!string.Equals(target2, f.Name, StringComparison.Ordinal))
					{
						plans.Add((f.Path, f.Name, target2));
						w1 = null;
					}
				}
			}
			foreach (var (path, from, to) in plans)
			{
				if (await client.TryRenameAsync(path, to, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					res.RenamedCount++;
					res.Lines.Add(from + " → " + to);
				}
				else
				{
					res.FailedCount++;
					res.Lines.Add(from + " → " + to + "（失败）");
				}
			}
		}
		if (moveToRoot)
		{
			HashSet<string> rootNames = new HashSet<string>(StringComparer.Ordinal);
			try
			{
				foreach (RemoteEntry e in await client.TryListAsync(cur, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					rootNames.Add(e.Name);
				}
			}
			catch
			{
			}
			foreach (FolderInfo folder3 in folders.OrderByDescending((FolderInfo folderInfo) => folderInfo.Depth))
			{
				if (string.Equals(folder3.Path, cur, StringComparison.Ordinal))
				{
					continue;
				}
				List<RemoteEntry> items2;
				try
				{
					items2 = await client.TryListAsync(folder3.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch
				{
					continue;
				}
				List<RemoteEntry> movable = items2.Where((RemoteEntry i) => !i.IsDirectory && (ShareRules.IsVideo(i.Name) || IsSubtitleName(i.Name))).ToList();
				foreach (RemoteEntry f2 in movable)
				{
					if (rootNames.Contains(f2.Name))
					{
						res.KeptByName++;
					}
					else if (await client.MoveItemAsync(f2, cur, f2.Name, true, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						res.MovedCount++;
						rootNames.Add(f2.Name);
					}
					else
					{
						res.FailedCount++;
						res.Lines.Add("搬进剧名目录失败：" + folder3.Name + "/" + f2.Name);
					}
				}
				if (await RemoveFolderIfEmptyAsync(client, folder3.Path, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					res.RemovedDirCount++;
					res.Lines.Add("删除空文件夹：" + folder3.Name);
				}
			}
		}
		res.Renamed = res.FailedCount == 0;
		string summary = $"改名 {res.RenamedCount} 个";
		if (res.SkippedCount > 0)
		{
			summary += $"，已规范 {res.SkippedCount} 个";
		}
		if (res.MovedCount > 0)
		{
			summary += $"，搬进剧名目录 {res.MovedCount} 个";
		}
		if (res.RemovedDirCount > 0)
		{
			summary += $"，删空文件夹 {res.RemovedDirCount} 个";
		}
		if (res.KeptByName > 0)
		{
			summary += $"，重名没搬 {res.KeptByName} 个";
		}
		if (res.FailedCount > 0)
		{
			summary += $"，失败 {res.FailedCount} 个";
		}
		res.Note = currentName + "：" + summary;
		log?.Report("【整理】" + res.Note);
		return res;
	}

	public static async Task<bool> RemoveFolderIfEmptyAsync(IFileOps client, string path, CancellationToken ct = default(CancellationToken), int attempts = 4)
	{
		for (int attempt = 0; attempt < attempts; attempt++)
		{
			List<RemoteEntry> left;
			try
			{
				left = await client.TryListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
				left = new List<RemoteEntry>();
			}
			if (left.Count == 0)
			{
				if (await client.TryDeleteDirectoryAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					return true;
				}
				if (await client.TryDeleteAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					return true;
				}
			}
			if (attempt < attempts - 1)
			{
				await Task.Delay(1200, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		return false;
	}

	public static bool IsNormalizedName(string? name, string baseName, EpKey key)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name ?? "");
		if (fileNameWithoutExtension.Length == 0)
		{
			return false;
		}
		string pattern = "^" + Regex.Escape(baseName) + "\\s*[sS](\\d{1,3})\\s*[eE](\\d{1,4})$";
		Match match = Regex.Match(fileNameWithoutExtension, pattern);
		if (!match.Success)
		{
			return false;
		}
		if (!int.TryParse(match.Groups[1].Value, out var result))
		{
			return false;
		}
		if (!int.TryParse(match.Groups[2].Value, out var result2))
		{
			return false;
		}
		return result == key.Season && result2 == key.Episode;
	}

	public static bool IsSubtitleName(string? name)
	{
		switch (Path.GetExtension(name ?? "").TrimStart('.').ToLowerInvariant())
		{
		case "sup":
		case "ass":
		case "srt":
		case "ssa":
		case "vtt":
		case "sub":
		case "idx":
			return true;
		default:
			return false;
		}
	}
}
