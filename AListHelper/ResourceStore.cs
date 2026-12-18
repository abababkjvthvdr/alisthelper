using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class ResourceStore
{
	public enum StoreChange
	{
		Watches,
		ManualShares,
		History,
		Quark,
		Keywords,
		Posters,
		All
	}

	private static readonly Lazy<ResourceStore> Lazy = new Lazy<ResourceStore>(() => new ResourceStore(SettingsStore.Current));

	private readonly AppSettings _cfg;

	private readonly object _gate = new object();

	public static ResourceStore Shared => Lazy.Value;

	public bool IsQuarkConnected => !string.IsNullOrEmpty(QuarkCookie);

	public string QuarkCookie
	{
		get
		{
			lock (_gate)
			{
				return _cfg.QuarkCookie ?? "";
			}
		}
	}

	public string QuarkUid
	{
		get
		{
			lock (_gate)
			{
				return _cfg.QuarkUid ?? "";
			}
		}
	}

	public string RootFid => string.IsNullOrEmpty(_cfg.RootFid) ? "0" : _cfg.RootFid;

	public IReadOnlyList<WatchItem> Watches
	{
		get
		{
			lock (_gate)
			{
				return _cfg.Watches.Select((WatchItem w) => w.Copy()).ToList();
			}
		}
	}

	public IReadOnlyList<ManualShare> ManualShares
	{
		get
		{
			lock (_gate)
			{
				return _cfg.ManualShares.Select((ManualShare m) => m.Copy()).ToList();
			}
		}
	}

	public IReadOnlyList<TransferRecord> History
	{
		get
		{
			lock (_gate)
			{
				return _cfg.History.Select((TransferRecord r) => new TransferRecord
				{
					Id = r.Id,
					Title = r.Title,
					Episode = r.Episode,
					Folder = r.Folder,
					Url = r.Url,
					Quality = r.Quality,
					At = r.At,
					Automatic = r.Automatic,
					Poster = r.Poster
				}).ToList();
			}
		}
	}

	public IReadOnlyList<string> RecentKeywords
	{
		get
		{
			lock (_gate)
			{
				return (_cfg.RecentKeywords ?? new List<string>()).ToList();
			}
		}
	}

	public IReadOnlyDictionary<string, string> TmdbKindCache
	{
		get
		{
			lock (_gate)
			{
				return new Dictionary<string, string>(_cfg.TmdbKindCache ?? new Dictionary<string, string>());
			}
		}
	}

	public event Action? Changed;

	public event Action<StoreChange>? ChangedDetail;

	public event Action? QuarkChanged;

	internal ResourceStore(AppSettings cfg)
	{
		_cfg = cfg;
		_cfg.Normalize();
	}

	public WatchItem? WatchById(string? id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return null;
		}
		lock (_gate)
		{
			return _cfg.Watches.FirstOrDefault((WatchItem w) => w.Id == id)?.Copy();
		}
	}

	public WatchItem? WatchByTitle(string? title)
	{
		string t = (title ?? "").Trim();
		if (t.Length == 0)
		{
			return null;
		}
		lock (_gate)
		{
			return _cfg.Watches.FirstOrDefault((WatchItem w) => w.Title == t || w.Keyword == t)?.Copy();
		}
	}

	public ManualShare? ManualShareById(string? id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return null;
		}
		lock (_gate)
		{
			return _cfg.ManualShares.FirstOrDefault((ManualShare m) => m.Id == id)?.Copy();
		}
	}

	public ManualShare? ManualTvShareFor(string? title)
	{
		string t = (title ?? "").Trim();
		lock (_gate)
		{
			return _cfg.ManualShares.FirstOrDefault((ManualShare m) => m.Folder == MediaFolder.Tv && m.Title == t)?.Copy();
		}
	}

	public void SetQuark(string cookie, string uid)
	{
		lock (_gate)
		{
			_cfg.QuarkCookie = cookie ?? "";
			_cfg.QuarkUid = uid ?? "";
		}
		Persist(StoreChange.Quark);
		try
		{
			QuarkChanged?.Invoke();
		}
		catch
		{
		}
	}

	public void ClearQuark()
	{
		lock (_gate)
		{
			_cfg.QuarkCookie = "";
			_cfg.QuarkUid = "";
		}
		Persist(StoreChange.Quark);
		try
		{
			QuarkChanged?.Invoke();
		}
		catch
		{
		}
	}

	public void RememberKeyword(string kw)
	{
		string k = (kw ?? "").Trim();
		if (k.Length == 0)
		{
			return;
		}
		lock (_gate)
		{
			List<string> list = (_cfg.RecentKeywords ?? new List<string>()).Where((string x) => x != k).ToList();
			list.Insert(0, k);
			if (list.Count > 20)
			{
				list = list.Take(20).ToList();
			}
			_cfg.RecentKeywords = list;
		}
		Persist(StoreChange.Keywords);
	}

	public void ForgetKeyword(string kw)
	{
		lock (_gate)
		{
			_cfg.RecentKeywords = (_cfg.RecentKeywords ?? new List<string>()).Where((string x) => x != kw).ToList();
		}
		Persist(StoreChange.Keywords);
	}

	public WatchItem AddWatch(WatchItem w)
	{
		WatchItem result;
		lock (_gate)
		{
			w.Folder = MediaFolder.FromStored(w.Folder).RawValue;
			WatchItem watchItem = _cfg.Watches.FirstOrDefault((WatchItem x) => x.Title == w.Title || (!string.IsNullOrEmpty(w.Keyword) && x.Keyword == w.Keyword));
			if (watchItem != null)
			{
				if (string.IsNullOrEmpty(watchItem.Poster) && !string.IsNullOrEmpty(w.Poster))
				{
					watchItem.Poster = w.Poster;
				}
				if (w.FolderWasLearned)
				{
					watchItem.IsMovie = w.IsMovie;
					watchItem.FolderWasLearned = true;
					watchItem.Folder = w.Folder;
				}
				else if (!watchItem.FolderWasLearned)
				{
					watchItem.Folder = w.Folder;
					watchItem.IsMovie = MediaFolder.FromStored(w.Folder).IsMovie;
				}
				result = watchItem.Copy();
			}
			else
			{
				WatchItem watchItem2 = w;
				if (watchItem2.SeenUrls == null)
				{
					List<string> list = (watchItem2.SeenUrls = new List<string>());
				}
				watchItem2 = w;
				if (watchItem2.DeadUrls == null)
				{
					List<string> list = (watchItem2.DeadUrls = new List<string>());
				}
				_cfg.Watches.Add(w.Copy());
				result = w.Copy();
			}
		}
		Persist(StoreChange.Watches);
		return result;
	}

	public void RemoveWatch(string id)
	{
		bool flag = false;
		lock (_gate)
		{
			flag = _cfg.Watches.RemoveAll((WatchItem w) => w.Id == id) > 0;
		}
		if (flag)
		{
			Persist(StoreChange.Watches);
		}
	}

	public void UpdateWatch(string? id, Action<WatchItem> mutate)
	{
		if (string.IsNullOrEmpty(id))
		{
			return;
		}
		bool flag = false;
		lock (_gate)
		{
			WatchItem watchItem = _cfg.Watches.FirstOrDefault((WatchItem w) => w.Id == id);
			if (watchItem != null)
			{
				WatchItem watchItem2 = watchItem;
				if (watchItem2.SeenUrls == null)
				{
					List<string> list = (watchItem2.SeenUrls = new List<string>());
				}
				watchItem2 = watchItem;
				if (watchItem2.DeadUrls == null)
				{
					List<string> list = (watchItem2.DeadUrls = new List<string>());
				}
				mutate(watchItem);
				watchItem2 = watchItem;
				if (watchItem2.SeenUrls == null)
				{
					List<string> list = (watchItem2.SeenUrls = new List<string>());
				}
				watchItem2 = watchItem;
				if (watchItem2.DeadUrls == null)
				{
					List<string> list = (watchItem2.DeadUrls = new List<string>());
				}
				flag = true;
			}
		}
		if (flag)
		{
			Persist(StoreChange.Watches);
		}
	}

	public void UpdateWatchByName(string title, Action<WatchItem> mutate)
	{
		string text;
		lock (_gate)
		{
			text = _cfg.Watches.FirstOrDefault((WatchItem x) => x.Title == title || x.Keyword == title)?.Id;
		}
		if (text != null)
		{
			UpdateWatch(text, mutate);
		}
	}

	public void UpsertWatch(WatchItem w)
	{
		lock (_gate)
		{
			int num = _cfg.Watches.FindIndex((WatchItem x) => x.Id == w.Id);
			if (num >= 0)
			{
				_cfg.Watches[num] = w.Copy();
			}
			else
			{
				_cfg.Watches.Add(w.Copy());
			}
		}
		Persist(StoreChange.Watches);
	}

	public void ReplaceWatches(IEnumerable<WatchItem> list)
	{
		lock (_gate)
		{
			_cfg.Watches = list.Select((WatchItem w) => w.Copy()).ToList();
		}
		Persist(StoreChange.Watches);
	}

	public (ManualShare? Item, string? Error) AddManualShare(string title, string url, string folder)
	{
		return AddManualShare(title, url, MediaFolder.FromStored(folder));
	}

	public (ManualShare? Item, string? Error) AddManualShare(string title, string url, MediaFolder folder)
	{
		string t = (title ?? "").Trim();
		string u = (url ?? "").Trim();
		if (t.Length == 0)
		{
			return (Item: null, Error: "先填写你要用的作品名");
		}
		if (!QuarkClient.ParseShareUrl(u).HasValue)
		{
			string text = ((u.Length <= 60) ? u : (u.Substring(0, 60) + "…"));
			Log.Warn("没认出夸克分享链接，收到的原文：" + text);
			return (Item: null, Error: "没认出夸克分享链接。收到的内容：「" + text + "」\n正确格式：https://pan.quark.cn/s/xxxxxx（从夸克 App 复制整段文字粘进来也可以）");
		}
		u = QuarkClient.PreserveShareUrl(u);
		ManualShare manualShare2;
		lock (_gate)
		{
			string newId = QuarkClient.ParseShareUrl(u)?.PwdId ?? u;
			ManualShare manualShare = _cfg.ManualShares.FirstOrDefault((ManualShare m) => MediaFolder.FromStored(m.FolderRaw) == folder && (QuarkClient.ParseShareUrl(m.Url)?.PwdId ?? m.Url) == newId);
			if (manualShare != null)
			{
				return (Item: null, Error: $"这个链接已经在{folder.RawValue}链接列表里（{manualShare.Title}）");
			}
			manualShare2 = new ManualShare
			{
				Title = t,
				Url = u,
				FolderRaw = folder.RawValue,
				CreatedAt = DateTime.Now
			};
			_cfg.ManualShares.Insert(0, manualShare2.Copy());
		}
		bool isMovie = folder.IsMovie;
		bool createdByLink = false;
		WatchItem watchItem2;
		lock (_gate)
		{
			WatchItem watchItem = _cfg.Watches.FirstOrDefault((WatchItem w) => w.Title == t || w.Keyword == t)?.Copy();
			createdByLink = watchItem == null;
			watchItem2 = watchItem ?? AddWatch(new WatchItem
			{
				Title = t,
				Keyword = t,
				Folder = folder.RawValue,
				SeenUrls = new List<string>(),
				Enabled = true,
				IsMovie = isMovie,
				FolderWasLearned = true
			});
		}
		UpdateWatch(watchItem2.Id, (WatchItem w) =>
		{
			w.Title = t;
			w.Keyword = t;
			w.Folder = folder.RawValue;
			w.IsMovie = isMovie;
			w.FolderWasLearned = true;
			w.Enabled = true;
			if (createdByLink)
			{
				w.ManualLinkOwned = true;
			}
			if (!w.SeenUrls.Contains(u))
			{
				w.SeenUrls.Add(u);
			}
		});
		Persist(StoreChange.ManualShares);
		return (Item: manualShare2.Copy(), Error: null);
	}

	public string? UpdateManualShareInfo(string id, string title, string url)
	{
		string newTitle = (title ?? "").Trim();
		string newUrl = (url ?? "").Trim();
		if (newTitle.Length == 0)
		{
			return "作品名不能为空";
		}
		if (!QuarkClient.ParseShareUrl(newUrl).HasValue)
		{
			string text = ((newUrl.Length <= 60) ? newUrl : (newUrl.Substring(0, 60) + "…"));
			Log.Warn("没认出夸克分享链接（编辑时），收到的原文：" + text);
			return "没认出夸克分享链接。收到的内容：「" + text + "」\n正确格式：https://pan.quark.cn/s/xxxxxx（整段分享文字粘进来也可以）";
		}
		ManualShare old;
		lock (_gate)
		{
			ManualShare manualShare = _cfg.ManualShares.FirstOrDefault((ManualShare m) => m.Id == id);
			if (manualShare == null)
			{
				return "链接已不存在";
			}
			old = manualShare.Copy();
			manualShare.Title = newTitle;
			manualShare.Url = newUrl;
		}
		if (old.Folder == MediaFolder.Tv)
		{
			WatchItem watchItem;
			lock (_gate)
			{
				watchItem = _cfg.Watches.FirstOrDefault((WatchItem w) => w.Title == old.Title || w.Keyword == old.Title)?.Copy();
			}
			if (watchItem == null)
			{
				watchItem = AddWatch(new WatchItem
				{
					Title = newTitle,
					Keyword = newTitle,
					Folder = MediaFolder.Tv.RawValue,
					Enabled = true
				});
			}
			UpdateWatch(watchItem.Id, (WatchItem w) =>
			{
				w.Title = newTitle;
				w.Keyword = newTitle;
				w.SeenUrls.RemoveAll((string x) => x == old.Url);
				if (!w.SeenUrls.Contains(newUrl))
				{
					w.SeenUrls.Add(newUrl);
				}
				w.IsMovie = false;
				w.Folder = MediaFolder.Tv.RawValue;
				w.FolderWasLearned = true;
			});
		}
		Persist(StoreChange.ManualShares);
		return null;
	}

	public void UpdateManualShare(string id, DateTime? lastImportedAt = null, string? error = null)
	{
		bool flag = false;
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			if (lastImportedAt.HasValue)
			{
				_cfg.ManualShares[num].LastImportedAt = lastImportedAt;
			}
			_cfg.ManualShares[num].LastError = error ?? "";
			flag = true;
		}
		if (flag)
		{
			Persist(StoreChange.ManualShares);
		}
	}

	public void MarkManualImport(string id, DateTime? at, string? err)
	{
		UpdateManualShare(id, at, err);
	}

	public void SetManualWatched(string id, int? from, int? to, bool enabled, int? season = null)
	{
		string title;
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			_cfg.ManualShares[num].WatchedFrom = from;
			_cfg.ManualShares[num].WatchedTo = to;
			_cfg.ManualShares[num].WatchedEnabled = enabled;
			_cfg.ManualShares[num].WatchedSeason = season;
			if (season.HasValue)
			{
				_cfg.ManualShares[num].WatchedPartsText = "";
			}
			title = _cfg.ManualShares[num].Title;
		}
		UpdateWatchByName(title, (WatchItem w) =>
		{
			w.WatchedFrom = from;
			w.WatchedTo = to;
			w.WatchedEnabled = enabled;
			w.WatchedSeason = season;
		});
		Persist(StoreChange.ManualShares);
	}

	public void SetManualWatchedEnabled(string id, bool enabled)
	{
		string title;
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			_cfg.ManualShares[num].WatchedEnabled = enabled;
			title = _cfg.ManualShares[num].Title;
		}
		SyncWatchedToWatch(title, (WatchItem w) =>
		{
			w.WatchedEnabled = enabled;
		});
		Persist(StoreChange.ManualShares);
	}

	public void SetManualWatchedSeason(string id, int? season)
	{
		string title;
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			_cfg.ManualShares[num].WatchedSeason = season;
			title = _cfg.ManualShares[num].Title;
		}
		SyncWatchedToWatch(title, (WatchItem w) =>
		{
			w.WatchedSeason = season;
		});
		Persist(StoreChange.ManualShares);
	}

	public void SetManualWatchedFrom(string id, int? from)
	{
		string title;
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			_cfg.ManualShares[num].WatchedFrom = from;
			title = _cfg.ManualShares[num].Title;
		}
		SyncWatchedToWatch(title, (WatchItem w) =>
		{
			w.WatchedFrom = from;
		});
		Persist(StoreChange.ManualShares);
	}

	public void SetManualWatchedTo(string id, int? to)
	{
		string title;
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			_cfg.ManualShares[num].WatchedTo = to;
			title = _cfg.ManualShares[num].Title;
		}
		SyncWatchedToWatch(title, (WatchItem w) =>
		{
			w.WatchedTo = to;
		});
		Persist(StoreChange.ManualShares);
	}

	private void SyncWatchedToWatch(string title, Action<WatchItem> mutate)
	{
		UpdateWatchByName(title, (WatchItem w) =>
		{
			mutate(w);
			ManualShare manualShare = _cfg.ManualShares.FirstOrDefault((ManualShare x) => x.Title == title);
			if (manualShare != null)
			{
				w.WatchedFrom = manualShare.WatchedFrom;
				w.WatchedTo = manualShare.WatchedTo;
				w.WatchedEnabled = manualShare.WatchedEnabled;
				w.WatchedSeason = manualShare.WatchedSeason;
				w.WatchedPartsText = manualShare.WatchedPartsText;
			}
		});
	}

	public void SetManualWatchedParts(string id, string? text, bool enabled)
	{
		string title;
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			_cfg.ManualShares[num].WatchedPartsText = text ?? "";
			_cfg.ManualShares[num].WatchedEnabled = enabled;
			title = _cfg.ManualShares[num].Title;
		}
		UpdateWatchByName(title, (WatchItem w) =>
		{
			w.WatchedPartsText = text ?? "";
			w.WatchedEnabled = enabled;
		});
		Persist(StoreChange.ManualShares);
	}

	public void RemoveManualShare(string id)
	{
		ManualShare item;
		lock (_gate)
		{
			item = _cfg.ManualShares.FirstOrDefault((ManualShare m) => m.Id == id)?.Copy();
			if (item == null)
			{
				return;
			}
			_cfg.ManualShares.RemoveAll((ManualShare m) => m.Id == id);
		}
		bool flag = _cfg.ManualShares.Any((ManualShare m) => m.Title == item.Title);
		WatchItem watchItem;
		lock (_gate)
		{
			watchItem = _cfg.Watches.FirstOrDefault((WatchItem w) => w.Title == item.Title || w.Keyword == item.Title)?.Copy();
		}
		if (watchItem != null)
		{
			if (flag)
			{
				UpdateWatch(watchItem.Id, (WatchItem w) =>
				{
					w.SeenUrls.RemoveAll((string u) => u == item.Url);
				});
			}
			else if (watchItem.ManualLinkOwned)
			{
				RemoveWatch(watchItem.Id);
			}
			else
			{
				UpdateWatch(watchItem.Id, (WatchItem w) =>
				{
					w.SeenUrls.RemoveAll((string u) => u == item.Url);
				});
			}
		}
		Persist(StoreChange.ManualShares);
	}

	public void SetManualSaveMode(string id, EpisodePick? pick)
	{
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			_cfg.ManualShares[num].SaveMode = ((pick == null) ? "all" : pick.ModeName);
			_cfg.ManualShares[num].SaveText = pick?.Text ?? "";
		}
		Persist(StoreChange.ManualShares);
	}

	public void SetManualPoster(string id, string poster)
	{
		if (string.IsNullOrEmpty(poster))
		{
			return;
		}
		string title;
		lock (_gate)
		{
			int num = _cfg.ManualShares.FindIndex((ManualShare m) => m.Id == id);
			if (num < 0)
			{
				return;
			}
			_cfg.ManualShares[num].Poster = poster;
			title = _cfg.ManualShares[num].Title;
		}
		UpdateWatchByName(title, (WatchItem w) =>
		{
			w.Poster = poster;
		});
		Persist(StoreChange.Posters);
	}

	public async Task<bool> RefreshManualPosterAsync(string id, CancellationToken ct = default(CancellationToken))
	{
		ManualShare share;
		lock (_gate)
		{
			share = _cfg.ManualShares.FirstOrDefault((ManualShare m) => m.Id == id)?.Copy();
		}
		if (share == null)
		{
			return false;
		}
		string kind = (share.Folder.IsMovie ? "movie" : "tv");
		List<string> candidates = (from s in new string[3]
			{
				share.Title,
				TransferService.ShowPureName(share.Title),
				NamingRules.CleanShow(NamingRules.CleanMovieName(share.Title))
			}
			select (s ?? "").Trim() into s
			where s.Length > 0
			select s).Distinct().ToList();
		foreach (string name in candidates)
		{
			ct.ThrowIfCancellationRequested();
			TmdbItem hit = await ResourceCenterHelpers.MatchTmdbAsync(name, kind, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (hit != null && !string.IsNullOrEmpty(hit.Poster))
			{
				SetManualPoster(id, hit.Poster);
				return true;
			}
			TmdbItem first = (await TmdbClient.Shared.SearchAsync(name, null, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((TmdbItem x) => !string.IsNullOrEmpty(x.Poster));
			if (first != null)
			{
				SetManualPoster(id, first.Poster);
				return true;
			}
		}
		return false;
	}

	public async Task<int> BackfillManualPostersAsync(IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return await BackfillManualPostersCoreAsync(progress, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task<int> BackfillManualPostersAsync(MediaFolder folder, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		List<ManualShare> missing = ManualShares.Where((ManualShare m) => m.Folder == folder && string.IsNullOrEmpty(m.Poster)).ToList();
		int n = 0;
		SemaphoreSlim gate = new SemaphoreSlim(4);
		try
		{
			List<Task> tasks = ((IEnumerable<ManualShare>)missing).Select((Func<ManualShare, Task>)(async (ManualShare m) =>
			{
				await gate.WaitAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
				try
				{
					using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
					timeout.CancelAfter(TimeSpan.FromSeconds(20L));
					if (await RefreshManualPosterAsync(m.Id, timeout.Token).ConfigureAwait(continueOnCapturedContext: false))
					{
						Interlocked.Increment(ref n);
					}
				}
				catch (OperationCanceledException)
				{
				}
				catch (Exception ex2)
				{
					Exception ex3 = ex2;
					Log.Warn("取海报失败（" + m.Title + "）：" + ex3.Message);
				}
				finally
				{
					gate.Release();
				}
			})).ToList();
			await Task.WhenAll(tasks).ConfigureAwait(continueOnCapturedContext: false);
			return n;
		}
		finally
		{
			if (gate != null)
			{
				((IDisposable)gate).Dispose();
			}
		}
	}

	private async Task<int> BackfillManualPostersCoreAsync(IProgress<string>? progress, CancellationToken ct)
	{
		List<ManualShare> missing = ManualShares.Where((ManualShare manualShare) => string.IsNullOrEmpty(manualShare.Poster)).ToList();
		int n = 0;
		foreach (ManualShare m in missing)
		{
			ct.ThrowIfCancellationRequested();
			progress?.Report("取海报：" + m.Title);
			if (await RefreshManualPosterAsync(m.Id, ct).ConfigureAwait(continueOnCapturedContext: false))
			{
				n++;
			}
		}
		return n;
	}

	public void LearnMediaKind(string title, bool isMovie)
	{
		string t = (title ?? "").Trim();
		if (t.Length == 0)
		{
			return;
		}
		RememberKind(t, isMovie);
		string baseName = NamingRules.CleanShow(t);
		WatchItem watchItem;
		lock (_gate)
		{
			watchItem = _cfg.Watches.FirstOrDefault((WatchItem w) => w.Title == t || w.Keyword == t || w.Title == baseName || w.Keyword == baseName)?.Copy();
		}
		if (watchItem != null)
		{
			UpdateWatch(watchItem.Id, (WatchItem w) =>
			{
				w.IsMovie = isMovie;
				w.FolderWasLearned = true;
				w.Folder = (isMovie ? MediaFolder.Movie : MediaFolder.Tv).RawValue;
			});
		}
	}

	public void RememberKind(string title, bool isMovie)
	{
		string text = (title ?? "").Trim();
		if (text.Length == 0)
		{
			return;
		}
		lock (_gate)
		{
			AppSettings cfg = _cfg;
			if (cfg.TmdbKindCache == null)
			{
				Dictionary<string, string> dictionary = (cfg.TmdbKindCache = new Dictionary<string, string>());
			}
			_cfg.TmdbKindCache[text] = (isMovie ? "movie" : "tv");
		}
		Persist(StoreChange.All);
	}

	public static void RememberTitleRename(string oldName, string newName)
	{
		if (!(oldName == newName) && !string.IsNullOrEmpty(oldName) && !string.IsNullOrEmpty(newName))
		{
			AppSettings settings = AppServices.Settings;
			AppSettings appSettings = settings;
			if (appSettings.TitleRename == null)
			{
				Dictionary<string, string> dictionary = (appSettings.TitleRename = new Dictionary<string, string>());
			}
			settings.TitleRename[oldName] = newName;
			PersistNow(StoreChange.All);
		}
	}

	public void AdoptRenamedTitles()
	{
		Dictionary<string, string> dictionary;
		lock (_gate)
		{
			dictionary = new Dictionary<string, string>(_cfg.TitleRename ?? new Dictionary<string, string>());
		}
		if (dictionary.Count == 0)
		{
			return;
		}
		foreach (KeyValuePair<string, string> item in dictionary)
		{
			var (text3, newName) = item;
			if (!(text3 == newName))
			{
				UpdateWatchByName(text3, (WatchItem w) =>
				{
					w.Title = newName;
					w.Keyword = newName;
				});
			}
		}
		lock (_gate)
		{
			AppSettings cfg = _cfg;
			(cfg.TitleRename ?? (cfg.TitleRename = new Dictionary<string, string>())).Clear();
		}
		Persist(StoreChange.Watches);
	}

	public List<string> AlternateNames(string title)
	{
		string t = (title ?? "").Trim();
		string bare = ResourceCenterHelpers.NormalizeForKind(t);
		List<string> list = new List<string>();
		lock (_gate)
		{
			foreach (WatchItem item in _cfg.Watches.Where((WatchItem w) => w.Title == t || w.Keyword == t || ResourceCenterHelpers.NormalizeForKind(w.Title) == bare))
			{
				list.Add(item.Title);
				if (item.Title != t)
				{
					list.Add(t);
				}
			}
			foreach (string key in (_cfg.TmdbKindCache ?? new Dictionary<string, string>()).Keys)
			{
				if (ResourceCenterHelpers.NormalizeForKind(key) == bare)
				{
					list.Add(key);
				}
			}
		}
		return list.Distinct().ToList();
	}

	public static void RememberShareUrl(string url, string title)
	{
		if (!string.IsNullOrEmpty(url) && !string.IsNullOrEmpty(title))
		{
			AppSettings settings = AppServices.Settings;
			AppSettings appSettings = settings;
			if (appSettings.LastShareUrl == null)
			{
				Dictionary<string, string> dictionary = (appSettings.LastShareUrl = new Dictionary<string, string>());
			}
			settings.LastShareUrl[title] = url;
			PersistNow(StoreChange.All);
		}
	}

	public static string? LastShareUrl(string title)
	{
		AppSettings settings = AppServices.Settings;
		string value;
		return (settings.LastShareUrl != null && settings.LastShareUrl.TryGetValue(title, out value)) ? value : null;
	}

	public void RecordTransfer(TransferRecord record, string? watchId = null)
	{
		lock (_gate)
		{
			_cfg.History.Insert(0, record);
			if (_cfg.History.Count > 500)
			{
				_cfg.History.RemoveRange(500, _cfg.History.Count - 500);
			}
			if (!string.IsNullOrEmpty(watchId))
			{
				WatchItem watchItem = _cfg.Watches.FirstOrDefault((WatchItem x) => x.Id == watchId);
				if (watchItem != null)
				{
					int num = (int.TryParse(record.Episode, out var result) ? result : 0);
					if (num > (int.TryParse(watchItem.LastEpisode, out var result2) ? result2 : 0))
					{
						watchItem.LastEpisode = record.Episode;
					}
					if (watchItem.MaxSeen < num)
					{
						watchItem.MaxSeen = num;
					}
					if (!string.IsNullOrEmpty(record.Url) && !watchItem.SeenUrls.Contains(record.Url))
					{
						watchItem.SeenUrls.Add(record.Url);
						if (watchItem.SeenUrls.Count > 60)
						{
							watchItem.SeenUrls = watchItem.SeenUrls.Skip(watchItem.SeenUrls.Count - 60).ToList();
						}
					}
					watchItem.CheckedAt = DateTime.Now;
					watchItem.LastError = "";
				}
			}
		}
		Persist(StoreChange.History);
	}

	public void ClearHistory()
	{
		lock (_gate)
		{
			_cfg.History.Clear();
		}
		Persist(StoreChange.History);
	}

	public WatchItem? AddWatchFor(string title, MediaFolder folder, string? sourceUrl)
	{
		string text = (title ?? "").Trim();
		if (text.Length == 0)
		{
			return null;
		}
		WatchItem watchItem = WatchByTitle(text);
		if (watchItem != null)
		{
			if (!string.IsNullOrEmpty(sourceUrl))
			{
				UpdateWatch(watchItem.Id, (WatchItem watchItem2) =>
				{
					if (!watchItem2.SeenUrls.Contains(sourceUrl))
					{
						watchItem2.SeenUrls.Add(sourceUrl);
					}
				});
			}
			return WatchById(watchItem.Id);
		}
		bool flag = folder.IsMovie;
		string text2 = (TmdbKindCache.TryGetValue(text, out string value) ? value : null);
		bool folderWasLearned = text2 != null;
		if (text2 != null)
		{
			flag = text2 == "movie";
		}
		else if (ResourceCenterHelpers.LooksLikeMovieName(text) && !ResourceCenterHelpers.LooksLikeSeriesName(text))
		{
			flag = true;
		}
		WatchItem w = new WatchItem
		{
			Title = text,
			Keyword = text,
			Folder = (flag ? MediaFolder.Movie : folder).RawValue,
			IsMovie = flag,
			FolderWasLearned = folderWasLearned,
			Enabled = true,
			SeenUrls = (string.IsNullOrEmpty(sourceUrl) ? new List<string>() : new List<string> { sourceUrl })
		};
		return AddWatch(w);
	}

	public async Task<bool> RefreshPosterForTitleAsync(string title, CancellationToken ct = default(CancellationToken))
	{
		string t = (title ?? "").Trim();
		if (t.Length == 0)
		{
			return false;
		}
		string kind = (WatchByTitle(t)?.MediaFolder ?? MediaFolder.FromStored((TmdbKindCache.TryGetValue(t, out string k) && k == "movie") ? "电影" : "剧集")).TmdbKind;
		foreach (string name in (from x in new string[3]
			{
				t,
				TransferService.ShowPureName(t),
				NamingRules.CleanShow(NamingRules.CleanMovieName(t))
			}
			select (x ?? "").Trim() into x
			where x.Length > 0
			select x).Distinct())
		{
			ct.ThrowIfCancellationRequested();
			TmdbItem hit = await ResourceCenterHelpers.MatchTmdbAsync(name, kind, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (hit != null && !string.IsNullOrEmpty(hit.Poster))
			{
				SetPoster(t, hit.Poster);
				return true;
			}
			TmdbItem first = (await TmdbClient.Shared.SearchAsync(name, null, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((TmdbItem x) => !string.IsNullOrEmpty(x.Poster));
			if (first != null)
			{
				SetPoster(t, first.Poster);
				return true;
			}
			PlatformRank.Lookup hit2 = (await PlatformRank.LookupAsync(name, 1, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((PlatformRank.Lookup l) => !string.IsNullOrEmpty(l.Cover));
			if (hit2 != null)
			{
				SetPoster(t, hit2.Cover);
				return true;
			}
		}
		return false;
	}

	private void SetPoster(string title, string poster)
	{
		UpdateWatchByName(title, (WatchItem w) =>
		{
			w.Poster = poster;
		});
		lock (_gate)
		{
			foreach (ManualShare item in _cfg.ManualShares.Where((ManualShare m) => m.Title == title))
			{
				item.Poster = poster;
			}
		}
		Persist(StoreChange.Posters);
	}

	public async Task BackfillAsync(CancellationToken ct = default(CancellationToken))
	{
		BackfillManualWatches();
		try
		{
			await BackfillManualPostersAsync(null, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Log.Warn("补海报失败：" + ex3.Message);
		}
	}

	public void BackfillManualWatches()
	{
		List<ManualShare> list;
		lock (_gate)
		{
			list = _cfg.ManualShares.Select((ManualShare m) => m.Copy()).ToList();
		}
		bool flag = false;
		foreach (ManualShare share in list)
		{
			bool isMovie = share.Folder.IsMovie;
			WatchItem watchItem;
			lock (_gate)
			{
				watchItem = _cfg.Watches.FirstOrDefault((WatchItem w) => w.Title == share.Title || w.Keyword == share.Title)?.Copy();
			}
			if (watchItem != null)
			{
				UpdateWatch(watchItem.Id, (WatchItem w) =>
				{
					w.IsMovie = isMovie;
					w.Folder = share.Folder.RawValue;
					w.FolderWasLearned = true;
					w.Enabled = true;
					if (!w.SeenUrls.Contains(share.Url))
					{
						w.SeenUrls.Add(share.Url);
					}
				});
				flag = true;
			}
			else
			{
				AddWatch(new WatchItem
				{
					Title = share.Title,
					Keyword = share.Title,
					Folder = share.Folder.RawValue,
					SeenUrls = new List<string> { share.Url },
					Enabled = true,
					IsMovie = isMovie,
					FolderWasLearned = true
				});
				flag = true;
			}
		}
		if (flag)
		{
			Persist(StoreChange.Watches);
		}
	}

	public void NormalizeLoaded()
	{
		lock (_gate)
		{
			foreach (WatchItem watch in _cfg.Watches)
			{
				watch.Folder = MediaFolder.FromStored(watch.Folder).RawValue;
				WatchItem watchItem = watch;
				if (watchItem.SeenUrls == null)
				{
					List<string> list = (watchItem.SeenUrls = new List<string>());
				}
				watchItem = watch;
				if (watchItem.DeadUrls == null)
				{
					List<string> list = (watchItem.DeadUrls = new List<string>());
				}
				if (watch.SeenUrls.Count > 60)
				{
					watch.SeenUrls = watch.SeenUrls.Skip(watch.SeenUrls.Count - 60).ToList();
				}
			}
			foreach (ManualShare manualShare in _cfg.ManualShares)
			{
				manualShare.FolderRaw = MediaFolder.FromStored(manualShare.FolderRaw).RawValue;
			}
			if (_cfg.History.Count > 500)
			{
				_cfg.History.RemoveRange(500, _cfg.History.Count - 500);
			}
		}
		BackfillManualWatches();
	}

	private void Persist(StoreChange change)
	{
		_cfg.Dirty = true;
		try
		{
			Changed?.Invoke();
		}
		catch (Exception ex)
		{
			Log.Warn("状态变更回调异常：" + ex.Message);
		}
		try
		{
			ChangedDetail?.Invoke(change);
		}
		catch (Exception ex2)
		{
			Log.Warn("状态变更回调异常：" + ex2.Message);
		}
	}

	private static void PersistNow(StoreChange change)
	{
		AppSettings settings = AppServices.Settings;
		settings.Dirty = true;
		try
		{
			SettingsStore.Save();
		}
		catch
		{
		}
		try
		{
			Shared.Changed?.Invoke();
		}
		catch
		{
		}
		try
		{
			Shared.ChangedDetail?.Invoke(change);
		}
		catch
		{
		}
	}

	public void SaveNow()
	{
		try
		{
			SettingsStore.Save();
		}
		catch (Exception ex)
		{
			Log.Warn("保存资源中心失败：" + ex.Message);
		}
	}
}
