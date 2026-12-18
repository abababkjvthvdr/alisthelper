using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class FlatFolder
{
	public static bool IsCopySuffix(string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name);
		return Regex.IsMatch(fileNameWithoutExtension, "\\s*[(（]\\s*\\d{1,3}\\s*[)）]$") || Regex.IsMatch(fileNameWithoutExtension, "\\s*[-_ ]?[Cc]opy(\\s*\\d{1,3})?$");
	}

	public static string StripCopySuffix(string name)
	{
		string extension = Path.GetExtension(name);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name);
		fileNameWithoutExtension = Regex.Replace(fileNameWithoutExtension, "\\s*[(（]\\s*\\d{1,3}\\s*[)）]$", "");
		fileNameWithoutExtension = Regex.Replace(fileNameWithoutExtension, "\\s*[-_ ]?[Cc]opy(\\s*\\d{1,3})?$", "");
		return fileNameWithoutExtension + extension;
	}

	public static string EpisodeKey(string name)
	{
		return EpisodeKey(name, null);
	}

	public static string EpisodeKey(string name, int? folderSeason)
	{
		int? num = ShareRules.Episode(name);
		if (num.HasValue)
		{
			return "ep:" + EpiSeason(name, folderSeason) + ":" + num.Value;
		}
		string text = StripCopySuffix(name ?? "");
		int? num2 = ShareRules.Episode(text);
		if (num2.HasValue)
		{
			return "ep:" + EpiSeason(text, folderSeason) + ":" + num2.Value;
		}
		return "name:" + text.ToLowerInvariant();
	}

	private static int EpiSeason(string name, int? folderSeason)
	{
		if (folderSeason.HasValue && folderSeason.Value > 0)
		{
			return folderSeason.Value;
		}
		int num = ShareRules.Season(name);
		return (num <= 0) ? 1 : num;
	}

	public static string InsertSeasonTag(string name, int season)
	{
		string extension = Path.GetExtension(name ?? "");
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name ?? "");
		int? num = ShareRules.Episode(name);
		if (!num.HasValue)
		{
			return name ?? "";
		}
		int num2 = ShareRules.Season(name);
		if (num2 > 1)
		{
			return name ?? "";
		}
		string text = $"s{Math.Max(1, season)}e{num.Value:D2}";
		return text + extension;
	}

	public static async Task<(int Moved, int Removed, string Path)> FlattenAsync(IFileOps client, string root, IProgress<string>? log = null, CancellationToken ct = default(CancellationToken), Func<string, int?>? seasonOfFolder = null)
	{
		int moved = 0;
		int removed = 0;
		string cur = (root ?? "").TrimEnd('/');
		if (cur.Length == 0)
		{
			return (Moved: 0, Removed: 0, Path: cur);
		}
		for (int round = 0; round < 8; round++)
		{
			List<RemoteEntry> subDirs = (await client.TryListAsync(cur, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry e) => e.IsDirectory).ToList();
			if (subDirs.Count == 0)
			{
				break;
			}
			bool progressed = false;
			List<(RemoteEntry Dir, int Depth)> ordered = new List<(RemoteEntry, int)>();
			foreach (RemoteEntry d in subDirs)
			{
				string fullTop = cur.TrimEnd('/') + "/" + d.Name;
				int topSeason = (seasonOfFolder?.Invoke(d.Name)).GetValueOrDefault();
				ordered.Add((new RemoteEntry
				{
					Name = d.Name,
					Path = fullTop,
					IsDirectory = true,
					SeasonTag = ((topSeason > 0) ? topSeason : (-1))
				}, 0));
				foreach (var item in await SubDirsRecursiveAsync(client, fullTop, 0, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					RemoteEntry deep = item.Item1;
					int n = item.Item2;
					int sn = (seasonOfFolder?.Invoke(deep.Name)).GetValueOrDefault();
					deep.SeasonTag = ((sn > 0) ? sn : (-1));
					ordered.Add((deep, n));
				}
			}
			foreach (var item2 in ordered.OrderByDescending(((RemoteEntry Dir, int Depth) x) => x.Depth))
			{
				RemoteEntry sub = item2.Dir;
				string subPath = sub.Path;
				List<RemoteEntry> videos2 = (await client.TryListAsync(subPath, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry x) => !x.IsDirectory && ShareRules.IsVideo(x.Name)).ToList();
				foreach (RemoteEntry k in videos2)
				{
					RemoteEntry from = new RemoteEntry
					{
						Name = k.Name,
						Path = subPath.TrimEnd('/') + "/" + k.Name,
						IsDirectory = false,
						Size = k.Size,
						SeasonTag = ((sub.SeasonTag == 0) ? (-1) : sub.SeasonTag)
					};
					int mySeason = EpiSeason(k.Name, (sub.SeasonTag > 0) ? new int?(sub.SeasonTag) : ((int?)null));
					string myKey = EpisodeKey(k.Name, mySeason);
					List<RemoteEntry> rootEntries = await client.TryListAsync(cur, ct).ConfigureAwait(continueOnCapturedContext: false);
					RemoteEntry twin = rootEntries.Where((RemoteEntry x) => !x.IsDirectory && string.Equals(x.Name, k.Name, StringComparison.Ordinal)).FirstOrDefault((RemoteEntry x) =>
					{
						int value = EpiSeason(x.Name, null);
						return EpisodeKey(x.Name, value) == myKey;
					});
					if (twin == null && rootEntries.Any((RemoteEntry x) => !x.IsDirectory && string.Equals(x.Name, k.Name, StringComparison.Ordinal) && EpisodeKey(x.Name, EpiSeason(x.Name, null)) != myKey))
					{
						string altName = InsertSeasonTag(k.Name, mySeason);
						if (await client.MoveItemAsync(from, cur, altName, true, ct).ConfigureAwait(continueOnCapturedContext: false))
						{
							moved++;
							progressed = true;
							log?.Report("同名不同季，改名为「" + altName + "」后搬上来");
						}
						else
						{
							log?.Report("搬不上来（同名不同季）：" + from.Path);
						}
						continue;
					}
					if (twin != null)
					{
						if (k.Size <= twin.Size)
						{
							if (await client.TryDeleteAsync(from.Path, ct).ConfigureAwait(continueOnCapturedContext: false))
							{
								removed++;
							}
							continue;
						}
						if (!(await client.TryDeleteAsync(cur.TrimEnd('/') + "/" + twin.Name, ct).ConfigureAwait(continueOnCapturedContext: false)))
						{
							log?.Report("同名文件删不掉，跳过：" + twin.Path);
							continue;
						}
						removed++;
					}
					if (await client.MoveItemAsync(from, cur, k.Name, true, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						moved++;
						progressed = true;
					}
					else
					{
						log?.Report("搬不上来：" + from.Path);
					}
				}
				if ((await client.TryListAsync(subPath, ct).ConfigureAwait(continueOnCapturedContext: false)).Count == 0)
				{
					if (await client.TryDeleteDirectoryAsync(subPath, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						removed++;
					}
					else if (await client.TryDeleteAsync(subPath, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						removed++;
					}
				}
			}
			log?.Report($"第 {round} 轮：{subDirs.Count} 个子目录，搬上来 {moved} 个文件（本轮 {progressed}）");
			if (!progressed)
			{
				break;
			}
		}
		for (int round2 = 0; round2 < 4; round2++)
		{
			List<RemoteEntry> entries = await client.TryListAsync(cur, ct).ConfigureAwait(continueOnCapturedContext: false);
			List<string> empty = new List<string>();
			foreach (RemoteEntry sub2 in entries.Where((RemoteEntry e) => e.IsDirectory))
			{
				string subPath2 = cur.TrimEnd('/') + "/" + sub2.Name;
				if ((await client.TryListAsync(subPath2, ct).ConfigureAwait(continueOnCapturedContext: false)).Count == 0)
				{
					empty.Add(sub2.Path);
				}
			}
			if (empty.Count == 0)
			{
				break;
			}
			foreach (string p in empty.OrderByDescending((string x) => x.Length))
			{
				if (await client.TryDeleteDirectoryAsync(p, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					removed++;
				}
			}
		}
		log?.Report($"拍平 {cur}：搬上来 {moved} 个文件、删掉 {removed} 个空文件夹");
		return (Moved: moved, Removed: removed, Path: cur);
	}

	private static async Task<List<(RemoteEntry Dir, int Depth)>> SubDirsRecursiveAsync(IFileOps client, string dir, int depth, CancellationToken ct)
	{
		List<(RemoteEntry, int)> result = new List<(RemoteEntry, int)>();
		if (depth >= 4)
		{
			return result;
		}
		foreach (RemoteEntry sub in (await client.TryListAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry e) => e.IsDirectory))
		{
			string full = dir.TrimEnd('/') + "/" + sub.Name;
			result.Add((new RemoteEntry
			{
				Name = sub.Name,
				Path = full,
				IsDirectory = true
			}, depth + 1));
			List<(RemoteEntry, int)> list = result;
			list.AddRange(await SubDirsRecursiveAsync(client, full, depth + 1, ct).ConfigureAwait(continueOnCapturedContext: false));
		}
		return result;
	}

	public static async Task<int> DedupeAsync(IFileOps client, string dir, IProgress<string>? log = null, CancellationToken ct = default(CancellationToken))
	{
		List<RemoteEntry> videos = (await client.TryListAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry e) => !e.IsDirectory && ShareRules.IsVideo(e.Name)).ToList();
		List<string> victims = new List<string>();
		foreach (IGrouping<string, RemoteEntry> g in from v in videos
			group v by EpisodeKey(v.Name))
		{
			List<RemoteEntry> ordered = (from v in g
				orderby v.Size descending, IsCopySuffix(v.Name)
				select v).ThenBy((RemoteEntry v) => v.Name, StringComparer.Ordinal).ToList();
			victims.AddRange(from v in ordered.Skip(1)
				select v.Path);
		}
		int removed = 0;
		foreach (string p in victims)
		{
			if (await client.TryDeleteAsync(p, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				removed++;
			}
		}
		if (removed > 0)
		{
			log?.Report($"同集去重：删掉 {removed} 个（每集留体积最大的）");
		}
		return removed;
	}
}
