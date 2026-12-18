using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class TransferService
{
	public sealed class Outcome
	{
		public bool Ok { get; set; }

		public string Message { get; set; } = "";

		public string TargetFid { get; set; } = "";

		public string LandedPath { get; set; } = "";

		public string UsedURL { get; set; } = "";

		public int Switched { get; set; }

		public List<int> AddedEpisodes { get; set; } = new List<int>();

		public List<int> AllEpisodes { get; set; } = new List<int>();

		public long AddedBytes { get; set; }

		public string OrganizedAs { get; set; } = "";

		public bool Renamed { get; set; }

		public int RemovedDuplicates { get; set; }

		public static Outcome Fail(string message)
		{
			return new Outcome
			{
				Ok = false,
				Message = message
			};
		}

		public TransferOutcome ToOutcome()
		{
			return new TransferOutcome
			{
				Ok = Ok,
				Message = Message,
				AddedEpisodes = AddedEpisodes,
				AllEpisodes = AllEpisodes,
				AddedBytes = AddedBytes,
				OrganizedAs = OrganizedAs,
				Renamed = Renamed,
				UsedUrl = UsedURL,
				RemovedDuplicates = RemovedDuplicates
			};
		}
	}

	public sealed class SharePlan
	{
		public List<QuarkItem> Items { get; set; } = new List<QuarkItem>();

		public int Total { get; set; }

		public int Kept { get; set; }

		public int MaxEpisode { get; set; }

		public bool Compatible { get; set; } = true;
	}

	public enum EpisodePickPolicy
	{
		All,
		Latest
	}

	public sealed class TidyResult
	{
		public HashSet<int> Added { get; set; } = new HashSet<int>();

		public List<int> AllEpisodes { get; set; } = new List<int>();

		public int MaxEpisode { get; set; }

		public long AddedBytes { get; set; }

		public int Removed { get; set; }
	}

	private readonly AppSettings _cfg;

	private readonly ResourceStore _store;

	public static int GapWindow => 30;

	public TransferService(AppSettings cfg)
	{
		_cfg = cfg;
		_store = ResourceStore.Shared;
	}

	public async Task<TransferOutcome> TransferAsync(SearchResult result, MediaFolder folder, string title, EpisodePick? pick = null, bool manualImport = false, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return (await AcquireAsync(new SearchResult[1] { result }, title, folder, null, EpisodePickPolicy.All, progress, null, "", pick, manualImport, 1, ct).ConfigureAwait(continueOnCapturedContext: false)).ToOutcome();
	}

	public async Task<TransferOutcome> ImportManualAsync(ManualShare share, EpisodePick? pick = null, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		ManualShare saved = _store.ManualShareById(share.Id);
		if (pick == null && saved != null && !string.IsNullOrEmpty(saved.SaveMode) && saved.SaveMode != "all")
		{
			pick = EpisodePick.FromModeName(saved.SaveMode, saved.SaveText);
		}
		SearchResult result = new SearchResult(share.Url, share.Title, "manual");
		(int Lo, int Hi)? range = saved?.WatchedRange ?? share.WatchedRange;
		string skipText = saved?.WatchedText ?? share.WatchedText;
		int? skipSeason = (saved ?? share).WatchedSeason;
		string watchedParts = (saved ?? share).WatchedPartsText;
		bool partsEnabled = (saved ?? share).WatchedEnabled;
		HashSet<int> haveEpisodes = null;
		HashSet<EpKey> haveEpisodeKeys = null;
		try
		{
			QuarkFileOps ops = QuarkFileOps.FromStore(_store);
			string dir = share.Folder.DavPath(_cfg).TrimEnd('/') + "/" + share.Title.Trim();
			if (await ops.ExistsAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				List<RemoteEntry> existing = await ops.ListVideosDeepAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false);
				haveEpisodes = (from v in existing
					select ShareRules.Episode(v.Name) into e
					where e.HasValue
					select e.Value).ToHashSet();
				haveEpisodeKeys = (from k in existing.Select((RemoteEntry v) =>
					{
						int? num = ShareRules.Episode(v.Name);
						return (!num.HasValue) ? ((EpKey?)null) : new EpKey?(new EpKey(Math.Max(1, ShareRules.Season(v.Name)), num.Value));
					})
					where k.HasValue
					select k.Value).ToHashSet();
				Log.Write($"【更新】{dir} 里已经有 {haveEpisodeKeys.Count} 个（季,集）：" + string.Join("、", from k in (from k in haveEpisodeKeys
						orderby k.Season, k.Episode
						select k).Take(15)
					select $"s{k.Season}e{k.Episode:D2}"));
			}
		}
		catch (Exception ex)
		{
			Log.Warn("读取已有集失败（不影响更新）：" + ex.Message);
		}
		progress?.Report("正在检查分享内容并准备转存…");
		TransferOutcome outcome = (await DirectManualTransferAsync(result, share.Title, share.Folder, range, skipText, pick, progress, ct, skipSeason, partsEnabled, watchedParts, haveEpisodes, haveEpisodeKeys).ConfigureAwait(continueOnCapturedContext: false)).ToOutcome();
		if (outcome.Ok)
		{
			_store.MarkManualImport(share.Id, DateTime.Now, outcome.Renamed ? "" : "转存成功，但改名待补");
		}
		else
		{
			_store.MarkManualImport(share.Id, null, outcome.Message);
		}
		if (saved != null && pick != null)
		{
			_store.SetManualSaveMode(share.Id, pick);
		}
		return outcome;
	}

	private async Task<Outcome> DirectManualTransferAsync(SearchResult result, string title, MediaFolder folder, (int Lo, int Hi)? skipRange, string skipText, EpisodePick? pick, IProgress<string>? progress, CancellationToken ct, int? skipSeason = null, bool partsEnabled = false, string watchedParts = "", HashSet<int>? haveEpisodes = null, HashSet<EpKey>? haveEpisodeKeys = null)
	{
		if (!QuarkClient.ParseShareUrl(result.Url).HasValue)
		{
			(string PwdId, string Passcode)? resolved = await QuarkClient.ResolveShareAsync(result.Url, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!resolved.HasValue)
			{
				return Outcome.Fail("这不是夸克分享链接，无法转存：" + Shorten(result.Url, 60) + "（正确格式：https://pan.quark.cn/s/xxxxxx）");
			}
			result.Url = "https://pan.quark.cn/s/" + resolved.Value.PwdId;
		}
		Outcome outcome = await TransferOneAsync(result, folder, title, skipRange, skipText, pick, manualImport: true, ct, skipSeason, partsEnabled, watchedParts, haveEpisodes, haveEpisodeKeys).ConfigureAwait(continueOnCapturedContext: false);
		if (!outcome.Ok)
		{
			return outcome;
		}
		Log.Write("手动转存完成：剧名「" + (title ?? "").Trim() + "」，落位目录 fid=" + outcome.TargetFid);
		outcome.UsedURL = result.Url;
		try
		{
			string showName = (title ?? "").Trim();
			if (showName.Length == 0)
			{
				showName = NormalizeShowFolder(title);
			}
			(string Name, bool Renamed, string Note) renamed = await new RenameFeature(_store).RenameByQuarkAsync(outcome.TargetFid, showName, folder, ct).ConfigureAwait(continueOnCapturedContext: false);
			outcome.OrganizedAs = showName;
			outcome.Renamed = renamed.Renamed;
			(outcome.LandedPath, _, _) = renamed;
			Log.Write("手动转存后改名：" + renamed.Note.Replace("\n", " / "));
		}
		catch (Exception ex)
		{
			Log.Warn("手动转存后改名失败：" + ex.Message);
			outcome.Renamed = false;
		}
		progress?.Report(outcome.Message);
		return outcome;
	}

	public async Task<Outcome> AcquireAsync(IEnumerable<SearchResult> candidatesIn, string title, MediaFolder folder, string? watchId = null, EpisodePickPolicy policy = EpisodePickPolicy.All, IProgress<string>? progress = null, (int Lo, int Hi)? skipRange = null, string skipText = "", EpisodePick? pick = null, bool manualImport = false, int maxAttempts = 4, CancellationToken ct = default(CancellationToken))
	{
		if (!_store.IsQuarkConnected)
		{
			return Outcome.Fail("还没连接夸克网盘，先在设置里扫码登录");
		}
		string showName = NormalizeShowFolder(title);
		QuarkClient client = new QuarkClient(_store.QuarkCookie);
		folder = await VerifiedFolderAsync(folder, title, manualImport, ct).ConfigureAwait(continueOnCapturedContext: false);
		bool isMovie = folder.IsMovie;
		try
		{
			HashSet<int> have = new HashSet<int>();
			bool madeRootFolder = false;
			try
			{
				(string Id, bool Created) categoryId = await client.FindOrCreateFolderAsync(folder.FolderName(_cfg), _store.RootFid, ct).ConfigureAwait(continueOnCapturedContext: false);
				(string Id, bool Created) made = await ShowFolderIdAsync(showName, categoryId.Id, client, ct).ConfigureAwait(continueOnCapturedContext: false);
				madeRootFolder = made.Created;
				foreach (QuarkItem it in await client.ListItemsAsync(made.Id, 1, 200, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					foreach (int ep in EpisodesIn(it.Name))
					{
						have.Add(ep);
					}
				}
			}
			catch (QuarkAuthException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				Exception ex3 = ex2;
				Log.Write("列本地目录失败（不影响转存）：" + ex3.Message);
			}
			HashSet<string> dead = new HashSet<string>(((watchId != null) ? _store.WatchById(watchId) : null)?.DeadUrls ?? new List<string>());
			List<SearchResult> candidates = (candidatesIn ?? Enumerable.Empty<SearchResult>()).ToList();
			List<SearchResult> live = ((dead.Count == 0) ? candidates : candidates.Where((SearchResult c) => !dead.Contains(c.Url)).ToList());
			if (live.Count == 0 && candidates.Count > 0)
			{
				return Outcome.Fail($"这些分享都被夸克判为违规封禁了（{dead.Count} 条），已全部拉黑，换个关键词再搜");
			}
			candidates = live;
			HashSet<string> already = (from h in _store.History
				where h.Title == showName
				select h.Url).ToHashSet();
			string last = ResourceStore.LastShareUrl(title);
			if (!string.IsNullOrEmpty(last))
			{
				already.Add(last);
			}
			List<SearchResult> usable = null;
			Dictionary<string, HashSet<int>> probeReport = new Dictionary<string, HashSet<int>>();
			if (pick != null && !pick.WantsAll && candidates.Any((SearchResult c) => c.IsQuark))
			{
				progress?.Report("检查候选分享里有没有你选的那些集…");
				usable = await SharesContainingAsync(pick, candidates.Where((SearchResult c) => c.IsQuark).ToList(), client, probeReport, 10, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (usable.Count == 0)
				{
					List<int> found = (from x in probeReport.Values.SelectMany((HashSet<int> v) => v)
						orderby x
						select x).ToList();
					string seen = ((found.Count == 0) ? "（这些分享读不到内容，链接可能已失效）" : ("（它们里面有第 " + string.Join("、", found.Take(20)) + " 集）"));
					string hint = "";
					if (pick.Season == 0 && found.Count > 0 && found.Max() <= 60)
					{
						hint = "。资源站里这类长剧常按「年番 / 季」分开发（每条分享只有几十集），在「季」里选第几番再试一次";
					}
					return Outcome.Fail($"没找到有 {pick.Summary} 的分享，一集都没存{seen}{hint}");
				}
			}
			List<SearchResult> queue;
			if (usable == null)
			{
				queue = ((!manualImport && (candidates.Count != 1 || !candidates[0].IsQuark)) ? (await RankedAsync(candidates, title, have, already, policy, ct).ConfigureAwait(continueOnCapturedContext: false)) : candidates);
			}
			else
			{
				List<SearchResult> list = ((usable.Count != 1) ? (await RankedAsync(usable, title, have, already, policy, ct).ConfigureAwait(continueOnCapturedContext: false)) : usable.Take(1).ToList());
				queue = list;
				if (queue.Count == 0)
				{
					queue = usable;
				}
			}
			if (queue.Count == 0)
			{
				return Outcome.Fail("没有可转存的夸克资源（换个关键词，或资源站里还没有这部剧）");
			}
			HashSet<int> need = NeededEpisodes(have, pick, await ExpectedEpisodesAsync(title, ct).ConfigureAwait(continueOnCapturedContext: false));
			if (need != null && need.Count > 0)
			{
				int before = queue.Count;
				int needMin = need.Min();
				queue = queue.Where((SearchResult r) =>
				{
					int maxEpisode = r.MaxEpisode;
					return maxEpisode == 0 || maxEpisode >= needMin;
				}).ToList();
				if (queue.Count != before)
				{
					Log.Write($"Rule7:《{title}》跳过 {before - queue.Count} 条标题不覆盖的分享（需要第 {needMin} 集起）");
				}
				if (queue.Count == 0)
				{
					return Outcome.Fail($"这些分享的标题都写着更新到更早的集数，覆盖不到你要的集（需要第 {needMin} 集），已跳过，没有白转存");
				}
			}
			int attemptLimit = Math.Max(1, maxAttempts);
			string lastMessage = "";
			int tried = 0;
			List<string> reasons = new List<string>();
			int total = await TmdbTotalEpisodesAsync(title, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (pick != null && pick.Season > 0)
			{
				int s = await TmdbSeasonEpisodesAsync(title, pick.Season, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (s > 0)
				{
					total = s;
				}
			}
			HashSet<int> addedAll = new HashSet<int>();
			List<string> usedUrls = new List<string>();
			int removedTotal = 0;
			long addedBytes = 0L;
			string lastUrl = "";
			foreach (SearchResult item in queue)
			{
				ct.ThrowIfCancellationRequested();
				if (tried >= attemptLimit || (isMovie && addedAll.Count > 0))
				{
					break;
				}
				HashSet<int> stillMissing = new HashSet<int>();
				if (total > 0)
				{
					HashSet<int> want = ((pick == null || pick.WantsAll) ? Enumerable.Range(1, total).ToHashSet() : Enumerable.Range(1, total).Where(pick.Contains).ToHashSet());
					want.ExceptWith(have);
					want.ExceptWith(addedAll);
					stillMissing = want;
				}
				if (total > 0 && stillMissing.Count == 0 && addedAll.Count > 0)
				{
					break;
				}
				tried++;
				progress?.Report($"试第 {tried} 条分享：{Shorten(item.Title, 40)}");
				Outcome outcome = await TransferOneAsync(item, folder, title, skipRange, skipText, pick, manualImport, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (!outcome.Ok)
				{
					lastMessage = outcome.Message;
					string label = (manualImport ? "你贴的这条链接" : Shorten(item.Title, 30));
					reasons.Add(label + "：" + outcome.Message);
					Log.Write("转存失败（" + label + "）：" + outcome.Message);
					if (outcome.Message.Contains("是空的"))
					{
						continue;
					}
					bool isDead = outcome.Message.Contains("作废") || outcome.Message.Contains("违规");
					if (watchId != null)
					{
						_store.UpdateWatch(watchId, (WatchItem w) =>
						{
							if (!w.SeenUrls.Contains(item.Url))
							{
								w.SeenUrls.Add(item.Url);
							}
							if (isDead && !w.DeadUrls.Contains(item.Url))
							{
								w.DeadUrls.Add(item.Url);
							}
							w.LastError = outcome.Message;
						});
					}
					if (isDead)
					{
						Log.Write("拉黑违规/失效链接：" + item.Url);
					}
				}
				else
				{
					TidyResult clean = await TidyAfterTransferAsync(outcome, folder, showName, client, have.Concat(addedAll).ToHashSet(), pick, ct, manualImport).ConfigureAwait(continueOnCapturedContext: false);
					await TidyNestedAsync(outcome, folder, showName, client, pick, madeRootFolder, ct).ConfigureAwait(continueOnCapturedContext: false);
					if (clean.Added.Count > 0)
					{
						addedAll.UnionWith(clean.Added);
						addedBytes += clean.AddedBytes;
						usedUrls.Add(item.Url);
						lastUrl = item.Url;
						removedTotal += clean.Removed;
						ResourceStore.RememberShareUrl(item.Url, title);
					}
					if ((total <= 0 || stillMissing.Count <= 0) && total == 0 && clean.Added.Count > 0 && !manualImport)
					{
						break;
					}
				}
			}
			(string Name, bool Renamed, string Note) organized = (Name: showName, Renamed: false, Note: "");
			if (addedAll.Count > 0)
			{
				progress?.Report("整理目录与文件名…");
				organized = await OrganizeAfterTransferAsync(folder, showName, title, ct, manualImport).ConfigureAwait(continueOnCapturedContext: false);
			}
			var (orgn, _, _) = organized;
			if (addedAll.Count > 0)
			{
				if (watchId != null)
				{
					_store.RecordTransfer(new TransferRecord
					{
						Title = showName,
						Episode = addedAll.Max().ToString(CultureInfo.InvariantCulture),
						Folder = folder.RawValue,
						Url = lastUrl,
						Quality = "",
						At = DateTime.Now,
						Automatic = true
					}, watchId);
				}
				string partName = (((pick?.Season ?? 0) >= 2) ? $"/s{pick.Season:D2}" : "");
				string msg = $"已收进 {folder.RawValue}/{((orgn.Length > 0) ? orgn : showName)}{partName}";
				msg += (organized.Renamed ? "，文件已改名" : "，但改名没完成（下次巡检会再试）");
				List<int> eps = addedAll.OrderBy((int x) => x).ToList();
				msg += (isMovie ? $"；新增 {eps.Count} 个文件" : $"；新增 {eps.Count} 集：第 {string.Join("、", eps.Take(15))}{((eps.Count > 15) ? "…" : "")} 集");
				if (usedUrls.Count > 1)
				{
					msg += $"（来自 {usedUrls.Count} 条不同分享）";
				}
				if (total > 0)
				{
					HashSet<int> nowHave = have.Concat(addedAll).ToHashSet();
					List<int> missing = (from e in Enumerable.Range(1, total)
						where !nowHave.Contains(e)
						select e).ToList();
					msg += ((missing.Count == 0) ? $"；TMDB 记录 {total} 集，现在已齐" : $"；TMDB 记录 {total} 集，还差 {missing.Count} 集（第 {string.Join("、", missing.Take(12))}{((missing.Count > 12) ? "…" : "")} 集），可以再点一次从别的分享补");
				}
				if (removedTotal > 0)
				{
					msg += $"；清掉 {removedTotal} 个重复/无关文件";
				}
				msg += "（结构：第一部在剧名目录，第 2 部起才建 s02/s03）";
				return new Outcome
				{
					Ok = true,
					Message = msg,
					AddedEpisodes = eps,
					UsedURL = lastUrl,
					Switched = Math.Max(0, usedUrls.Count - 1),
					OrganizedAs = orgn,
					Renamed = organized.Renamed,
					AllEpisodes = (from x in have.Concat(addedAll)
						orderby x
						select x).ToList(),
					RemovedDuplicates = removedTotal,
					AddedBytes = addedBytes
				};
			}
			if (total > 0)
			{
				HashSet<int> want2 = ((pick == null || pick.WantsAll) ? Enumerable.Range(1, total).ToHashSet() : Enumerable.Range(1, total).Where(pick.Contains).ToHashSet());
				want2.ExceptWith(have);
				if (want2.Count == 0)
				{
					return new Outcome
					{
						Ok = true,
						Message = $"《{title}》已经有全部 {total} 集了，没有重复保存",
						AllEpisodes = have.OrderBy((int x) => x).ToList(),
						OrganizedAs = orgn,
						Renamed = organized.Renamed
					};
				}
			}
			if (reasons.Count > 0)
			{
				string head = (manualImport ? "这条链接转存失败，原因：" : $"试过 {reasons.Count} 条分享都没成功，原因：");
				string body = string.Join("\n", from x in reasons.Distinct()
					select "· " + x);
				return Outcome.Fail(head + "\n" + body);
			}
			Log.Warn($"转存未开始或全部跳过：manual={manualImport} 候选={candidates.Count} 队列={queue.Count} 已试={tried} 上限={attemptLimit}");
			string diag = $"（诊断：候选 {candidates.Count} 条、待试 {queue.Count} 条、已试 {tried} 条）";
			return Outcome.Fail((lastMessage.Length > 0) ? lastMessage : ("转存没有开始：链接没有被使用" + diag));
		}
		catch (QuarkAuthException ex4)
		{
			return Outcome.Fail(ex4.Message);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex6)
		{
			Log.Error("转存异常：" + ex6);
			return Outcome.Fail("转存失败：" + ex6.Message);
		}
	}

	public static HashSet<int>? NeededEpisodes(HashSet<int> have, EpisodePick? pick, int total)
	{
		if (pick != null && !pick.WantsAll)
		{
			int count = ((total > 0) ? total : 3000);
			HashSet<int> hashSet = Enumerable.Range(1, count).Where(pick.Contains).ToHashSet();
			return (hashSet.Count == 0) ? null : hashSet;
		}
		if (have.Count == 0)
		{
			return null;
		}
		if (total <= 0)
		{
			return null;
		}
		HashSet<int> hashSet2 = (from e in Enumerable.Range(1, total)
			where !have.Contains(e)
			select e).ToHashSet();
		return (hashSet2.Count == 0) ? null : hashSet2;
	}

	public async Task<Outcome> TransferOneAsync(SearchResult result, MediaFolder folder, string showTitle, (int Lo, int Hi)? skipRange = null, string skipText = "", EpisodePick? pick = null, bool manualImport = false, CancellationToken ct = default(CancellationToken), int? skipSeason = null, bool partsEnabled = false, string watchedParts = "", HashSet<int>? haveEpisodes = null, HashSet<EpKey>? haveEpisodeKeys = null)
	{
		(string PwdId, string Passcode)? parsed = QuarkClient.ParseShareUrl(result.Url);
		if (!parsed.HasValue)
		{
			(string PwdId, string Passcode)? resolved = await QuarkClient.ResolveShareAsync(result.Url, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!resolved.HasValue)
			{
				string preview = ((result.Url.Length <= 60) ? result.Url : (result.Url.Substring(0, 60) + "…"));
				Log.Warn("转存时认不出夸克分享链：" + preview);
				return Outcome.Fail("这不是夸克分享链，无法转存：" + preview + "（正确格式：https://pan.quark.cn/s/xxxxxx）");
			}
			string fixedUrl = "https://pan.quark.cn/s/" + resolved.Value.PwdId + (string.IsNullOrEmpty(resolved.Value.Passcode) ? "" : ("?pwd=" + Uri.EscapeDataString(resolved.Value.Passcode)));
			Log.Write("分享链接已自动解析：" + Shorten(result.Url, 60) + " → " + fixedUrl);
			result.Url = fixedUrl;
			parsed = resolved;
		}
		QuarkClient client = new QuarkClient(_store.QuarkCookie);
		string showName = (showTitle ?? "").Trim();
		if (showName.Length == 0)
		{
			showName = NormalizeShowFolder(showTitle);
		}
		if (!manualImport)
		{
			showName = NormalizeShowFolder(showTitle);
		}
		try
		{
			(string Id, bool Created) show = await ShowFolderIdAsync(showName, (await client.FindOrCreateFolderAsync(folder.FolderName(_cfg), _store.RootFid, ct).ConfigureAwait(continueOnCapturedContext: false)).Item1, client, ct).ConfigureAwait(continueOnCapturedContext: false);
			string destParent = show.Id;
			HashSet<string> before = (await client.ListItemsAsync(destParent, 1, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Select((QuarkItem x) => x.Fid).ToHashSet();
			string stoken = await client.ShareTokenAsync(parsed.Value.PwdId, parsed.Value.Passcode, ct).ConfigureAwait(continueOnCapturedContext: false);
			List<QuarkItem> detail = await client.ShareDetailAsync(parsed.Value.PwdId, stoken, "0", 12, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (detail.Count == 0)
			{
				return Outcome.Fail("分享内容为空（链接可能已失效）");
			}
			List<QuarkItem> files = await client.ShareTreeAsync(parsed.Value.PwdId, stoken, 4, ct).ConfigureAwait(continueOnCapturedContext: false);
			List<string> innerNames = detail.Select((QuarkItem d) => d.Name).ToList();
			bool outerOk = true;
			if (!manualImport)
			{
				outerOk = IsShareAboutShow(result, showTitle);
				int bestAffinity = innerNames.Select((string n) => ShareRules.NameAffinity(n, showTitle).GetValueOrDefault()).DefaultIfEmpty(0).Max();
				if (!outerOk && bestAffinity == 0 && innerNames.Count > 0 && detail.Count == 1 && detail[0].IsDir && !ShareRules.IsGenericFolderName(detail[0].Name))
				{
					return Outcome.Fail($"这条分享里装的是《{ShareRules.PureName(detail[0].Name)}》，不是《{SharePureName(showTitle)}》，已跳过");
				}
			}
			else
			{
				Log.Write($"手动导入：按你填的剧名「{(showTitle ?? "").Trim()}」处理，分享内层目录 {innerNames.Count} 个（不做剧名比对）");
			}
			List<QuarkItem> toSave = files.Where((QuarkItem quarkItem) => !quarkItem.IsDir).ToList();
			if (toSave.Count == 0)
			{
				return Outcome.Fail("这条分享是空的（没有视频文件），已跳过，不会建空文件夹");
			}
			if (!toSave.Any((QuarkItem quarkItem) => ShareRules.IsVideo(quarkItem.Name)))
			{
				return Outcome.Fail("这条分享里没有视频文件（只有图片/安装包），已跳过");
			}
			if (folder.IsMovie && !manualImport)
			{
				List<QuarkItem> vids = toSave.Where((QuarkItem quarkItem) => ShareRules.IsVideo(quarkItem.Name)).ToList();
				long totalBytes = vids.Sum((QuarkItem v) => v.Size);
				long avgMB = ((vids.Count == 0) ? 0 : (totalBytes / vids.Count / 1024 / 1024));
				if (vids.Count > 6 && avgMB < 120)
				{
					return Outcome.Fail($"这条分享不是电影正片（{vids.Count} 个文件、平均 {avgMB}MB 一个，像短剧/片段），已跳过");
				}
			}
			int tmdbTotal = await ExpectedEpisodesAsync(showTitle, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (tmdbTotal > 0 && !manualImport)
			{
				int over = (from quarkItem in toSave.Where((QuarkItem quarkItem) =>
					{
						int result2;
						if (!quarkItem.IsDir)
						{
							int? num = ShareRules.Episode(quarkItem.Name);
							if (num.HasValue)
							{
								int valueOrDefault = num.GetValueOrDefault();
								result2 = ((valueOrDefault > tmdbTotal) ? 1 : 0);
								goto IL_0031;
							}
						}
						result2 = 0;
						goto IL_0031;
						IL_0031:
						return (byte)result2 != 0;
					})
					select ShareRules.Episode(quarkItem.Name).Value).DefaultIfEmpty(0).Max();
				if (over > 0)
				{
					return Outcome.Fail($"这条分享集号到第 {over} 集，超过 TMDB 记录的总集数 {tmdbTotal} 集，判定不是《{SharePureName(showTitle)}》，整条跳过换下一条");
				}
			}
			List<QuarkItem> localVideos = toSave.Where((QuarkItem quarkItem) => ShareRules.IsVideo(quarkItem.Name) && !IsJunkFile(quarkItem.Name) && (manualImport || !IsTooSmall(quarkItem.Name, quarkItem.Size))).ToList();
			if (localVideos.Count == 0)
			{
				return Outcome.Fail(manualImport ? "这条分享里没有可播放的视频文件（可能只有图片/安装包/压缩包）" : $"这条分享没有符合本地规则的视频（需可播放且至少 {_cfg.EffectiveMinVideoMB}MB），整条跳过换下一条");
			}
			HashSet<string> aiTargets = null;
			int semanticFiltered = 0;
			if (!manualImport && SemanticJudge.Config.Load() != null)
			{
				List<SemanticJudge.Verdict> verdicts = await SemanticJudge.ClassifyAsync(SharePureName(showTitle), TmdbYearHint(showTitle), folder.IsMovie ? "movie" : "tv", result.Title, localVideos.Select((QuarkItem quarkItem) => new SemanticJudge.FileItem(quarkItem.Name, (int)(quarkItem.Size / 1024 / 1024))).ToList(), 30, bypassCooldown: false, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (verdicts == null)
				{
					return Outcome.Fail("AI 判定暂时不可用，为避免存入不确定内容，这条分享先跳过换下一条");
				}
				aiTargets = (from v in verdicts
					where v.Kind == SemanticJudge.VerdictKind.Target
					select v.Name).ToHashSet(StringComparer.Ordinal);
				semanticFiltered = localVideos.Count - Enumerable.Count(localVideos, (QuarkItem quarkItem) => aiTargets.Contains(quarkItem.Name));
				if (aiTargets.Count == 0)
				{
					return Outcome.Fail("AI 判断这条分享没有《" + SharePureName(showTitle) + "》正片，整条跳过换下一条");
				}
			}
			ShareRules.Filter rules = ShareRules.CreateFilter(pick, tmdbTotal);
			int totalBefore = Enumerable.Count(toSave, (QuarkItem quarkItem) => !quarkItem.IsDir);
			bool outerConfirmed = outerOk && !result.IsMegaPack;
			ShareRules.CjkOnly(SharePureName(showTitle));
			List<string> otherShows = ShowNameHints(result.Title, showTitle);
			toSave = toSave.Where((QuarkItem quarkItem) =>
			{
				if (quarkItem.IsDir || !ShareRules.IsVideo(quarkItem.Name))
				{
					return false;
				}
				if (IsJunkFile(quarkItem.Name))
				{
					return false;
				}
				if (!manualImport && IsTooSmall(quarkItem.Name, quarkItem.Size))
				{
					return false;
				}
				if (manualImport)
				{
					int? num = ShareRules.Episode(quarkItem.Name);
					int season2 = Math.Max(1, ShareRules.Season(quarkItem.Name));
					if (pick != null && !pick.WantsAll)
					{
						if (folder.IsMovie)
						{
							int ep2 = ShareRules.Episode(quarkItem.Name) ?? 1;
							if (!pick.Contains(ep2))
							{
								return false;
							}
						}
						else
						{
							if (!pick.WantsSeason(season2))
							{
								return false;
							}
							if (!num.HasValue)
							{
								return false;
							}
							if (!pick.Contains(num.Value))
							{
								return false;
							}
						}
					}
					if (folder.IsMovie && WatchedRangeHelper.IsPartWatched(partsEnabled, watchedParts, ShareRules.Episode(quarkItem.Name) ?? 1))
					{
						return false;
					}
					if (!folder.IsMovie && haveEpisodeKeys != null)
					{
						EpKey item = new EpKey(season2, num ?? (-1));
						if (num.HasValue && haveEpisodeKeys.Contains(item))
						{
							return false;
						}
					}
					if (num.HasValue && skipRange.HasValue && WatchedRangeHelper.ShouldSkip(skipRange, skipSeason, season2, num.Value))
					{
						return false;
					}
					return true;
				}
				if (aiTargets != null && !aiTargets.Contains(quarkItem.Name))
				{
					return false;
				}
				if (!ShareRules.HasEvidence(quarkItem.Name, showTitle, outerConfirmed))
				{
					return false;
				}
				if (!outerOk && !ShareRules.BelongsToShow(quarkItem.Name, showTitle, otherShows))
				{
					return false;
				}
				if (skipRange.HasValue)
				{
					int? num2 = ShareRules.Episode(quarkItem.Name);
					if (num2.HasValue)
					{
						int valueOrDefault = num2.GetValueOrDefault();
						if (WatchedRangeHelper.Contains(skipRange, valueOrDefault))
						{
							return false;
						}
					}
				}
				return rules.Accepts(quarkItem.Name, showTitle);
			}).ToList();
			if (semanticFiltered > 0)
			{
				Log.Write($"AI 判定排除 {semanticFiltered} 个非正片候选");
			}
			Dictionary<EpKey, QuarkItem> byEpisode = new Dictionary<EpKey, QuarkItem>();
			List<QuarkItem> keepList = new List<QuarkItem>();
			foreach (QuarkItem f in toSave)
			{
				int? ep = ShareRules.Episode(f.Name);
				if (!ep.HasValue)
				{
					keepList.Add(f);
					continue;
				}
				int season = Math.Max(1, ShareRules.Season(f.Name));
				EpKey key = new EpKey(season, ep.Value);
				if (byEpisode.TryGetValue(key, out QuarkItem prev))
				{
					if (Better(f, prev))
					{
						byEpisode[key] = f;
					}
				}
				else
				{
					byEpisode[key] = f;
				}
				prev = null;
			}
			keepList.AddRange(from kv in byEpisode
				orderby kv.Key.Season, kv.Key.Episode
				select kv.Value);
			toSave = keepList;
			if (toSave.Count == 0)
			{
				if (skipRange.HasValue && skipText.Length > 0)
				{
					return Outcome.Fail("这条分享里只有已观看的集（" + skipText + "），不用补");
				}
				if (haveEpisodes != null && haveEpisodes.Count > 0)
				{
					return new Outcome
					{
						Ok = true,
						Message = $"《{showTitle}》已是最新：目录里已有 {haveEpisodes.Count} 集，这条分享里没有更新的集",
						AllEpisodes = haveEpisodes.OrderBy((int x) => x).ToList(),
						OrganizedAs = showName
					};
				}
				string what = ((pick != null && !pick.WantsAll) ? pick.Summary : "这部剧的");
				return Outcome.Fail("这条分享里没有 " + what + "（分享里只有别的剧号/别的文件），一集都没存");
			}
			if (!(await client.PollTaskAsync(await client.SaveShareAsync(parsed.Value.PwdId, stoken, toSave, destParent, ct).ConfigureAwait(continueOnCapturedContext: false), 12, 800, ct).ConfigureAwait(continueOnCapturedContext: false)))
			{
				return Outcome.Fail("转存任务没有在预期时间内完成，稍后到网盘确认");
			}
			List<QuarkItem> newItems = (await client.ListAllItemsAsync(destParent, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((QuarkItem x) => !before.Contains(x.Fid)).ToList();
			int keptCount = toSave.Count;
			string filteredNote = ((totalBefore > keptCount) ? $"（分享里 {totalBefore} 个文件，只存了属于这部剧的 {keptCount} 个）" : "");
			string landed = await new RenameFeature(_store).LocateByFidAsync(show.Id, ct).ConfigureAwait(continueOnCapturedContext: false);
			Log.Write($"【转存落位】fid={show.Id} 真实路径={landed ?? "（未找到）"}，新增 {newItems.Count} 项");
			string landedNote = (string.IsNullOrEmpty(landed) ? (folder.RawValue + "/" + showName) : landed);
			if (newItems.Count == 0)
			{
				return new Outcome
				{
					Ok = true,
					Message = "已转存到 " + landedNote + filteredNote + "（夸克提示无新增文件）",
					TargetFid = show.Id,
					LandedPath = (landed ?? "")
				};
			}
			string summary = string.Join("、", from x in newItems.Take(3)
				select x.Name);
			return new Outcome
			{
				Ok = true,
				Message = $"已转存 {newItems.Count} 项到 {landedNote}{filteredNote}：{summary}",
				TargetFid = show.Id,
				LandedPath = (landed ?? "")
			};
		}
		catch (QuarkAuthException ex)
		{
			return Outcome.Fail(ex.Message);
		}
		catch (QuarkException ex2)
		{
			if (ex2.IsDeadLink)
			{
				return Outcome.Fail("分享已作废（失效/取消/违规封禁），这条链接拉黑，换下一条");
			}
			return Outcome.Fail(ex2.Message);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex4)
		{
			Log.Warn("转存失败：" + ex4.Message);
			return Outcome.Fail(ex4.Message);
		}
	}

	private static bool IsCopySuffix(string? name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name);
		return Regex.IsMatch(fileNameWithoutExtension, "\\s*[(（]\\s*\\d{1,3}\\s*[)）]$") || Regex.IsMatch(fileNameWithoutExtension, "\\s*[-_ ]?[Cc]opy(\\s*\\d{1,3})?$");
	}

	private static string StripCopySuffix(string name)
	{
		string extension = Path.GetExtension(name);
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(name);
		fileNameWithoutExtension = Regex.Replace(fileNameWithoutExtension, "\\s*[(（]\\s*\\d{1,3}\\s*[)）]$", "");
		fileNameWithoutExtension = Regex.Replace(fileNameWithoutExtension, "\\s*[-_ ]?[Cc]opy(\\s*\\d{1,3})?$", "");
		return fileNameWithoutExtension + extension;
	}

	private static bool Better(QuarkItem a, QuarkItem b)
	{
		if (a.Size != b.Size)
		{
			return a.Size > b.Size;
		}
		bool flag = ShareRules.HasHan(a.Name);
		bool flag2 = ShareRules.HasHan(b.Name);
		return flag && !flag2;
	}

	public async Task<(string Id, bool Created)> ShowFolderIdAsync(string showName, string categoryId, QuarkClient client, CancellationToken ct = default(CancellationToken))
	{
		List<QuarkItem> dirs = (await client.ListAllItemsAsync(categoryId, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((QuarkItem x) => x.IsDir).ToList();
		QuarkItem same = dirs.FirstOrDefault((QuarkItem d) => d.Name == showName);
		if (same != null)
		{
			await MergeDuplicateFoldersAsync(same, categoryId, showName, client, ct).ConfigureAwait(continueOnCapturedContext: false);
			return (Id: same.Fid, Created: false);
		}
		QuarkItem same2 = (from d in dirs
			where ShareRules.FolderIsShow(d.Name, showName) && !ShareRules.IsGenericFolderName(d.Name)
			orderby d.Name.Length
			select d).FirstOrDefault();
		if (same2 != null)
		{
			await MergeDuplicateFoldersAsync(same2, categoryId, showName, client, ct).ConfigureAwait(continueOnCapturedContext: false);
			return (Id: same2.Fid, Created: false);
		}
		return (Id: await client.CreateFolderAsync(showName, categoryId, ct).ConfigureAwait(continueOnCapturedContext: false), Created: true);
	}

	public async Task MergeDuplicateFoldersAsync(QuarkItem primary, string categoryId, string showName, QuarkClient client, CancellationToken ct = default(CancellationToken))
	{
		List<QuarkItem> dups = (await client.ListAllItemsAsync(categoryId, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((QuarkItem d) => d.IsDir && d.Fid != primary.Fid && (ShareRules.FolderIsShow(d.Name, showName) || d.Name == primary.Name)).ToList();
		int moved = 0;
		foreach (QuarkItem dup in dups)
		{
			ct.ThrowIfCancellationRequested();
			List<QuarkItem> kids = await client.ListAllItemsAsync(dup.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
			List<string> files = (from k in kids
				where !k.IsDir
				select k.Fid).ToList();
			foreach (QuarkItem dir in kids.Where((QuarkItem k) => k.IsDir))
			{
				List<QuarkItem> subFiles = (await client.ListAllItemsAsync(dir.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((QuarkItem x) => !x.IsDir).ToList();
				if (subFiles.Count > 0)
				{
					try
					{
						await client.MoveAsync(subFiles.Select((QuarkItem x) => x.Fid), dup.Fid, ct).ConfigureAwait(continueOnCapturedContext: false);
						files.AddRange(subFiles.Select((QuarkItem x) => x.Fid));
					}
					catch (QuarkException ex)
					{
						QuarkException ex2 = ex;
						Log.Warn("提出「" + dir.Name + "」里的文件失败：" + ex2.Message);
					}
				}
				await TryDeleteEmptyFolderAsync(client, dir.Fid, dir.Name, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (files.Count > 0)
			{
				try
				{
					await client.MoveAsync(files, primary.Fid, ct).ConfigureAwait(continueOnCapturedContext: false);
					moved += files.Count;
				}
				catch (QuarkException ex)
				{
					QuarkException ex3 = ex;
					Log.Warn("合并「" + dup.Name + "」失败：" + ex3.Message);
				}
			}
			await TryDeleteEmptyFolderAsync(client, dup.Fid, dup.Name, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		foreach (QuarkItem dir2 in (await client.ListAllItemsAsync(primary.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((QuarkItem x) => x.IsDir))
		{
			List<QuarkItem> vids = (await client.ListAllItemsAsync(dir2.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((QuarkItem x) => !x.IsDir && ShareRules.IsVideo(x.Name)).ToList();
			if (vids.Count == 0)
			{
				continue;
			}
			try
			{
				await client.MoveAsync(vids.Select((QuarkItem x) => x.Fid), primary.Fid, ct).ConfigureAwait(continueOnCapturedContext: false);
				moved += vids.Count;
				Log.Write($"把「{dir2.Name}」里的 {vids.Count} 个视频提到「{primary.Name}」");
			}
			catch (QuarkException ex)
			{
				QuarkException ex4 = ex;
				Log.Warn("拍平「" + dir2.Name + "」失败：" + ex4.Message);
			}
			await TryDeleteEmptyFolderAsync(client, dir2.Fid, dir2.Name, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		if (moved > 0)
		{
			await DedupeFolderAsync(primary.Fid, primary.Name, client, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private static async Task TryDeleteEmptyFolderAsync(QuarkClient client, string fid, string name, CancellationToken ct)
	{
		try
		{
			if ((await client.ListAllItemsAsync(fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Count <= 0)
			{
				await client.DeleteAsync(new string[1] { fid }, ct).ConfigureAwait(continueOnCapturedContext: false);
				Log.Write("删除空目录「" + name + "」");
			}
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Log.Warn("删除空目录「" + name + "」失败：" + ex2.Message);
		}
	}

	public async Task<int> DedupeFolderAsync(string folderId, string folderName, QuarkClient client, CancellationToken ct = default(CancellationToken))
	{
		List<QuarkItem> items = await client.ListAllItemsAsync(folderId, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
		Dictionary<int, QuarkItem> byEp = new Dictionary<int, QuarkItem>();
		List<QuarkItem> delete = new List<QuarkItem>();
		foreach (QuarkItem it in items.Where((QuarkItem x) => !x.IsDir && ShareRules.IsVideo(x.Name)))
		{
			int? ep = ShareRules.Episode(it.Name);
			if (!ep.HasValue)
			{
				if (IsCopySuffix(it.Name) && items.Any((QuarkItem o) => !o.IsDir && o.Fid != it.Fid && o.Name == StripCopySuffix(it.Name)))
				{
					delete.Add(it);
				}
				continue;
			}
			if (byEp.TryGetValue(ep.Value, out QuarkItem prev))
			{
				if (Better(it, prev) || (it.Size == prev.Size && IsCopySuffix(prev.Name) && !IsCopySuffix(it.Name)))
				{
					delete.Add(prev);
					byEp[ep.Value] = it;
				}
				else
				{
					delete.Add(it);
				}
			}
			else
			{
				byEp[ep.Value] = it;
			}
			prev = null;
		}
		if (delete.Count == 0)
		{
			return 0;
		}
		try
		{
			await client.DeleteAsync(delete.Select((QuarkItem x) => x.Fid), ct).ConfigureAwait(continueOnCapturedContext: false);
			Log.Write($"「{folderName}」同集去重：删掉 {delete.Count} 个（每集保留体积最大的）");
			return delete.Count;
		}
		catch (Exception ex)
		{
			Log.Warn("「" + folderName + "」去重删除失败：" + ex.Message);
			return 0;
		}
	}

	public async Task<TidyResult> TidyAfterTransferAsync(Outcome outcome, MediaFolder folder, string showName, QuarkClient client, HashSet<int> before, EpisodePick? pick, CancellationToken ct = default(CancellationToken), bool manualImport = false)
	{
		TidyResult res = new TidyResult();
		List<QuarkItem> items;
		try
		{
			items = await client.ListAllItemsAsync(outcome.TargetFid, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Log.Warn("收拾目录时读取失败：" + ex2.Message);
			return res;
		}
		string pureName = ShareRules.CjkOnly(ShowPureName(showName));
		List<string> deleteFids = new List<string>();
		Dictionary<int, QuarkItem> byEpisode = new Dictionary<int, QuarkItem>();
		List<QuarkItem> noEpisode = new List<QuarkItem>();
		foreach (QuarkItem it in items.Where((QuarkItem x) => !x.IsDir))
		{
			int? ep = ShareRules.Episode(it.Name);
			if (IsJunkFile(it.Name))
			{
				deleteFids.Add(it.Fid);
			}
			else if (manualImport)
			{
				noEpisode.Add(it);
			}
			else if (IsTooSmall(it.Name, it.Size))
			{
				deleteFids.Add(it.Fid);
			}
			else if (!ShareRules.BelongsToShow(it.Name, pureName) && ShareRules.HasHan(it.Name))
			{
				deleteFids.Add(it.Fid);
			}
			else if (pick != null && !pick.WantsAll && ep.HasValue && !pick.Contains(ep.Value))
			{
				deleteFids.Add(it.Fid);
			}
			else if (ep.HasValue)
			{
				if (byEpisode.TryGetValue(ep.Value, out QuarkItem prev))
				{
					if (Better(it, prev))
					{
						deleteFids.Add(prev.Fid);
						byEpisode[ep.Value] = it;
					}
					else
					{
						deleteFids.Add(it.Fid);
					}
				}
				else
				{
					byEpisode[ep.Value] = it;
				}
				prev = null;
			}
			else
			{
				noEpisode.Add(it);
			}
		}
		List<string> safe = deleteFids;
		if (safe.Count > 0)
		{
			try
			{
				await client.DeleteAsync(safe, ct).ConfigureAwait(continueOnCapturedContext: false);
				res.Removed = safe.Count;
				Log.Write($"{showName}：清掉 {safe.Count} 个重复集/无关文件");
			}
			catch (QuarkException ex3)
			{
				QuarkException ex4 = ex3;
				Log.Warn(showName + "：清理失败 " + ex4.Message);
			}
		}
		HashSet<int> eps = new HashSet<int>(byEpisode.Keys);
		foreach (QuarkItem it2 in items)
		{
			int? ep2 = ShareRules.Episode(it2.Name);
			if (ep2.HasValue && before.Contains(ep2.Value))
			{
				eps.Add(ep2.Value);
			}
		}
		res.Added = eps.Where((int e) => !before.Contains(e)).ToHashSet();
		res.AllEpisodes = eps.OrderBy((int x) => x).ToList();
		res.MaxEpisode = eps.DefaultIfEmpty(0).Max();
		res.AddedBytes = byEpisode.Values.Concat(noEpisode).Sum((QuarkItem x) => x.Size);
		return res;
	}

	public async Task<int> TidyNestedAsync(Outcome outcome, MediaFolder folder, string showName, QuarkClient client, EpisodePick? pick, bool madeRootFolder, CancellationToken ct = default(CancellationToken))
	{
		string rootId = outcome.TargetFid;
		if (string.IsNullOrEmpty(rootId))
		{
			return 0;
		}
		int moved = 0;
		try
		{
			if (madeRootFolder)
			{
				List<QuarkItem> list = await client.ListAllItemsAsync(rootId, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
				List<string> taken = list.Select((QuarkItem x) => x.Name).ToList();
				foreach (QuarkItem dir in list.Where((QuarkItem quarkItem) => quarkItem.IsDir && (quarkItem.Name == folder.FolderName(_cfg) || quarkItem.Name == showName)).ToList())
				{
					foreach (QuarkItem k in await client.ListAllItemsAsync(dir.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						try
						{
							await client.MoveAsync(new string[1] { k.Fid }, rootId, ct).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (QuarkException)
						{
							continue;
						}
						string now = k.Name;
						if (taken.Contains(now))
						{
							now = ShareRules.UniqueIn(now, taken);
							try
							{
								await client.RenameAsync(k.Fid, now, ct).ConfigureAwait(continueOnCapturedContext: false);
							}
							catch (QuarkException)
							{
							}
						}
						taken.Add(now);
						moved++;
					}
					if ((await client.ListAllItemsAsync(dir.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Count == 0)
					{
						try
						{
							await client.DeleteAsync(new string[1] { dir.Fid }, ct).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (QuarkException)
						{
						}
					}
				}
			}
			List<QuarkItem> level = await client.ListAllItemsAsync(rootId, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
			for (int depth = 0; depth < 3; depth++)
			{
				List<QuarkItem> subDirs = level.Where((QuarkItem quarkItem) => quarkItem.IsDir).ToList();
				if (subDirs.Count == 0)
				{
					break;
				}
				List<QuarkItem> next = new List<QuarkItem>();
				foreach (QuarkItem d in subDirs)
				{
					foreach (QuarkItem k2 in await client.ListAllItemsAsync(d.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						if (k2.IsDir)
						{
							next.Add(k2);
							continue;
						}
						int num2;
						if (pick != null && !pick.WantsAll)
						{
							int? num = ShareRules.Episode(k2.Name);
							if (num.HasValue)
							{
								int ep = num.GetValueOrDefault();
								num2 = ((!pick.Contains(ep)) ? 1 : 0);
								goto IL_0957;
							}
						}
						num2 = 0;
						goto IL_0957;
						IL_0957:
						if (num2 == 0)
						{
							try
							{
								await client.MoveAsync(new string[1] { k2.Fid }, rootId, ct).ConfigureAwait(continueOnCapturedContext: false);
								moved++;
							}
							catch (QuarkException)
							{
							}
						}
					}
					if ((await client.ListAllItemsAsync(d.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Count == 0)
					{
						try
						{
							await client.DeleteAsync(new string[1] { d.Fid }, ct).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch (QuarkException)
						{
						}
					}
				}
				level = next;
			}
		}
		catch (QuarkException ex6)
		{
			Log.Warn(showName + "：收平嵌套目录失败 " + ex6.Message);
		}
		return moved;
	}

	public async Task<(string Name, bool Renamed, string Note)> OrganizeAfterTransferAsync(MediaFolder folder, string name, string? title = null, CancellationToken ct = default(CancellationToken), bool forceRename = false)
	{
		string showName = NormalizeShowFolder(name);
		if (!forceRename && !_cfg.RenameTogetherWithPatrol)
		{
			Log.Write("改名开关关闭：" + showName + " 只转存，不改名（交给「Infuse 改名」）");
			return (Name: showName, Renamed: false, Note: "只转存，已关闭「保存完紧接着改名」");
		}
		if (forceRename && !_cfg.RenameTogetherWithPatrol)
		{
			Log.Write("手动转存：按 Mac 版行为强制改名 " + showName + "（不受「保存完紧接着改名」开关影响）");
		}
		try
		{
			RenameFeature svc = new RenameFeature(_store);
			string cat = folder.DavPath(_cfg);
			OpenListClient client = OpenListClient.FromSettings();
			try
			{
				if (await client.ExistsAsync(cat.TrimEnd('/') + "/" + showName, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					QuarkClient q = new QuarkClient(_store.QuarkCookie);
					if ((await q.ListItemsAsync((await ShowFolderIdAsync(showName, (await q.FindOrCreateFolderAsync(folder.FolderName(_cfg), _store.RootFid, ct).ConfigureAwait(continueOnCapturedContext: false)).Item1, q, ct).ConfigureAwait(continueOnCapturedContext: false)).Item1, 1, 1, ct).ConfigureAwait(continueOnCapturedContext: false)).Count <= 0)
					{
					}
				}
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				Log.Warn("整理前合并目录失败：" + ex2.Message);
			}
			(string Name, bool Renamed, string Note) organized = await svc.OrganizeAsync(folder, showName, title ?? showName, ct).ConfigureAwait(continueOnCapturedContext: false);
			string summary = organized.Note.Replace("\n", " / ");
			Log.Write("转存后整理 " + name + "：" + summary);
			return organized;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex4)
		{
			Log.Warn("转存后整理失败 " + name + "：" + ex4.Message);
			return (Name: showName, Renamed: false, Note: showName + "：整理失败（" + ex4.Message + "）");
		}
	}

	public async Task<Outcome> CheckManualSeriesLinkAsync(ManualShare share, (int Lo, int Hi)? skipRange = null, CancellationToken ct = default(CancellationToken))
	{
		return await DirectManualTransferAsync(new SearchResult(share.Url, share.Title, "manual"), skipRange: skipRange ?? share.WatchedRange, title: share.Title, folder: share.Folder, skipText: share.WatchedText, pick: null, progress: null, ct: ct, skipSeason: share.WatchedSeason, partsEnabled: share.WatchedEnabled, watchedParts: share.WatchedPartsText).ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task<(bool Renamed, string Name, string Message)> FinishManualUpdateAsync(ManualShare share, Outcome outcome, CancellationToken ct = default(CancellationToken))
	{
		if (outcome == null || !outcome.Ok)
		{
			return (Renamed: false, Name: "", Message: outcome?.Message ?? "转存没有成功");
		}
		string title = (share.Title ?? "").Trim();
		if (title.Length == 0)
		{
			return (Renamed: false, Name: "", Message: "剧名是空的，跳过改名");
		}
		try
		{
			(string Name, bool Renamed, string Note) renamed = await new RenameFeature(_store).RenameByQuarkAsync(outcome.TargetFid ?? "", title, share.Folder, ct).ConfigureAwait(continueOnCapturedContext: false);
			Log.Write("【更新收尾】改名结果：" + renamed.Note.Replace("\n", " / "));
			return (Renamed: renamed.Renamed, Name: renamed.Name, Message: renamed.Note);
		}
		catch (Exception ex)
		{
			Log.Warn("【更新收尾】改名失败：" + ex.Message);
			return (Renamed: false, Name: title, Message: "改名失败：" + ex.Message);
		}
	}

	public async Task<string> UpdateManualShareAsync(ManualShare share, CancellationToken ct = default(CancellationToken))
	{
		if (!_store.IsQuarkConnected)
		{
			return "先在设置里连接夸克网盘";
		}
		int before = 0;
		try
		{
			QuarkFileOps ops = QuarkFileOps.FromStore(_store);
			string dir = share.Folder.DavPath(_cfg).TrimEnd('/') + "/" + (share.Title ?? "").Trim();
			if (await ops.ExistsAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				before = (await ops.ListVideosDeepAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false)).Count;
			}
		}
		catch
		{
		}
		Outcome outcome = await CheckManualSeriesLinkAsync(share, null, ct).ConfigureAwait(continueOnCapturedContext: false);
		string line = outcome.Message;
		if (!outcome.Ok)
		{
			_store.UpdateManualShare(share.Id, null, outcome.Message);
			try
			{
				await Bark.SendAsync("《" + share.Title + "》更新失败", outcome.Message, "已保存链接", ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				Log.Warn("推送失败消息失败：" + ex2.Message);
			}
			return line;
		}
		var (renamed, name, note) = await FinishManualUpdateAsync(share, outcome, ct).ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			QuarkFileOps ops2 = QuarkFileOps.FromStore(_store);
			string dir2 = share.Folder.DavPath(_cfg).TrimEnd('/') + "/" + (name ?? share.Title ?? "").Trim();
			if (await ops2.ExistsAsync(dir2, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				int after = (await ops2.ListVideosDeepAsync(dir2, ct).ConfigureAwait(continueOnCapturedContext: false)).Count;
				int added = Math.Max(0, after - before);
				line = "《" + share.Title + "》" + ((added > 0) ? $"新增 {added} 集" : "已是最新") + (renamed ? "，已改名" : "，改名待补") + $"（目录里共 {after} 个文件）";
				string head = ((added > 0) ? $"《{share.Title}》新增 {added} 集" : ("《" + share.Title + "》已是最新")) + (renamed ? "并改名" : "（改名待补）");
				string body = note + (string.IsNullOrEmpty(note) ? "" : "\n") + $"目录：{name}（共 {after} 个文件）";
				try
				{
					await Bark.SendAsync(head, body, "已保存链接", ct).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception ex3)
				{
					Log.Warn("推送失败消息失败：" + ex3.Message);
				}
				return line;
			}
		}
		catch (Exception ex4)
		{
			Log.Warn("更新后统计失败：" + ex4.Message);
		}
		try
		{
			await Bark.SendAsync("《" + share.Title + "》更新完成", note, "已保存链接", ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
		return line + (renamed ? ("；已改名：" + name) : "；改名未完成，可稍后重试");
	}

	public async Task<List<SearchResult>> RankedAsync(IEnumerable<SearchResult> candidates, string title, HashSet<int> haveEpisodes, HashSet<string> alreadySaved, EpisodePickPolicy policy, CancellationToken ct = default(CancellationToken))
	{
		int expected = await ExpectedEpisodesAsync(title, ct).ConfigureAwait(continueOnCapturedContext: false);
		int newestLocal = haveEpisodes.DefaultIfEmpty(0).Max();
		List<(SearchResult R, double S, int Ep)> scored = new List<(SearchResult, double, int)>();
		foreach (SearchResult r in candidates.Where((SearchResult c) => c.IsQuark))
		{
			if (r.IsMegaPack || ShareRules.IsMultiShowBundle(r.Title) || ShareRules.IsBundlePack(r.Title))
			{
				continue;
			}
			int? strength = ResourceSearch.MatchStrength(r.Title, title);
			int ep = r.MaxEpisode;
			double s = (double)r.Score + (double)(strength.GetValueOrDefault() * 25);
			if (!strength.HasValue)
			{
				s -= 80.0;
			}
			if (alreadySaved.Contains(r.Url))
			{
				s -= 35.0;
			}
			if (ShareRules.LooksLikeFullPack(r.Title))
			{
				s -= 10.0;
			}
			if (expected <= 0 || ep <= expected)
			{
				if (ep == 0)
				{
					s -= 8.0;
				}
				if (newestLocal > 0 && ep > newestLocal && ep - newestLocal > GapWindow)
				{
					s -= 20.0;
				}
				if (policy == EpisodePickPolicy.Latest && newestLocal > 0 && ep > newestLocal)
				{
					s += 5.0;
				}
				if (!string.IsNullOrEmpty(r.Passcode))
				{
					s++;
				}
				scored.Add((r, s, ep));
			}
		}
		int baseline = Math.Max(0, newestLocal);
		return (from t in (from t in scored
				orderby Math.Max(t.Ep, baseline) descending, t.S descending
				select t).ThenBy(((SearchResult R, double S, int Ep) t) => t.R.Url, StringComparer.Ordinal)
			select t.R).ToList();
	}

	public static SearchResult? PickBest(IEnumerable<SearchResult> candidates, string title)
	{
		return ResourceSearch.FullestShare(candidates, title);
	}

	public async Task<SharePlan> PlanShareAsync(SearchResult r, string target, int expected, QuarkClient client, CancellationToken ct = default(CancellationToken))
	{
		SharePlan plan = new SharePlan();
		(string PwdId, string Passcode)? parsed = QuarkClient.ParseShareUrl(r.Url);
		if (!parsed.HasValue)
		{
			return plan;
		}
		List<QuarkItem> files;
		try
		{
			files = await client.ShareTreeAsync(stoken: await client.ShareTokenAsync(parsed.Value.PwdId, parsed.Value.Passcode, ct).ConfigureAwait(continueOnCapturedContext: false), pwdId: parsed.Value.PwdId, maxDepth: 3, ct: ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception)
		{
			plan.Compatible = false;
			return plan;
		}
		plan.Total = files.Count;
		List<QuarkItem> videos = files.Where((QuarkItem f) => ShareRules.IsVideo(f.Name)).ToList();
		List<QuarkItem> mine = videos.Where((QuarkItem f) => ShareRules.BelongsToShow(f.Name, target) || ShareRules.LooksLikeMaskedName(f.Name, target)).ToList();
		plan.Items = ((mine.Count == 0) ? videos : mine);
		plan.Kept = plan.Items.Count;
		plan.MaxEpisode = plan.Items.Select((QuarkItem f) => ShareRules.Episode(f.Name).GetValueOrDefault()).DefaultIfEmpty(0).Max();
		if (plan.MaxEpisode == 0)
		{
			plan.MaxEpisode = r.MaxEpisode;
		}
		if (expected > 0 && plan.MaxEpisode > expected + 2)
		{
			plan.Compatible = false;
		}
		return plan;
	}

	public async Task<List<SearchResult>> SharesContainingAsync(EpisodePick pick, IReadOnlyList<SearchResult> queue, QuarkClient client, Dictionary<string, HashSet<int>> report, int limit = 10, CancellationToken ct = default(CancellationToken))
	{
		List<SearchResult> outList = new List<SearchResult>();
		ShareRules.Filter rules = ShareRules.CreateFilter(pick);
		foreach (SearchResult r in queue.Take(limit))
		{
			ct.ThrowIfCancellationRequested();
			(string PwdId, string Passcode)? parsed = QuarkClient.ParseShareUrl(r.Url);
			if (parsed.HasValue)
			{
				List<QuarkItem> files;
				try
				{
					files = await client.ShareTreeAsync(stoken: await client.ShareTokenAsync(parsed.Value.PwdId, parsed.Value.Passcode, ct).ConfigureAwait(continueOnCapturedContext: false), pwdId: parsed.Value.PwdId, maxDepth: 3, ct: ct).ConfigureAwait(continueOnCapturedContext: false);
				}
				catch (Exception)
				{
					continue;
				}
				HashSet<int> all = (from f in files
					where !f.IsDir && ShareRules.BelongsToShow(f.Name, "")
					select ShareRules.Episode(f.Name) into e
					where e.HasValue
					select e.Value).ToHashSet();
				report[r.Url] = all;
				HashSet<int> hit = (from f in files
					where !f.IsDir && rules.Accepts(f.Name, "")
					select ShareRules.Episode(f.Name) into e
					where e.HasValue
					select e.Value).ToHashSet();
				if (hit.Count > 0)
				{
					outList.Add(r);
				}
			}
		}
		return outList;
	}

	public async Task<MediaFolder> VerifiedFolderAsync(MediaFolder folder, string title, bool manualImport = false, CancellationToken ct = default(CancellationToken))
	{
		if (manualImport)
		{
			return folder;
		}
		string pure = ShowPureName(title);
		if (pure.Length == 0)
		{
			return folder;
		}
		string kind = await ResourceCenterHelpers.TmdbKindAsync(pure, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (kind == null)
		{
			return folder;
		}
		return (kind == "movie") ? MediaFolder.Movie : MediaFolder.Tv;
	}

	public async Task<int> ExpectedEpisodesAsync(string title, CancellationToken ct = default(CancellationToken))
	{
		string pure = ShowPureName(title);
		string query = ((pure.Length == 0) ? title : pure);
		if (!TmdbClient.HasAccess)
		{
			foreach (AnimePoster.Anime hit in await AnimePoster.SearchAllAsync(query, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				if (ResourceSearch.Relevant(hit.Title, query) && hit.SeasonId > 0)
				{
					(int Total, string Evaluate)? d = await AnimePoster.DetailAsync(hit.SeasonId, ct).ConfigureAwait(continueOnCapturedContext: false);
					if (d.HasValue && d.Value.Total > 0)
					{
						return d.Value.Total;
					}
				}
			}
			return 0;
		}
		TmdbItem best = await TmdbClient.Shared.BestAsync(query, null, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (best == null)
		{
			return 0;
		}
		return await TmdbClient.Shared.EpisodeCountAsync(best.Id, best.Kind, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task<int> TmdbSeasonEpisodesAsync(string title, int season, CancellationToken ct = default(CancellationToken))
	{
		if (season <= 0)
		{
			return 0;
		}
		string pure = ShowPureName(title);
		TmdbItem best = await TmdbClient.Shared.BestAsync((pure.Length == 0) ? title : pure, "tv", ct).ConfigureAwait(continueOnCapturedContext: false);
		if (best == null || best.Kind != "tv")
		{
			return 0;
		}
		return await TmdbClient.Shared.SeasonEpisodeCountAsync(best.Id, season, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	public Task<int> TmdbTotalEpisodesAsync(string title, CancellationToken ct = default(CancellationToken))
	{
		return ExpectedEpisodesAsync(title, ct);
	}

	public static string TmdbYearHint(string name)
	{
		Match match = Regex.Match(name ?? "", "\\b(19|20)\\d{2}\\b");
		return match.Success ? match.Value : "";
	}

	public static string NormalizeShowFolder(string? raw)
	{
		string input = (raw ?? "").Trim();
		input = Regex.Replace(input, "\\s*\\{tmdb-?\\d+\\}", "");
		input = Regex.Replace(input, "\\s*\\{[^}]*\\}", "");
		input = input.Replace("／", "/");
		while (input.Contains("  "))
		{
			input = input.Replace("  ", " ");
		}
		return input.Trim();
	}

	public static string ShowPureName(string folderName)
	{
		string input = NormalizeShowFolder(folderName);
		input = Regex.Replace(input, "\\s*[\\[【(（]\\s*(19|20)\\d{2}\\s*[\\]】)）]\\s*$", "");
		return input.Trim();
	}

	private static string SharePureName(string title)
	{
		return SharePureNamePublic(title);
	}

	public static string SharePureNamePublic(string title)
	{
		return ShowPureName(title);
	}

	public static HashSet<int> EpisodesIn(string? name)
	{
		int? num = ShareRules.Episode(name);
		return (!num.HasValue) ? new HashSet<int>() : new HashSet<int> { num.Value };
	}

	public async Task<List<QuarkItem>> ListVideosAsync(QuarkClient client, string directoryId, int depth = 0, CancellationToken ct = default(CancellationToken))
	{
		if (depth >= 4)
		{
			return new List<QuarkItem>();
		}
		List<QuarkItem> items;
		try
		{
			items = await client.ListItemsAsync(directoryId, 1, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception)
		{
			return new List<QuarkItem>();
		}
		List<QuarkItem> outList = new List<QuarkItem>();
		foreach (QuarkItem item in items)
		{
			if (item.IsDir)
			{
				List<QuarkItem> list = outList;
				list.AddRange(await ListVideosAsync(client, item.Fid, depth + 1, ct).ConfigureAwait(continueOnCapturedContext: false));
			}
			else if (ShareRules.IsVideo(item.Name))
			{
				outList.Add(item);
			}
		}
		return outList;
	}

	public bool IsTooSmall(string name, long size)
	{
		if (!ShareRules.IsVideo(name))
		{
			return false;
		}
		long num = (long)_cfg.EffectiveMinVideoMB * 1024L * 1024;
		return num > 0 && size > 0 && size < num;
	}

	public bool IsJunkFile(string name)
	{
		return ShareRules.IsJunk(name, _cfg.SkipArchivesResourceCenter);
	}

	public static bool IsShareAboutShow(SearchResult r, string show)
	{
		string text = ShowPureName(show);
		if (text.Length == 0)
		{
			return true;
		}
		if (ResourceSearch.Relevant(r.Title, text))
		{
			return true;
		}
		if (ResourceSearch.MatchStrength(r.Title, text).HasValue)
		{
			return true;
		}
		string text2 = ShareRules.Key(text);
		if (text2.Length < 2)
		{
			return true;
		}
		string text3 = ShareRules.Key(ResourceSearch.NormalizeTitle(r.Title));
		string text4 = ShareRules.CjkOnly(text2);
		string text5 = ShareRules.CjkOnly(r.Title);
		int num = text3.IndexOf(text2, StringComparison.Ordinal);
		if (num < 0)
		{
			return false;
		}
		string text6 = ShareRules.CjkOnly(text3.Substring(0, num));
		string text7 = ShareRules.CjkOnly(text3.Substring(num + text2.Length));
		if (text6.Length <= Math.Max(1, text4.Length / 2) && text7.Length <= text4.Length + 2)
		{
			return true;
		}
		return text5.Length <= text4.Length + 2;
	}

	public static List<string> ShowNameHints(string shareTitle, string show)
	{
		string text = ShareRules.Key(show);
		string[] array = (shareTitle ?? "").Replace("u:", " ").Split('|', '/', '\n', ';', '；', ',', '，', ':', '：', '·', '【', '】', '[', ']', '(', ')', '（', '）');
		string[] source = new string[19]
		{
			"更新", "集数", "内地", "动画", "仙侠", "冒险", "动漫", "剧集", "电影", "热播",
			"推荐", "完结", "国语", "中字", "高清", "蓝光", "全集", "汉语", "系列"
		};
		string[] tagWords = new string[16]
		{
			"内地", "动画", "仙侠", "冒险", "动漫", "剧集", "电影", "热播", "国语", "中字",
			"高清", "4k", "蓝光", "双语", "粤语", "日语"
		};
		List<string> list = new List<string>();
		string[] array2 = array;
		foreach (string text2 in array2)
		{
			string text3 = (text2 ?? "").Trim();
			if (text3.Length == 0)
			{
				continue;
			}
			string[] array3 = text3.Split(' ', 12288, StringSplitOptions.RemoveEmptyEntries);
			if (array3.Length > 1 && array3.All((string w) => tagWords.Contains(w)))
			{
				continue;
			}
			text3 = Regex.Replace(text3, "^(推荐|备选)\\s*", "");
			text3 = Regex.Replace(text3, "\\s*(全\\d+集|更新至\\d+集|\\d+集|第?[一二三四五六七八九十\\d]+季|4K|1080p|高清|合集|全套)\\s*$", "", RegexOptions.IgnoreCase);
			text3 = text3.Trim();
			string text4 = ShareRules.CjkOnly(text3, keepSpace: true);
			if (text4.Length < 2 || text4.Length > 14)
			{
				continue;
			}
			string[] array4 = text4.Split(' ', 12288, StringSplitOptions.RemoveEmptyEntries);
			if (array4.Length > 1)
			{
				string text5 = Regex.Replace(array4[0], "第?[一二三四五六七八九十\\d]+[季部]$", "");
				text3 = text5;
				string text6 = ShareRules.Key(text5);
				if (text6.Length == 0 || text6 == text || text.Contains(text6) || text6.Contains(text))
				{
					continue;
				}
			}
			else
			{
				string text7 = Regex.Replace(text4, "(第?[一二三四五六七八九十\\d]+[季部])|更新.*$", "");
				text3 = ((text7.Length == 0) ? text4 : text7);
			}
			string name = ShareRules.CjkOnly(text3);
			if (name.Length >= 2 && !source.Any((string n) => name.StartsWith(n, StringComparison.Ordinal) || name == n))
			{
				string text8 = ShareRules.Key(name);
				if (text8.Length != 0 && !(text8 == text) && !text.Contains(text8) && !text8.Contains(text))
				{
					list.Add(name);
				}
			}
		}
		return list;
	}

	private static string Shorten(string s, int n)
	{
		return ((s ?? "").Length <= n) ? (s ?? "") : (s.Substring(0, n) + "…");
	}
}
