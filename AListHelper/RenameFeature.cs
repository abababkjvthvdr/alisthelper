using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AListHelper.Views;

namespace AListHelper;

public sealed class RenameFeature
{
	private readonly ResourceStore _store;

	private readonly AppSettings _cfg;

	public RenameOutcome? LastOutcome { get; private set; }

	public RenameFeature(ResourceStore? store = null)
	{
		_store = store ?? ResourceStore.Shared;
		_cfg = AppServices.Settings;
	}

	public RenameFeature(AppSettings cfg)
	{
		_cfg = cfg;
		_store = ResourceStore.Shared;
	}

	private OpenListClient Client()
	{
		return OpenListClient.FromSettings();
	}

	public Task<List<RenamePlanItem>> PlanAsync(IEnumerable<string>? rootPaths = null, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return PlanAsync(rootPaths, null, progress, ct);
	}

	public async Task<List<RenamePlanItem>> PlanAsync(IEnumerable<string>? rootPaths, bool? forceMovie, IProgress<string>? progress, CancellationToken ct = default(CancellationToken), string? showNameOverride = null)
	{
		AppSettings cfg = AppServices.Settings;
		OpenListClient client = Client();
		List<RenamePlanItem> plan = new List<RenamePlanItem>();
		List<string> roots = (from r in rootPaths ?? DefaultRoots(cfg)
			where !string.IsNullOrWhiteSpace(r)
			select NormalizeRoot(r.Trim())).Distinct().ToList();
		foreach (string root in roots)
		{
			ct.ThrowIfCancellationRequested();
			progress?.Report("读取目录：" + root);
			List<RemoteEntry> entries = await client.TryListAsync(root, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (entries.Count == 0)
			{
				progress?.Report("目录不存在或为空：" + root);
				continue;
			}
			List<RemoteEntry> showDirs = entries.Where((RemoteEntry e) => e.IsDirectory).ToList();
			List<RemoteEntry> looseVideos = entries.Where((RemoteEntry e) => !e.IsDirectory && ShareRules.IsVideo(e.Name)).ToList();
			if (looseVideos.Count > 0)
			{
				await ShowRootAsync(plan, cfg, root, showNameOverride ?? NamingRules.CleanShow(root.Split('/').Last()), forceMovie == true, looseVideos, new List<RemoteEntry>(), progress, ct).ConfigureAwait(continueOnCapturedContext: false);
				continue;
			}
			foreach (RemoteEntry dir in showDirs)
			{
				ct.ThrowIfCancellationRequested();
				if (ShareRules.IsGenericFolderName(dir.Name))
				{
					foreach (RemoteEntry showDir in (await client.TryListAsync(dir.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry e) => e.IsDirectory))
					{
						ct.ThrowIfCancellationRequested();
						bool isMovieFolder = MediaFolder.FromStored(dir.Name).IsMovie;
						List<RemoteEntry> showEntries = await client.TryListAsync(showDir.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
						progress?.Report("扫描：" + showDir.Path);
						await ShowRootAsync(looseVideos: showEntries.Where((RemoteEntry e) => !e.IsDirectory && ShareRules.IsVideo(e.Name)).ToList(), subDirs: showEntries.Where((RemoteEntry e) => e.IsDirectory).ToList(), plan: plan, cfg: cfg, showPath: showDir.Path, show: showNameOverride ?? NamingRules.CleanShow(showDir.Name), guessMovie: forceMovie ?? (isMovieFolder || RootLooksLikeMovies(root)), progress: progress, ct: ct).ConfigureAwait(continueOnCapturedContext: false);
					}
				}
				else
				{
					List<RemoteEntry> tree = await client.TryListAsync(dir.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
					progress?.Report("扫描：" + dir.Path);
					await ShowRootAsync(looseVideos: tree.Where((RemoteEntry e) => !e.IsDirectory && ShareRules.IsVideo(e.Name)).ToList(), subDirs: tree.Where((RemoteEntry e) => e.IsDirectory).ToList(), plan: plan, cfg: cfg, showPath: dir.Path, show: showNameOverride ?? NamingRules.CleanShow(dir.Name), guessMovie: forceMovie ?? RootLooksLikeMovies(root), progress: progress, ct: ct).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
		}
		progress?.Report($"共 {plan.Count} 项（其中删除 {Enumerable.Count(plan, (RenamePlanItem p) => p.Delete)} 项）");
		return plan;
	}

	private static string NormalizeRoot(string raw)
	{
		string text = (raw ?? "").Trim().Replace("\\", "/").Trim('"');
		if (text.StartsWith("/dav", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(4);
		}
		if (!text.StartsWith("/"))
		{
			text = "/" + text;
		}
		text = Regex.Replace(text, "/{2,}", "/");
		if (text.Length > 1)
		{
			text = text.TrimEnd('/');
		}
		return text;
	}

	private static bool RootLooksLikeMovies(string root)
	{
		return root.ToLowerInvariant().Contains("/movies") || root.Replace("\\", "/").Split('/').Any((string s) => s == "电影");
	}

	public static List<string> DefaultRoots(AppSettings cfg)
	{
		List<string> list = new List<string>();
		string[] array = cfg.RenameRoots ?? Array.Empty<string>();
		foreach (string text in array)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				list.Add(text);
			}
		}
		return list;
	}

	public async Task<PatrolResult> RunTimedAsync(string root, bool movieMode, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken), string? timeSlot = null)
	{
		AppSettings cfg = AppServices.Settings;
		root = NormalizeRoot(root);
		string doneKey = (string.IsNullOrWhiteSpace(timeSlot) ? root : (root + "|" + timeSlot));
		if (cfg.RenameDoneToday(doneKey))
		{
			return new PatrolResult
			{
				Summary = root + " 这个时间点今天已经改过了",
				Detail = "同一个目录的同一个时间点一天只跑一次。"
			};
		}
		progress?.Report($"扫描 {root}（{(movieMode ? "电影模式" : "剧集模式")}）…");
		List<RenamePlanItem> plan = await PlanAsync(new string[1] { root }, movieMode, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (plan.Count == 0)
		{
			return new PatrolResult
			{
				Summary = "没有需要改名的文件",
				Detail = root + " 里已经没有需要改的文件名了。"
			};
		}
		RenameOutcome outcome = await ExecuteAsync(plan, null, ct).ConfigureAwait(continueOnCapturedContext: false);
		cfg.MarkRenameDone(doneKey);
		try
		{
			SettingsStore.SaveIfDirty();
		}
		catch
		{
		}
		string summary = $"{(movieMode ? "电影模式" : "剧集模式")}改名：成功 {outcome.Renamed} 个，跳过 {outcome.Skipped} 个" + ((outcome.Removed > 0) ? $"，删除重复 {outcome.Removed} 个" : "") + ((outcome.Failed > 0) ? $"，失败 {outcome.Failed} 个" : "");
		string detail = string.Join("\n", outcome.Details);
		Log.Write("定时改名 " + root + "：" + summary);
		return new PatrolResult
		{
			Summary = summary,
			Detail = detail
		};
	}

	private async Task ShowRootAsync(List<RenamePlanItem> plan, AppSettings cfg, string showPath, string show, bool guessMovie, List<RemoteEntry> looseVideos, List<RemoteEntry> subDirs, IProgress<string>? progress, CancellationToken ct)
	{
		bool isMovie = guessMovie;
		string learned = (_store.TmdbKindCache.TryGetValue(show, out string kind) ? kind : null);
		if (learned != null)
		{
			isMovie = learned == "movie";
		}
		else if (subDirs.Count > 0)
		{
			isMovie = false;
		}
		else if (ResourceCenterHelpers.LooksLikeMovieName(show))
		{
			isMovie = true;
		}
		int episodic = Enumerable.Count(looseVideos, (RemoteEntry v) => ShareRules.Episode(v.Name).HasValue);
		bool seasonDirs = subDirs.Any((RemoteEntry d) => NamingRules.SeasonNumberInFolder(d.Name).HasValue);
		if (isMovie && ((episodic >= 2) | seasonDirs))
		{
			progress?.Report($"{show}：有 {episodic} 个带集号的视频、{subDirs.Count} 个子文件夹，是剧集 → 电影模式已跳过，不动任何文件");
			isMovie = false;
		}
		if (isMovie)
		{
			await PlanMovieAsync(plan, showPath, show, looseVideos, subDirs, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		else
		{
			await PlanSeriesAsync(plan, showPath, show, looseVideos, subDirs, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private async Task PlanSeriesAsync(List<RenamePlanItem> plan, string showPath, string show, List<RemoteEntry> looseVideos, List<RemoteEntry> subDirs, IProgress<string>? progress, CancellationToken ct)
	{
		Dictionary<int, List<RemoteEntry>> seasonVideos = new Dictionary<int, List<RemoteEntry>>();
		foreach (RemoteEntry v in looseVideos)
		{
			Add(Math.Max(1, ShareRules.Season(v.Name)), v);
		}
		foreach (RemoteEntry d in subDirs)
		{
			ct.ThrowIfCancellationRequested();
			int? season = NamingRules.SeasonNumberInFolder(d.Name);
			List<RemoteEntry> vids = (await Client().TryListAsync(d.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry e) => !e.IsDirectory && ShareRules.IsVideo(e.Name)).ToList();
			if (season.HasValue && vids.Count > 0)
			{
				foreach (RemoteEntry v2 in vids)
				{
					Add(Math.Max(1, season.Value), v2);
				}
				continue;
			}
			if (vids.Count == 0)
			{
				progress?.Report("跳过（里面没有视频）：" + d.Path);
				continue;
			}
			foreach (RemoteEntry v3 in vids)
			{
				int fileSeason = Math.Max(1, ShareRules.Season(v3.Name));
				Add(fileSeason, v3);
				plan.Add(new RenamePlanItem
				{
					Kind = "剧集",
					Show = show,
					Folder = showPath,
					Path = v3.Path,
					OldName = v3.Name,
					NewName = ShareRules.SeriesFileName(show, fileSeason, TimedRenameHelper.EpisodeNumber(v3.Name).GetValueOrDefault(), v3.Extension),
					MoveToDir = showPath,
					Selected = false,
					Result = "壳目录收平（默认不勾）"
				});
			}
		}
		HashSet<string> reserved = new HashSet<string>(StringComparer.Ordinal);
		foreach (KeyValuePair<int, List<RemoteEntry>> item in seasonVideos.OrderBy((KeyValuePair<int, List<RemoteEntry>> kv) => kv.Key))
		{
			item.Deconstruct(out var key, out var value);
			int season2 = key;
			List<RemoteEntry> videos = value;
			List<IGrouping<int?, RemoteEntry>> groups = (from remoteEntry in videos
				group remoteEntry by TimedRenameHelper.EpisodeNumber(remoteEntry.Name)).ToList();
			List<IGrouping<int?, RemoteEntry>> numbered = (from grouping in groups
				where grouping.Key.HasValue
				orderby grouping.Key
				select grouping).ToList();
			List<RemoteEntry> unknown = groups.Where((IGrouping<int?, RemoteEntry> grouping) => !grouping.Key.HasValue).SelectMany((IGrouping<int?, RemoteEntry> result) => result).OrderBy((RemoteEntry remoteEntry) => remoteEntry.Name, Comparer<string>.Create(NamingRules.NaturalCompare))
				.ToList();
			if (videos.Count >= 4 && numbered.Count > 0 && numbered.Max((IGrouping<int?, RemoteEntry> source) => source.Count()) * 2 > videos.Count)
			{
				progress?.Report(show + "：集号解析异常，改为按顺序编号");
				List<RemoteEntry> ordered = (from source in videos.GroupBy((RemoteEntry remoteEntry) => ShareRules.Episode(remoteEntry.Name)?.ToString() ?? remoteEntry.Name, StringComparer.Ordinal)
					select source.OrderByDescending((RemoteEntry remoteEntry) => remoteEntry.Size).ThenBy((RemoteEntry remoteEntry) => remoteEntry.Name, StringComparer.Ordinal).First()).OrderBy((RemoteEntry remoteEntry) => remoteEntry.Name, Comparer<string>.Create(NamingRules.NaturalCompare)).ToList();
				int i = 0;
				while (i < ordered.Count)
				{
					RemoteEntry v4 = ordered[i];
					plan.Add(new RenamePlanItem
					{
						Kind = "剧集",
						Show = show,
						Folder = showPath,
						Path = v4.Path,
						OldName = v4.Name,
						NewName = ShareRules.SeriesFileName(show, season2, i + 1, v4.Extension),
						MoveToDir = showPath,
						Reserved = reserved
					});
					key = i++;
				}
				continue;
			}
			foreach (IGrouping<int?, RemoteEntry> g in numbered)
			{
				string target = ShareRules.SeriesFileName(show, season2, g.Key.Value, g.First().Extension);
				List<RemoteEntry> ranked = (from remoteEntry in g
					orderby remoteEntry.Size descending, remoteEntry.Name == target descending
					select remoteEntry).ThenBy((RemoteEntry remoteEntry) => remoteEntry.Name, StringComparer.Ordinal).ToList();
				foreach (RemoteEntry v5 in ranked)
				{
					bool keeper = v5 == ranked[0];
					bool already = keeper && v5.Name == target && SameDir(v5.Path, showPath);
					plan.Add(new RenamePlanItem
					{
						Kind = "剧集",
						Show = show,
						Folder = showPath,
						Path = v5.Path,
						OldName = v5.Name,
						NewName = (keeper ? target : v5.Name),
						MoveToDir = (keeper ? showPath : ""),
						Delete = !keeper,
						Reserved = reserved,
						Result = (keeper ? (already ? "已符合命名" : "") : $"第 {g.Key} 集重复，保留「{ranked[0].Name}」"),
						Selected = (keeper && !already)
					});
				}
			}
			foreach (RemoteEntry v6 in unknown)
			{
				plan.Add(new RenamePlanItem
				{
					Kind = "剧集",
					Show = show,
					Folder = showPath,
					Path = v6.Path,
					OldName = v6.Name,
					NewName = v6.Name,
					Selected = false,
					Result = "认不出集号，保持原样"
				});
			}
		}
		void Add(int key2, RemoteEntry item)
		{
			if (!seasonVideos.TryGetValue(key2, out List<RemoteEntry> value2))
			{
				value2 = new List<RemoteEntry>();
				seasonVideos[key2] = value2;
			}
			value2.Add(item);
		}
	}

	private async Task PlanMovieAsync(List<RenamePlanItem> plan, string showPath, string show, List<RemoteEntry> looseVideos, List<RemoteEntry> subDirs, IProgress<string>? progress, CancellationToken ct)
	{
		List<RemoteEntry> videos = new List<RemoteEntry>(looseVideos);
		foreach (RemoteEntry d in subDirs)
		{
			ct.ThrowIfCancellationRequested();
			foreach (RemoteEntry v in (await Client().TryListAsync(d.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry e) => !e.IsDirectory && ShareRules.IsVideo(e.Name)))
			{
				videos.Add(v);
				plan.Add(new RenamePlanItem
				{
					Kind = "电影",
					Show = show,
					Folder = showPath,
					Path = v.Path,
					OldName = v.Name,
					NewName = v.Name,
					MoveToDir = showPath,
					Selected = false,
					Result = "壳目录收平（默认不勾）"
				});
			}
		}
		if (videos.Count == 0)
		{
			progress?.Report(show + "：没有视频，跳过");
			return;
		}
		Dictionary<string, string> targets = NamingRules.MovieTargetNames(show, videos);
		HashSet<string> reserved = targets.Values.ToHashSet(StringComparer.Ordinal);
		foreach (RemoteEntry v2 in videos)
		{
			if (targets.TryGetValue(v2.Path, out string target))
			{
				bool already = string.Equals(v2.ParentPath.TrimEnd('/'), showPath.TrimEnd('/'), StringComparison.Ordinal) && v2.Name == target;
				plan.Add(new RenamePlanItem
				{
					Kind = "电影",
					Show = show,
					Folder = showPath,
					Path = v2.Path,
					OldName = v2.Name,
					NewName = target,
					MoveToDir = showPath,
					Selected = !already,
					Reserved = reserved,
					Result = (already ? "已符合命名" : "")
				});
			}
			else
			{
				plan.Add(new RenamePlanItem
				{
					Kind = "电影",
					Show = show,
					Folder = showPath,
					Path = v2.Path,
					OldName = v2.Name,
					NewName = v2.Name,
					Delete = true,
					Result = "同一版本重复，保留最大的那份"
				});
			}
			target = null;
		}
	}

	public async Task<List<RenameRow>> PlanAsync(string rootPath, bool skipArchives, bool skipSmall, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken), bool? forceMovie = null)
	{
		_cfg.SkipArchives = skipArchives;
		List<RenamePlanItem> plan = await PlanAsync(string.IsNullOrWhiteSpace(rootPath) ? null : new string[1] { rootPath }, forceMovie, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
		List<RenameRow> rows = new List<RenameRow>();
		foreach (RenamePlanItem p in plan)
		{
			RenameRow row = new RenameRow
			{
				Selected = (p.Selected && !p.Delete),
				OldName = p.OldName,
				NewName = (p.Delete ? p.OldName : p.NewName),
				Folder = p.Show,
				Episode = ExtractEpisode(p.OldName),
				Kind = ((p.Kind == "电影") ? "movie" : "tv"),
				Path = p.Path,
				Size = 0L,
				Note = p.Result,
				MoveToDir = p.MoveToDir,
				Delete = p.Delete
			};
			string state;
			if (p.Delete)
			{
				state = "已符合格式";
			}
			else if (p.Result == "已符合命名")
			{
				state = "已符合格式";
			}
			else
			{
				state = (p.Selected ? "待改名" : "已符合格式");
			}
			row.State = state;
			if (skipSmall && p.Delete && p.Result.Contains("重复"))
			{
				row.State = "已符合格式";
			}
			if (skipSmall && !p.Delete && IsSmall(Path.GetFileName(p.Path)))
			{
				row.State = "太小的片段";
				row.Selected = false;
				row.Note = $"小于 {_cfg.EffectiveMinVideoMB}MB，不参与改名";
			}
			rows.Add(row);
		}
		return rows;
	}

	private static string ExtractEpisode(string? name)
	{
		int? num = ShareRules.Episode(name);
		if (num.HasValue)
		{
			return num.Value.ToString();
		}
		return TimedRenameHelper.EpisodeNumber(name)?.ToString() ?? "";
	}

	private bool IsSmall(string name)
	{
		return false;
	}

	public async Task<PatrolResult> ExecuteAsync(IReadOnlyList<RenameRow> rows, IProgress<RenameProgress>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		List<RenameRow> targets = rows.Where((RenameRow r) => r.Selected && r.NeedsRename).ToList();
		if (targets.Count == 0)
		{
			return new PatrolResult
			{
				Summary = "没有勾选要改名的文件",
				Detail = "勾选「待改名」的行再点「开始改名」。"
			};
		}
		OpenListClient client = Client();
		int done = 0;
		int ok = 0;
		int failed = 0;
		List<string> details = new List<string>();
		List<string> needDirs = (from r in targets
			select r.MoveToDir into d
			where !string.IsNullOrEmpty(d)
			select d).Distinct().ToList();
		foreach (string dir in needDirs)
		{
			try
			{
				await client.MakeCollectionAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Log.Warn("建目录失败 " + dir + "：" + ex.Message);
			}
		}
		progress?.Report(new RenameProgress
		{
			Text = $"正在改名 0/{targets.Count}…",
			Done = 0,
			Total = targets.Count
		});
		foreach (RenameRow row in targets)
		{
			ct.ThrowIfCancellationRequested();
			RemoteEntry src = new RemoteEntry
			{
				Name = row.OldName,
				Path = row.Path
			};
			string parent = (string.IsNullOrEmpty(row.MoveToDir) ? src.ParentPath : DavClient.NormalizePath(row.MoveToDir));
			string state;
			string result;
			try
			{
				bool renamed;
				if (!(src.Name == row.NewName))
				{
					renamed = ((!SameDirPath(row.Path, parent)) ? (await client.MoveItemAsync(src, parent, row.NewName, ct).ConfigureAwait(continueOnCapturedContext: false)) : (await client.TryRenameAsync(row.Path, row.NewName, ct).ConfigureAwait(continueOnCapturedContext: false)));
				}
				else
				{
					bool flag = SameDirPath(row.Path, parent);
					bool flag2 = flag;
					if (!flag2)
					{
						flag2 = await client.MoveItemAsync(src, parent, row.NewName, ct).ConfigureAwait(continueOnCapturedContext: false);
					}
					renamed = flag2;
				}
				if (renamed)
				{
					ok++;
					state = "完成";
					result = "已完成";
					DailyReport.Add(row.Folder, 1, 0, 0, 0);
					if (details.Count < 200)
					{
						details.Add(row.OldName + " → " + row.NewName);
					}
					try
					{
						foreach (RemoteEntry sub in await client.TryListAsync(parent, ct).ConfigureAwait(continueOnCapturedContext: false))
						{
							if (sub.IsDirectory || string.Equals(sub.Name, row.NewName, StringComparison.OrdinalIgnoreCase))
							{
								continue;
							}
							string subTarget = ShareRules.SidecarTargetName(sub.Name, row.OldName, row.NewName);
							if (!string.IsNullOrEmpty(subTarget) && !string.Equals(subTarget, sub.Name, StringComparison.Ordinal))
							{
								RemoteEntry subSrc = new RemoteEntry
								{
									Name = sub.Name,
									Path = sub.Path
								};
								if (await client.MoveItemAsync(subSrc, parent, subTarget, ct).ConfigureAwait(continueOnCapturedContext: false) && details.Count < 200)
								{
									details.Add("  字幕 " + sub.Name + " → " + subTarget);
								}
							}
						}
					}
					catch (Exception ex2)
					{
						Log.Warn("跟随改名（字幕）失败：" + ex2.Message);
					}
				}
				else
				{
					failed++;
					state = "失败";
					result = "失败：目标已存在或接口拒绝";
					DailyReport.Add(row.Folder, 0, 0, 0, 1);
				}
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex4)
			{
				failed++;
				state = "失败";
				result = "失败：" + ex4.Message;
				DailyReport.Add(row.Folder, 0, 0, 0, 1);
			}
			done++;
			progress?.Report(new RenameProgress
			{
				Text = $"正在改名 {done}/{targets.Count}…",
				Done = done,
				Total = targets.Count,
				Updated = 
				{
					new RenameRowUpdate
					{
						Row = row,
						Path = row.Path,
						State = state,
						Result = result
					}
				}
			});
		}
		string summary = $"改名 {ok} 个" + ((failed > 0) ? $"，失败 {failed} 个" : "");
		Log.Write("改名完成：" + summary);
		List<string> detail = new List<string> { summary };
		if (details.Count > 0)
		{
			detail.AddRange(details.Take(50));
		}
		if (failed > 0)
		{
			detail.Add(Environment.NewLine + "失败的行可以在「结果」列看到原因；网盘里原有的文件没有被删除。");
		}
		return new PatrolResult
		{
			Summary = summary,
			Detail = string.Join(Environment.NewLine, detail)
		};
	}

	private static bool SameDirPath(string path, string dir)
	{
		string text = path ?? "";
		int num = text.LastIndexOf('/');
		string raw = ((num <= 0) ? "/" : text.Substring(0, num));
		return string.Equals(DavClient.NormalizePath(raw), DavClient.NormalizePath(dir), StringComparison.Ordinal);
	}

	public async Task<RenameOutcome> ExecuteAsync(IEnumerable<RenamePlanItem> plan, IProgress<(int Done, int Total, string Item)>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		List<RenamePlanItem> items = plan.Where((RenamePlanItem p) => p.Selected).ToList();
		RenameOutcome outcome = new RenameOutcome();
		if (items.Count == 0)
		{
			outcome.Message = "没有勾选要改名的项";
			LastOutcome = outcome;
			return outcome;
		}
		OpenListClient client = Client();
		int done = 0;
		foreach (RenamePlanItem item in items.Where((RenamePlanItem p) => p.Delete).ToList())
		{
			ct.ThrowIfCancellationRequested();
			try
			{
				await client.DeleteAsync(item.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
				outcome.Removed++;
				item.Result = "已删除重复文件";
				if (outcome.Details.Count < 200)
				{
					outcome.Details.Add(item.Path + " 删除（" + item.Result + "）");
				}
				DailyReport.Add(item.Show, 0, 0, 1, 0);
			}
			catch (Exception ex)
			{
				item.Result = "失败：" + ex.Message;
				outcome.Failed++;
			}
			done++;
			progress?.Report((done, items.Count, item.Path));
		}
		List<string> needDirs = (from p in items
			where !p.Delete && !string.IsNullOrEmpty(p.MoveToDir) && !SameDir(p.Path, p.MoveToDir)
			select p.MoveToDir).Distinct().ToList();
		foreach (string dir in needDirs)
		{
			try
			{
				await client.MakeCollectionAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex2)
			{
				Log.Warn("建目录失败 " + dir + "：" + ex2.Message);
			}
		}
		HashSet<string> claimed = new HashSet<string>(StringComparer.Ordinal);
		foreach (RenamePlanItem item2 in items.Where((RenamePlanItem p) => !p.Delete))
		{
			ct.ThrowIfCancellationRequested();
			if (item2.OldName != item2.NewName)
			{
				string targetDir = (string.IsNullOrEmpty(item2.MoveToDir) ? ParentOf(item2.Path) : DavClient.NormalizePath(item2.MoveToDir));
				string key = targetDir + "|" + item2.NewName;
				if (claimed.Contains(key))
				{
					try
					{
						await client.DeleteAsync(item2.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
						outcome.Removed++;
						item2.Result = "「" + item2.NewName + "」已有主，删掉多余这份";
						if (outcome.Details.Count < 200)
						{
							outcome.Details.Add(item2.Path + " 删除（" + item2.Result + "）");
						}
						DailyReport.Add(item2.Show, 0, 0, 1, 0);
					}
					catch (Exception ex3)
					{
						Exception ex4 = ex3;
						item2.Result = "失败（多余副本删不掉）：" + ex4.Message;
						outcome.Failed++;
					}
					done++;
					progress?.Report((done, items.Count, item2.Path));
					continue;
				}
				claimed.Add(key);
			}
			if (item2.OldName == item2.NewName && (string.IsNullOrEmpty(item2.MoveToDir) || SameDir(item2.Path, item2.MoveToDir)))
			{
				item2.Result = ((string.IsNullOrEmpty(item2.Result) || item2.Result.StartsWith("失败")) ? "已符合命名" : item2.Result);
				outcome.Skipped++;
				done++;
				progress?.Report((done, items.Count, item2.Path));
				continue;
			}
			RemoteEntry src = new RemoteEntry
			{
				Name = item2.OldName,
				Path = item2.Path
			};
			string parent = (string.IsNullOrEmpty(item2.MoveToDir) ? src.ParentPath : DavClient.NormalizePath(item2.MoveToDir));
			try
			{
				if ((!SameDir(item2.Path, parent)) ? (await client.MoveItemAsync(src, parent, item2.NewName, true, ct).ConfigureAwait(continueOnCapturedContext: false)) : (await client.TryRenameAsync(item2.Path, item2.NewName, ct).ConfigureAwait(continueOnCapturedContext: false)))
				{
					outcome.Renamed++;
					item2.Result = "已完成";
					if (outcome.Details.Count < 200)
					{
						outcome.Details.Add(item2.OldName + " → " + item2.NewName);
					}
					DailyReport.Add(item2.Show, 1, 0, 0, 0);
				}
				else
				{
					outcome.Failed++;
					item2.Result = "失败：目标已存在或接口拒绝";
					DailyReport.Add(item2.Show, 0, 0, 0, 1);
				}
			}
			catch (Exception ex5)
			{
				outcome.Failed++;
				item2.Result = "失败：" + ex5.Message;
				DailyReport.Add(item2.Show, 0, 0, 0, 1);
			}
			done++;
			progress?.Report((done, items.Count, item2.Path));
		}
		outcome.Message = $"改名 {outcome.Renamed} 个，跳过已规范 {outcome.Skipped} 个" + ((outcome.Removed > 0) ? $"，删除同集重复 {outcome.Removed} 个" : "") + ((outcome.Failed > 0) ? $"，失败 {outcome.Failed} 个" : "");
		LastOutcome = outcome;
		Log.Write("改名完成：" + outcome.Message);
		return outcome;
	}

	private static string ParentOf(string path)
	{
		string text = path ?? "";
		int num = text.LastIndexOf('/');
		return (num <= 0) ? "/" : text.Substring(0, num);
	}

	private static bool SameDir(string path, string dir)
	{
		string text = path ?? "";
		int num = text.LastIndexOf('/');
		string raw = ((num <= 0) ? "/" : text.Substring(0, num));
		return string.Equals(DavClient.NormalizePath(raw), DavClient.NormalizePath(dir), StringComparison.Ordinal);
	}

	public async Task<(string Name, bool Renamed, string Note)> OrganizeAsync(MediaFolder folder, string name, string? title = null, CancellationToken ct = default(CancellationToken), bool? movieOverride = null)
	{
		AppSettings cfg = AppServices.Settings;
		string showName = TransferService.NormalizeShowFolder(name);
		string categoryPath = folder.DavPath(cfg);
		string showPath = categoryPath.TrimEnd('/') + "/" + showName;
		OpenListClient client = Client();
		if (!(await client.ExistsAsync(showPath, ct).ConfigureAwait(continueOnCapturedContext: false)))
		{
			List<string> candidates = new List<string> { showName };
			candidates.AddRange(_store.AlternateNames(title ?? showName));
			candidates.AddRange(_store.AlternateNames(showName));
			candidates = candidates.Where((string c) => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
			RemoteEntry found = await FindShowFolderAsync(categoryPath, showName, candidates, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (found == null)
			{
				string pure = ShareRules.CjkOnly(ShareRules.PureName(showName));
				if (pure.Length >= 2)
				{
					RemoteEntry best = (from e in await client.TryListAsync(categoryPath, ct).ConfigureAwait(continueOnCapturedContext: false)
						where e.IsDirectory
						where ShareRules.CjkOnly(ShareRules.PureName(e.Name)).Contains(pure) || pure.Contains(ShareRules.CjkOnly(ShareRules.PureName(e.Name)))
						orderby e.Name.Length
						select e).FirstOrDefault();
					if (best != null)
					{
						Log.Write($"整理：按纯中文名「{pure}」找到目录「{best.Name}」（原写的是「{showName}」）");
						found = best;
						showName = ShareRules.PureName(best.Name);
					}
				}
			}
			if (found == null)
			{
				return (Name: showName, Renamed: false, Note: showName + "：目录不存在（试过：" + string.Join(" / ", candidates) + "）");
			}
			showPath = found.Path;
		}
		bool? mode = movieOverride ?? cfg.RenameModeForPath(showPath);
		if (!mode.HasValue && folder.IsMovie)
		{
			mode = true;
		}
		string text = showPath;
		string text2;
		if (mode.HasValue)
		{
			text2 = (mode.Value ? "电影模式" : "剧集模式");
		}
		else
		{
			text2 = "自动识别";
		}
		Log.Write("整理 " + text + "：" + text2);
		List<RenamePlanItem> plan = await PlanAsync(new string[1] { showPath }, mode, null, ct).ConfigureAwait(continueOnCapturedContext: false);
		foreach (RenamePlanItem p in plan)
		{
			p.Selected = true;
		}
		RenameOutcome outcome = await ExecuteAsync(plan, null, ct).ConfigureAwait(continueOnCapturedContext: false);
		bool renamed = outcome.Failed == 0 && (outcome.Renamed > 0 || outcome.Skipped > 0 || outcome.Removed > 0 || plan.Count == 0);
		string note = showName + "：" + outcome.Message;
		_store.LearnMediaKind(showName, folder.IsMovie);
		return (Name: showPath.Split('/').Last(), Renamed: renamed, Note: note);
	}

	public async Task<(string Path, string Note)> FlattenFolderAsync(string dirPath, string showName, MediaFolder folder, CancellationToken ct = default(CancellationToken))
	{
		AppSettings cfg = AppServices.Settings;
		OpenListClient client = Client();
		string pretty = (showName ?? "").Trim();
		string categoryPath = folder.DavPath(cfg).TrimEnd('/');
		string cur = (dirPath ?? "").TrimEnd('/');
		string dirName = cur.Split('/').Last();
		if (pretty.Length > 0 && !string.Equals(dirName, pretty, StringComparison.Ordinal) && string.Equals(ParentOf(cur), categoryPath, StringComparison.Ordinal))
		{
			string want = categoryPath + "/" + pretty;
			bool flag = !(await client.ExistsAsync(want, ct).ConfigureAwait(continueOnCapturedContext: false));
			bool flag2 = flag;
			if (flag2)
			{
				flag2 = await client.TryRenameAsync(cur, pretty, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (flag2)
			{
				Log.Write($"【拍平】目录名「{dirName}」→「{pretty}」");
				cur = want;
			}
		}
		(int Moved, int Removed, string Path) tuple = await FlatFolder.FlattenAsync(client, cur, null, ct, (string folderName) => NamingRules.SeasonNumberInFolder(folderName).GetValueOrDefault()).ConfigureAwait(continueOnCapturedContext: false);
		int moved = tuple.Moved;
		int removed = tuple.Removed;
		string path = tuple.Path;
		cur = path;
		string note = ((moved == 0 && removed == 0) ? "没有子文件夹" : $"搬上来 {moved} 个文件、删掉 {removed} 个空文件夹");
		Log.Write("【拍平】" + cur + "：" + note);
		return (Path: cur, Note: note);
	}

	private async Task<string?> FindFolderWithVideosAsync(MediaFolder folder, string pretty, CancellationToken ct)
	{
		AppSettings cfg = AppServices.Settings;
		OpenListClient client = Client();
		string categoryPath = folder.DavPath(cfg).TrimEnd('/');
		List<RemoteEntry> subDirs = (await client.TryListAsync(categoryPath, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry remoteEntry) => remoteEntry.IsDirectory).ToList();
		if (subDirs.Count == 0)
		{
			return null;
		}
		string key = NamingRules.ShowKey(pretty);
		List<RemoteEntry> ordered = (from remoteEntry in subDirs
			orderby key.Length >= 2 && NamingRules.ShowKey(remoteEntry.Name).Contains(key) descending, NamingRules.ShowKey(remoteEntry.Name).Length > 0 && key.Length > 0 && key.Contains(NamingRules.ShowKey(remoteEntry.Name)) descending, remoteEntry.Name.Length
			select remoteEntry).ToList();
		foreach (RemoteEntry d in ordered)
		{
			if ((await ListVideosDeepAsync(d.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Count > 0)
			{
				return d.Path;
			}
		}
		return null;
	}

	public async Task<string?> LocateByFidAsync(string fid, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(fid))
		{
			return null;
		}
		OpenListClient client = Client();
		List<string> roots = new List<string> { "/" };
		try
		{
			List<RemoteEntry> top = await client.TryListAsync("/", ct).ConfigureAwait(continueOnCapturedContext: false);
			Log.Write($"【整理】根目录 {top.Count} 项：{string.Join("、", from x in top.Take(12)
				select (x.IsDirectory ? "[目录]" : "") + x.Name + "(" + x.Fid + ")")}");
			foreach (RemoteEntry e in top)
			{
				if (e.IsDirectory)
				{
					roots.Add("/" + e.Name);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("【整理】列根目录失败：" + ex.Message);
		}
		AppSettings cfg0 = AppServices.Settings;
		string[] array = new string[2]
		{
			"/" + cfg0.TvRootFolder.Trim('/'),
			"/" + cfg0.MovieRootFolder.Trim('/')
		};
		foreach (string extra in array)
		{
			if (extra.Length > 2 && !roots.Contains(extra))
			{
				roots.Add(extra);
			}
		}
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		Queue<(string Path, int Depth)> queue = new Queue<(string, int)>();
		foreach (string r in roots)
		{
			queue.Enqueue((r, 0));
		}
		while (queue.Count > 0)
		{
			var (dir, depth) = queue.Dequeue();
			if (!seen.Add(dir))
			{
				continue;
			}
			List<RemoteEntry> list;
			try
			{
				list = await client.TryListAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
				continue;
			}
			foreach (RemoteEntry e2 in list)
			{
				string full = ((dir == "/") ? ("/" + e2.Name) : (dir.TrimEnd('/') + "/" + e2.Name));
				if (string.Equals(e2.Fid, fid, StringComparison.Ordinal))
				{
					Log.Write("【整理】按转存回执找到目录「" + full + "」");
					return full;
				}
				if (e2.IsDirectory && depth < 4)
				{
					queue.Enqueue((full, depth + 1));
				}
			}
		}
		Log.Warn("【整理】转存回执里的目录 " + fid + " 没找到，改用名字兜底");
		return null;
	}

	public async Task<string?> ResolvePathAsync(string fid, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrWhiteSpace(fid))
		{
			return null;
		}
		try
		{
			QuarkClient quark = new QuarkClient(_store.QuarkCookie);
			string rootId = _store.RootFid;
			List<QuarkItem> level = await quark.ListAllItemsAsync(rootId, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
			QuarkItem hit = level.FirstOrDefault((QuarkItem x) => x.Fid == fid);
			if (hit != null)
			{
				return "/" + hit.Name;
			}
			foreach (QuarkItem d1 in level.Where((QuarkItem x) => x.IsDir))
			{
				List<QuarkItem> l2 = await quark.ListAllItemsAsync(d1.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
				QuarkItem h2 = l2.FirstOrDefault((QuarkItem x) => x.Fid == fid);
				if (h2 != null)
				{
					return "/" + d1.Name + "/" + h2.Name;
				}
				foreach (QuarkItem d2 in l2.Where((QuarkItem x) => x.IsDir))
				{
					QuarkItem h3 = (await quark.ListAllItemsAsync(d2.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((QuarkItem x) => x.Fid == fid);
					if (h3 != null)
					{
						return "/" + d1.Name + "/" + d2.Name + "/" + h3.Name;
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("按目录 id 反查路径失败：" + ex.Message);
		}
		return null;
	}

	public async Task<string?> FirstDirWithVideosAsync(string dirPath, CancellationToken ct = default(CancellationToken), int depth = 2)
	{
		OpenListClient client = Client();
		Queue<(string Path, int Depth)> queue = new Queue<(string, int)>();
		queue.Enqueue(((dirPath ?? "").TrimEnd('/'), 0));
		while (queue.Count > 0)
		{
			(string, int) tuple = queue.Dequeue();
			string dir = tuple.Item1;
			int d = tuple.Item2;
			List<RemoteEntry> list = await client.TryListAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (list.Any((RemoteEntry e) => !e.IsDirectory && ShareRules.IsVideo(e.Name)))
			{
				return dir;
			}
			if (d >= depth)
			{
				continue;
			}
			foreach (RemoteEntry sub in list.Where((RemoteEntry e) => e.IsDirectory))
			{
				queue.Enqueue((sub.Path, d + 1));
			}
		}
		return null;
	}

	public async Task<List<RemoteEntry>> ListVideosDeepAsync(string dirPath, CancellationToken ct = default(CancellationToken))
	{
		OpenListClient client = Client();
		List<RemoteEntry> result = new List<RemoteEntry>();
		Queue<string> queue = new Queue<string>();
		queue.Enqueue((dirPath ?? "").TrimEnd('/'));
		int guard = 0;
		while (queue.Count > 0 && guard++ < 500)
		{
			string dir = queue.Dequeue();
			foreach (RemoteEntry e in await client.TryListAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				string full = dir.TrimEnd('/') + "/" + e.Name;
				if (e.IsDirectory)
				{
					queue.Enqueue(full);
				}
				else if (ShareRules.IsVideo(e.Name))
				{
					result.Add(new RemoteEntry
					{
						Name = e.Name,
						Path = full,
						IsDirectory = false,
						Size = e.Size,
						Modified = e.Modified
					});
				}
			}
		}
		return result;
	}

	public async Task<(string Name, bool Renamed, string Note)> RenameByQuarkAsync(string fid, string showName, MediaFolder folder, CancellationToken ct = default(CancellationToken))
	{
		string pretty = (showName ?? "").Trim();
		if (pretty.Length == 0)
		{
			return (Name: "", Renamed: false, Note: "剧名是空的，无法改名");
		}
		QuarkFileOps ops = QuarkFileOps.FromStore(_store);
		bool isMovie = folder.IsMovie;
		string categoryPath = folder.DavPath(AppServices.Settings).TrimEnd('/');
		string dirPath = null;
		if (!string.IsNullOrEmpty(fid))
		{
			dirPath = await ops.FindPathByFidAsync(fid, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		if (dirPath == null)
		{
			foreach (string c in new string[1] { pretty }.Concat(_store.AlternateNames(pretty)).Distinct())
			{
				string p = categoryPath + "/" + c;
				if (await ops.ExistsAsync(p, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					dirPath = p;
					break;
				}
			}
		}
		if (dirPath == null)
		{
			List<RemoteEntry> subs = (await ops.TryListAsync(categoryPath, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry x) => x.IsDirectory).ToList();
			string key = NamingRules.ShowKey(pretty);
			RemoteEntry hit = subs.FirstOrDefault((RemoteEntry x) => key.Length >= 2 && NamingRules.ShowKey(x.Name).Contains(key));
			if (hit != null)
			{
				dirPath = hit.Path;
			}
		}
		if (dirPath == null)
		{
			return (Name: pretty, Renamed: false, Note: $"没找到转存目录（{categoryPath} 下没有和「{pretty}」对应的文件夹）");
		}
		Log.Write("【整理】转存目录 = " + dirPath);
		string parentPath = DavClient.NormalizePath(dirPath.Substring(0, dirPath.LastIndexOf('/')));
		string dirName = dirPath.Split('/').Last();
		if (!string.Equals(dirName, pretty, StringComparison.Ordinal))
		{
			string want = parentPath.TrimEnd('/') + "/" + pretty;
			bool wantExists = await ops.ExistsAsync(want, ct).ConfigureAwait(continueOnCapturedContext: false);
			bool flag = !wantExists;
			bool flag2 = flag;
			if (flag2)
			{
				flag2 = await ops.TryRenameAsync(dirPath, pretty, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (flag2)
			{
				Log.Write($"【整理】目录名「{dirName}」→「{pretty}」");
				dirPath = want;
			}
			else if (wantExists)
			{
				await ops.MergeSiblingFoldersAsync(parentPath, pretty, want, ct).ConfigureAwait(continueOnCapturedContext: false);
				dirPath = want;
			}
		}
		await ops.MergeSiblingFoldersAsync(parentPath, pretty, dirPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		List<RemoteEntry> topEntries = await ops.TryListAsync(dirPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		List<RemoteEntry> seasonDirs = topEntries.Where((RemoteEntry x) => x.IsDirectory && NamingRules.SeasonNumberInFolder(x.Name).GetValueOrDefault() > 0).ToList();
		bool hasFilesAtTop = topEntries.Any((RemoteEntry x) => !x.IsDirectory && ShareRules.IsVideo(x.Name));
		bool seasonDirHasVideos = false;
		if (!hasFilesAtTop && seasonDirs.Count > 0)
		{
			foreach (RemoteEntry sd in seasonDirs.Take(8))
			{
				List<RemoteEntry> inner = await ops.TryListAsync(sd.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (inner.Any((RemoteEntry x) => !x.IsDirectory && ShareRules.IsVideo(x.Name)))
				{
					break;
				}
				foreach (RemoteEntry sub in inner.Where((RemoteEntry x) => x.IsDirectory).Take(4))
				{
					if ((await ops.TryListAsync(sub.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Any((RemoteEntry x) => !x.IsDirectory && ShareRules.IsVideo(x.Name)))
					{
						seasonDirHasVideos = true;
						break;
					}
				}
				if (seasonDirHasVideos)
				{
					break;
				}
			}
		}
		if (!isMovie)
		{
			Log.Write($"【整理】{dirPath} 按 Mac 规则就地改名（{seasonDirs.Count} 个季目录：{string.Join("、", from d in seasonDirs.Take(6)
				select d.Name)}），" + "不拍平、不去重、不删任何文件");
			ManualOrganize.Result mo = await ManualOrganize.OrganizeAsync(ops, dirPath, pretty, pretty, moveToRoot: true, null, ct).ConfigureAwait(continueOnCapturedContext: false);
			_store.LearnMediaKind(pretty, isMovie);
			string note = mo.Note + ((mo.Lines.Count > 0) ? ("；" + string.Join("、", mo.Lines.Take(6))) : "");
			Log.Write("【整理】多季整理结果：" + note.Replace("\n", " / "));
			return (Name: mo.FinalName, Renamed: mo.Renamed, Note: note);
		}
		(int Moved, int Removed, string Path) tuple = await FlatFolder.FlattenAsync(ops, dirPath, null, ct, (string n) => NamingRules.SeasonNumberInFolder(n).GetValueOrDefault()).ConfigureAwait(continueOnCapturedContext: false);
		int moved = tuple.Moved;
		int removedDirs = tuple.Removed;
		string path = tuple.Path;
		int dup = await FlatFolder.DedupeAsync(ops, path, null, ct).ConfigureAwait(continueOnCapturedContext: false);
		Log.Write($"【整理】拍平：搬上来 {moved} 个、删空文件夹 {removedDirs} 个、去重删 {dup} 个");
		List<RemoteEntry> videos = (await ops.TryListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry x) => !x.IsDirectory && ShareRules.IsVideo(x.Name)).ToList();
		Log.Write($"【整理】{path} 第一层 {videos.Count} 个视频：{string.Join("、", from x in videos.Take(8)
			select x.Name)}");
		if (videos.Count == 0)
		{
			return (Name: pretty, Renamed: false, Note: pretty + "：目录 " + path + " 里没有视频");
		}
		List<RenamePlanItem> plan = (isMovie ? RenamePlanner.MovieItems(pretty, path, videos) : RenamePlanner.SeriesItems(pretty, path, videos));
		int ok = 0;
		int fail = 0;
		foreach (RenamePlanItem item in plan.Where((RenamePlanItem x) => !x.Delete && x.OldName != x.NewName))
		{
			ct.ThrowIfCancellationRequested();
			if (await ops.TryRenameAsync(item.Path, item.NewName, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				ok++;
				continue;
			}
			string occupied = path.TrimEnd('/') + "/" + item.NewName;
			bool flag3 = await ops.TryDeleteAsync(occupied, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (flag3)
			{
				flag3 = await ops.TryRenameAsync(item.Path, item.NewName, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (flag3)
			{
				Log.Write("【整理】删掉占位「" + item.NewName + "」后改名成功");
				ok++;
			}
			else
			{
				fail++;
				Log.Warn("【整理】改不动：" + item.OldName + " → " + item.NewName);
			}
		}
		List<string> left = (from x in await ops.TryListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false)
			where !x.IsDirectory && ShareRules.IsVideo(x.Name)
			select x.Name).ToList();
		int stillOld = Enumerable.Count(plan, (RenamePlanItem renamePlanItem) => !renamePlanItem.Delete && renamePlanItem.OldName != renamePlanItem.NewName && left.Contains(renamePlanItem.OldName));
		bool renamed = fail == 0 && stillOld == 0 && ok > 0;
		Log.Write($"【整理】{path}（剧名「{pretty}」）：改名 {ok} 个、失败 {fail} 个、还剩 {stillOld} 个原名 → {(renamed ? "完成" : "未完成")}");
		_store.LearnMediaKind(pretty, isMovie);
		return (Name: path.Split('/').Last(), Renamed: renamed, Note: $"{pretty}：改名 {ok} 个" + ((fail > 0) ? $"，失败 {fail} 个" : "") + ((stillOld > 0) ? $"，还剩 {stillOld} 个原名" : ""));
	}

	public Task<(string Name, bool Renamed, string Note)> RenameFolderAsync(string davFolderPath, string showName, MediaFolder folder, bool? movieOverride = null, CancellationToken ct = default(CancellationToken))
	{
		return RenameFolderAsync(davFolderPath, showName, folder, movieOverride, ct, null);
	}

	public async Task<(string Name, bool Renamed, string Note)> RenameFolderAsync(string davFolderPath, string showName, MediaFolder folder, bool? movieOverride, CancellationToken ct, RemoteEntry? knownFolder)
	{
		AppSettings cfg = AppServices.Settings;
		string pretty = (showName ?? "").Trim();
		if (pretty.Length == 0)
		{
			return (Name: "", Renamed: false, Note: "剧名是空的，无法改名");
		}
		string path = (davFolderPath ?? "").TrimEnd('/');
		OpenListClient client = Client();
		string workPath = path;
		bool exists = false;
		if (knownFolder != null && !string.IsNullOrWhiteSpace(knownFolder.Path))
		{
			workPath = knownFolder.Path.TrimEnd('/');
			exists = true;
			List<RemoteEntry> probeKnown = await client.TryListAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
			Log.Write($"【整理】用转存落位路径「{workPath}」，里面 {probeKnown.Count} 项");
		}
		if (!exists && knownFolder != null && knownFolder.Fid.Length > 0)
		{
			string byFidPath = await LocateByFidAsync(knownFolder.Fid, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (byFidPath != null)
			{
				workPath = byFidPath;
				exists = true;
				List<RemoteEntry> probeFid = await client.TryListAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
				Log.Write($"【整理】按转存回执定位到目录「{workPath}」，里面 {probeFid.Count} 项");
			}
		}
		bool flag = !exists;
		bool flag2 = flag;
		if (flag2)
		{
			flag2 = await client.ExistsAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		if (flag2)
		{
			exists = true;
		}
		if (!exists)
		{
			string categoryPath = folder.DavPath(cfg).TrimEnd('/');
			List<string> candidates = new List<string> { pretty };
			candidates.AddRange(_store.AlternateNames(pretty));
			candidates = candidates.Where((string x) => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
			foreach (string c in candidates)
			{
				string p = categoryPath + "/" + c;
				if (await client.ExistsAsync(p, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					workPath = p;
					exists = true;
					break;
				}
			}
			if (!exists)
			{
				RemoteEntry hit = await FindShowFolderAsync(categoryPath, pretty, candidates, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (hit != null)
				{
					Log.Write($"【整理】按纯名兜底找到目录「{hit.Name}」（原写「{pretty}」）");
					workPath = hit.Path;
					exists = true;
				}
			}
		}
		if (!exists)
		{
			string categoryPath2 = folder.DavPath(cfg).TrimEnd('/');
			try
			{
				List<RemoteEntry> subDirs = (await client.TryListAsync(categoryPath2, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry remoteEntry) => remoteEntry.IsDirectory).ToList();
				string key = NamingRules.ShowKey(pretty);
				RemoteEntry cand = subDirs.FirstOrDefault((RemoteEntry remoteEntry) => key.Length >= 2 && NamingRules.ShowKey(remoteEntry.Name).Contains(key));
				if (cand == null)
				{
					Log.Warn($"【整理】分类目录里没有和「{pretty}」对得上的目录（共 {subDirs.Count} 个）");
				}
				else
				{
					Log.Write("【整理】名字对不上，改用分类目录下的「" + cand.Name + "」");
					workPath = cand.Path;
					exists = true;
				}
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				Log.Warn("【整理】枚举分类目录失败：" + ex2.Message);
			}
			if (!exists)
			{
				Log.Warn("【整理】没找到目录 " + path + "（已试别名与兜底）");
			}
		}
		string flatNote;
		(workPath, flatNote) = await FlattenFolderAsync(workPath, pretty, folder, ct).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			QuarkFileOps qops = QuarkFileOps.FromStore(_store);
			string cat = folder.DavPath(cfg).TrimEnd('/');
			await qops.MergeSiblingFoldersAsync(cat, pretty, workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex3)
		{
			Log.Warn("【整理】合并同名目录失败：" + ex3.Message);
		}
		try
		{
			string categoryPath3 = folder.DavPath(cfg).TrimEnd('/');
			List<RemoteEntry> kin = (await client.TryListAsync(categoryPath3, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry remoteEntry) => remoteEntry.IsDirectory && remoteEntry.Path.TrimEnd('/') != workPath.TrimEnd('/') && (remoteEntry.Name == pretty || NamingRules.ShowKey(remoteEntry.Name) == NamingRules.ShowKey(pretty))).ToList();
			foreach (RemoteEntry k in kin)
			{
				foreach (RemoteEntry v in (await client.TryListAsync(k.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry x) => !x.IsDirectory && ShareRules.IsVideo(x.Name)))
				{
					if (await client.MoveItemAsync(v, workPath, v.Name, true, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						Log.Write($"【拍平】把「{k.Name}」里的「{v.Name}」并进来");
					}
				}
				if ((await client.TryListAsync(k.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Count == 0)
				{
					await client.TryDeleteAsync(k.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
		}
		catch (Exception ex4)
		{
			Log.Warn("【拍平】合并同名目录失败：" + ex4.Message);
		}
		bool isMovie = movieOverride ?? folder.IsMovie;
		await ListVideosDeepAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		int num = ((!isMovie) ? (await FlatFolder.DedupeAsync(client, workPath, null, ct).ConfigureAwait(continueOnCapturedContext: false)) : 0);
		int dupRemoved = num;
		List<RemoteEntry> videos = await ListVideosDeepAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		List<RemoteEntry> probe = await client.TryListAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		string probeNames = string.Join("、", from x in probe.Take(6)
			select (x.IsDirectory ? "[目录]" : "") + x.Name);
		Log.Write($"【整理】{workPath}：直接列目录 {probe.Count} 项（{probeNames}），深扫视频 {videos.Count} 个");
		List<RenamePlanItem> plan = (isMovie ? RenamePlanner.MovieItems(pretty, workPath, videos) : RenamePlanner.SeriesItems(pretty, workPath, videos));
		Log.Write($"【整理】{workPath}：{videos.Count} 个视频（拍平：{flatNote}；去重删 {dupRemoved} 个），计划 {plan.Count} 项（剧名「{pretty}」）：" + string.Join("；", from renamePlanItem in plan.Take(8)
			select renamePlanItem.OldName + " → " + (renamePlanItem.Delete ? "<删除>" : renamePlanItem.NewName)));
		foreach (RenamePlanItem p2 in plan)
		{
			p2.Selected = !p2.Delete;
		}
		RenameOutcome outcome = await ExecuteAsync(plan, null, ct).ConfigureAwait(continueOnCapturedContext: false);
		List<RemoteEntry> left = await ListVideosDeepAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		int stillOld = Enumerable.Count(plan, (RenamePlanItem renamePlanItem) => !renamePlanItem.Delete && renamePlanItem.OldName != renamePlanItem.NewName && left.Any((RemoteEntry remoteEntry) => string.Equals(remoteEntry.Name, renamePlanItem.OldName, StringComparison.Ordinal)));
		if (videos.Count == 0 || stillOld > 0)
		{
			string alt = await FindFolderWithVideosAsync(folder, pretty, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (alt != null && !string.Equals(alt, workPath, StringComparison.Ordinal))
			{
				Log.Write($"【整理】{workPath} 里{((videos.Count == 0) ? "没有视频" : "还有没改到的文件")}，改用「{alt}」再改一次");
				List<RemoteEntry> altVideos = await ListVideosDeepAsync(alt, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (altVideos.Count > 0)
				{
					workPath = alt;
					videos = altVideos;
					workPath = (await FlattenFolderAsync(alt, pretty, folder, ct).ConfigureAwait(continueOnCapturedContext: false)).Item1;
					(List<RemoteEntry>, List<RemoteEntry>) tuple2 = RenamePlanner.Dedupe(await ListVideosDeepAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false));
					List<RemoteEntry> keep2 = tuple2.Item1;
					List<RemoteEntry> drop2 = tuple2.Item2;
					List<RenamePlanItem> plan2 = (isMovie ? RenamePlanner.MovieItems(pretty, workPath, keep2) : RenamePlanner.SeriesItems(pretty, workPath, keep2));
					foreach (RemoteEntry d2 in drop2)
					{
						plan2.Add(new RenamePlanItem
						{
							Kind = (isMovie ? "电影" : "剧集"),
							Show = pretty,
							Folder = workPath,
							Path = d2.Path,
							OldName = d2.Name,
							NewName = d2.Name,
							Delete = true,
							Result = "同集重复，保留体积最大的那份"
						});
					}
					foreach (RenamePlanItem p3 in plan2)
					{
						p3.Selected = !p3.Delete;
					}
					RenameOutcome outcome2 = await ExecuteAsync(plan2, null, ct).ConfigureAwait(continueOnCapturedContext: false);
					outcome = outcome2;
					List<RemoteEntry> left2 = await ListVideosDeepAsync(workPath, ct).ConfigureAwait(continueOnCapturedContext: false);
					stillOld = Enumerable.Count(plan2, (RenamePlanItem renamePlanItem) => !renamePlanItem.Delete && renamePlanItem.OldName != renamePlanItem.NewName && left2.Any((RemoteEntry remoteEntry) => remoteEntry.Name == renamePlanItem.OldName));
					Log.Write($"【整理】改用「{workPath}」结果：{outcome2.Message}，还剩 {stillOld} 个原名文件");
				}
			}
		}
		if (videos.Count == 0)
		{
			Log.Warn($"【整理】{workPath} 里没有任何视频，确认目录错了：剧名「{pretty}」");
			return (Name: workPath.Split('/').Last(), Renamed: false, Note: pretty + "：没找到要改名的文件（" + workPath + " 及其子目录里没有视频），转存目录和剧名对不上");
		}
		bool renamed = outcome.Failed == 0 && stillOld == 0 && outcome.Renamed > 0;
		if (!renamed)
		{
			Log.Warn($"【整理】{workPath}（剧名「{pretty}」）没改到位：{outcome.Message}，还剩 {stillOld} 个原名文件，失败 {outcome.Failed}");
		}
		else
		{
			Log.Write($"【整理】{workPath}（剧名「{pretty}」）改名完成：{outcome.Message}");
		}
		_store.LearnMediaKind(pretty, folder.IsMovie);
		return (Name: workPath.Split('/').Last(), Renamed: renamed, Note: $"{pretty}：{flatNote}；{outcome.Message}" + ((stillOld > 0) ? $"（还有 {stillOld} 个没改到，可按日志排查）" : ""));
	}

	public async Task<RemoteEntry?> FindShowFolderAsync(string categoryPath, string showName, IEnumerable<string>? altNames = null, CancellationToken ct = default(CancellationToken))
	{
		OpenListClient client = Client();
		List<RemoteEntry> dirs = (await client.TryListAsync(categoryPath, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry e) => e.IsDirectory).ToList();
		List<string> names = new List<string> { showName };
		if (altNames != null)
		{
			names.AddRange(altNames);
		}
		List<string> keys = (from k in names.Select(NamingRules.ShowKey)
			where k.Length >= 2
			select k).Distinct().ToList();
		if (keys.Count == 0)
		{
			return null;
		}
		RemoteEntry exact = dirs.FirstOrDefault((RemoteEntry d) => keys.Contains(NamingRules.ShowKey(d.Name)));
		if (exact != null)
		{
			return exact;
		}
		List<RemoteEntry> loose = (from d in dirs
			where keys.Any((string k) => NamingRules.ShowKey(d.Name).Contains(k) || k.Contains(NamingRules.ShowKey(d.Name)))
			orderby d.Name.Length
			select d).ToList();
		return loose.FirstOrDefault();
	}

	public async Task<int> PendingCountAsync(MediaFolder folder, string name, CancellationToken ct = default(CancellationToken))
	{
		AppSettings cfg = AppServices.Settings;
		string showPath = folder.DavPath(cfg).TrimEnd('/') + "/" + TransferService.NormalizeShowFolder(name);
		return Enumerable.Count(await PlanAsync(forceMovie: cfg.RenameModeForPath(showPath) ?? (folder.IsMovie ? new bool?(true) : ((bool?)null)), rootPaths: new string[1] { showPath }, progress: null, ct: ct).ConfigureAwait(continueOnCapturedContext: false), (RenamePlanItem p) => p.Selected && (p.Delete || p.OldName != p.NewName));
	}
}
