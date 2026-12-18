using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class WatchScheduler
{
	private sealed class PatrolOutcome
	{
		public string Summary { get; set; } = "";

		public string Detail { get; set; } = "";
	}

	private enum CheckState
	{
		Added,
		NoChange,
		Failed,
		Skipped
	}

	private sealed class CheckOutcome
	{
		public CheckState State { get; }

		public string Line { get; }

		public List<int> Added { get; set; } = new List<int>();

		public List<int> All { get; set; } = new List<int>();

		public long Bytes { get; set; }

		public string OrganizedAs { get; set; } = "";

		public bool Renamed { get; set; }

		public CheckOutcome(CheckState state, string line = "")
		{
			State = state;
			Line = line;
		}
	}

	private sealed class Audit
	{
		public List<int> Episodes { get; set; } = new List<int>();

		public int MaxEpisode { get; set; }

		public List<string> Names { get; set; } = new List<string>();

		public List<(int Season, int Ep)> Keys { get; set; } = new List<(int, int)>();
	}

	private readonly AppSettings _cfg;

	private readonly ResourceStore _store;

	private readonly TransferService _transfer;

	private readonly object _gate = new object();

	private CancellationTokenSource? _timerCts;

	private bool _busy;

	private bool _started;

	private DateTime? _lastRunAt;

	private DateTime? _nextRename;

	public bool IsRunning => _busy;

	public string? LastRunText
	{
		get
		{
			DateTime? lastPatrolAt = _cfg.LastPatrolAt;
			return (!lastPatrolAt.HasValue) ? null : ("上次巡检 " + lastPatrolAt.GetValueOrDefault().ToString("MM-dd HH:mm"));
		}
	}

	public string NextRunText
	{
		get
		{
			if (!_cfg.PatrolEnabled)
			{
				return "定时巡检已关闭";
			}
			DateTime? dateTime = NextFireDate(DateTime.Now);
			return (!dateTime.HasValue) ? "没有设置时间点" : ("下次巡检 " + dateTime.Value.ToString("MM-dd HH:mm"));
		}
	}

	public event Action<PatrolResult>? Completed;

	public WatchScheduler(AppSettings cfg, ResourceStore store, TransferService transfer)
	{
		_cfg = cfg;
		_store = store;
		_transfer = transfer;
	}

	public DateTime? NextFireDate(DateTime now)
	{
		List<(int, int)> list = ParseTimes(_cfg.PatrolTimes);
		if (list.Count == 0)
		{
			return null;
		}
		for (int i = 0; i <= 2; i++)
		{
			DateTime dateTime = now.Date.AddDays(i);
			DateTime? dateTime2 = null;
			foreach (var item3 in list)
			{
				int item = item3.Item1;
				int item2 = item3.Item2;
				DateTime dateTime3 = dateTime.AddHours(item).AddMinutes(item2);
				if (dateTime3 <= now)
				{
					continue;
				}
				if (dateTime2.HasValue)
				{
					DateTime value = dateTime3;
					DateTime? dateTime4 = dateTime2;
					if (!(value < dateTime4))
					{
						continue;
					}
				}
				dateTime2 = dateTime3;
			}
			if (dateTime2.HasValue)
			{
				return dateTime2;
			}
		}
		return null;
	}

	public static List<(int Hour, int Minute)> ParseTimes(IEnumerable<string>? texts)
	{
		List<(int, int)> list = new List<(int, int)>();
		foreach (string item in texts ?? Enumerable.Empty<string>())
		{
			string[] array = (item ?? "").Split(':');
			if (array.Length == 2 && int.TryParse(array[0], out var result) && int.TryParse(array[1], out var result2) && result >= 0 && result <= 23 && result2 >= 0 && result2 <= 59)
			{
				list.Add((result, result2));
			}
		}
		return list.OrderBy(((int, int) x) => x.Item1 * 60 + x.Item2).ToList();
	}

	public void Start()
	{
		_started = true;
		Schedule();
		DateTime? lastPatrolAt = _cfg.LastPatrolAt;
		if (!_cfg.PatrolEnabled || !_cfg.PatrolRunOnStartup || !lastPatrolAt.HasValue)
		{
			return;
		}
		DateTime? dateTime = NextFireDate(lastPatrolAt.Value);
		if (dateTime.HasValue)
		{
			DateTime valueOrDefault = dateTime.GetValueOrDefault();
			if (valueOrDefault <= DateTime.Now)
			{
				RunDelayedAsync(TimeSpan.FromSeconds(90L));
			}
		}
	}

	public void Stop()
	{
		_started = false;
		lock (_gate)
		{
			_timerCts?.Cancel();
			_timerCts = null;
		}
	}

	public void Restart()
	{
		Stop();
		_started = true;
		Schedule();
	}

	private void Schedule()
	{
		CancellationToken token;
		lock (_gate)
		{
			_timerCts?.Cancel();
			_timerCts?.Dispose();
			_timerCts = new CancellationTokenSource();
			token = _timerCts.Token;
		}
		if (!_cfg.PatrolEnabled || !_started)
		{
			return;
		}
		DateTime? value = NextFireDate(DateTime.Now);
		if (value.HasValue)
		{
			TimeSpan timeSpan = value.Value - DateTime.Now;
			if (timeSpan < TimeSpan.FromSeconds(5L))
			{
				timeSpan = TimeSpan.FromSeconds(5L);
			}
			Log.Write($"下次巡检：{value:yyyy-MM-dd HH:mm}（{_cfg.PatrolTimes?.Length ?? 0} 个时间点）");
			RunDelayedAsync(timeSpan, token);
			ScheduleRename(token);
		}
	}

	public static (string Root, string Time, bool MovieMode, DateTime Slot)? PickMissedSlot(IEnumerable<(string Root, string Time, bool MovieMode)> slots, DateTime now, Func<string, bool> hasDone)
	{
		if (slots == null || hasDone == null)
		{
			return null;
		}
		(string, string, bool, DateTime)? result = null;
		foreach (var slot in slots)
		{
			if (!string.IsNullOrWhiteSpace(slot.Root) && TimeText.TryParse(slot.Time, out var value))
			{
				DateTime dateTime = now.Date.AddHours(value.Hours).AddMinutes(value.Minutes);
				if (!(dateTime >= now) && !hasDone(slot.Root + "|" + slot.Time) && (!result.HasValue || dateTime > result.Value.Item4))
				{
					result = (slot.Root, slot.Time, slot.MovieMode, dateTime);
				}
			}
		}
		return result;
	}

	private void ScheduleRename(CancellationToken token)
	{
		try
		{
			List<TimedRenameJob> list = (from j in _cfg.EffectiveRenameJobs()
				where !string.IsNullOrWhiteSpace(j.Root)
				where TimeText.TryParse(j.Time, out var _)
				select j).ToList();
			if (list.Count == 0)
			{
				return;
			}
			DateTime now = DateTime.Now;
			var list2 = (from j in list
				select new
				{
					Job = j,
					Slot = (TimeText.TryParse(j.Time, out var value2) ? now.Date.AddHours(value2.Hours).AddMinutes(value2.Minutes) : DateTime.MinValue)
				} into x
				where x.Slot != DateTime.MinValue && x.Slot < now
				where !_cfg.RenameDoneToday(x.Job.Root + "|" + x.Job.Time)
				orderby x.Slot
				select x).ToList();
			if (list2.Count > 0)
			{
				var m = list2.Last();
				Log.Write($"【补跑】错过的时间点 {m.Slot:HH:mm}（{m.Job.Root}），现在补一次改名");
				Task.Run(() =>
				{
					try
					{
						AppServices.Rename.RunTimedAsync(m.Job.Root, m.Job.MovieMode, null, default, m.Job.Time).GetAwaiter().GetResult();
					}
					catch (Exception ex2)
					{
						Log.Warn("补跑定时改名失败：" + ex2.Message);
					}
					Schedule();
				}, token);
				return;
			}
			DateTime dateTime = DateTime.MaxValue;
			foreach (TimedRenameJob item in list)
			{
				if (TimeText.TryParse(item.Time, out var value))
				{
					DateTime dateTime2 = now.Date.AddHours(value.Hours).AddMinutes(value.Minutes);
					if (dateTime2 <= now)
					{
						dateTime2 = dateTime2.AddDays(1.0);
					}
					if (dateTime2 < dateTime)
					{
						dateTime = dateTime2;
					}
				}
			}
			if (dateTime == DateTime.MaxValue)
			{
				return;
			}
			_nextRename = dateTime;
			TimeSpan timeSpan = dateTime - now;
			if (timeSpan < TimeSpan.FromSeconds(5L))
			{
				timeSpan = TimeSpan.FromSeconds(5L);
			}
			int slotHour = dateTime.Hour;
			int slotMinute = dateTime.Minute;
			Log.Write($"下次定时改名：{dateTime:yyyy-MM-dd HH:mm}（{list.Count} 个目录）");
			Task.Delay(timeSpan, token).ContinueWith((Task t) =>
			{
				if (!t.IsCanceled)
				{
					try
					{
						foreach (TimedRenameJob item2 in _cfg.EffectiveRenameJobs())
						{
							if (TimeText.TryParse(item2.Time, out var value2) && value2.Hours == slotHour && value2.Minutes == slotMinute)
							{
								string root = item2.Root + "|" + item2.Time;
								if (!_cfg.RenameDoneToday(root))
								{
									Log.Write($"定时改名开始：{item2.Root}（{(item2.MovieMode ? "电影" : "剧集")}模式，{item2.Time}）");
									AppServices.Rename.RunTimedAsync(item2.Root, item2.MovieMode, null, default, item2.Time).GetAwaiter().GetResult();
								}
							}
						}
					}
					catch (Exception ex2)
					{
						Log.Warn("定时改名失败：" + ex2.Message);
					}
					Schedule();
				}
			}, TaskScheduler.Default);
		}
		catch (Exception ex)
		{
			Log.Warn("排定时改名失败：" + ex.Message);
		}
	}

	private async Task RunDelayedAsync(TimeSpan delay, CancellationToken? token = null)
	{
		try
		{
			await Task.Delay(delay, token ?? CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		try
		{
			await RunPatrolAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex2)
		{
			Log.Error("定时巡检失败：" + ex2);
		}
		finally
		{
			Schedule();
		}
	}

	public async Task<PatrolResult> RunPatrolAsync(IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return ToResult(await RunPatrolCoreAsync(progress, null, ct).ConfigureAwait(continueOnCapturedContext: false));
	}

	public async Task<PatrolResult> RunPatrolAsyncWithEvents(IProgress<PatrolEvent> progress, CancellationToken ct = default(CancellationToken))
	{
		return ToResult(await RunPatrolCoreAsync(null, progress, ct).ConfigureAwait(continueOnCapturedContext: false));
	}

	private static PatrolResult ToResult(PatrolOutcome o)
	{
		return new PatrolResult
		{
			Summary = o.Summary,
			Detail = o.Detail
		};
	}

	private void Report(IProgress<string>? p, IProgress<PatrolEvent>? e, string text, string title = "", int done = 0, int total = 0, bool error = false)
	{
		p?.Report(text);
		e?.Report(new PatrolEvent
		{
			Text = text,
			Title = title,
			Done = done,
			Total = total,
			IsError = error
		});
	}

	private async Task<PatrolOutcome> RunPatrolCoreAsync(IProgress<string>? progress, IProgress<PatrolEvent>? events, CancellationToken ct)
	{
		if (_busy)
		{
			return new PatrolOutcome
			{
				Summary = "正在检查中，稍候",
				Detail = "上一次巡检还没跑完。"
			};
		}
		if (!_store.IsQuarkConnected)
		{
			return new PatrolOutcome
			{
				Summary = "还没连接夸克网盘",
				Detail = "先在设置里扫码登录夸克。"
			};
		}
		List<WatchItem> targets = _store.Watches.Where((WatchItem watchItem) => watchItem.Enabled).ToList();
		if (_cfg.PatrolManualOnly)
		{
			HashSet<string> manualTitles = _store.ManualShares.Select((ManualShare m) => m.Title).ToHashSet(StringComparer.Ordinal);
			targets = targets.Where((WatchItem watchItem) => manualTitles.Contains(watchItem.Title)).ToList();
			if (targets.Count == 0)
			{
				return new PatrolOutcome
				{
					Summary = "还没有手动链接",
					Detail = "「剧集链接 / 电影链接」里还没有保存的分享。"
				};
			}
		}
		if (targets.Count == 0)
		{
			return new PatrolOutcome
			{
				Summary = "没有要检查的内容",
				Detail = "先到「剧集链接 / 电影链接」里保存一条分享。"
			};
		}
		_busy = true;
		try
		{
			List<string> added = new List<string>();
			List<string> gaps = new List<string>();
			List<string> fresh = new List<string>();
			List<string> skipped = new List<string>();
			List<string> failed = new List<string>();
			int i = 0;
			int e2 = default;
			foreach (WatchItem w in targets)
			{
				ct.ThrowIfCancellationRequested();
				i++;
				Report(progress, events, $"（{i}/{targets.Count}）正在检查《{w.Title}》…", w.Title, i - 1, targets.Count);
				if (i > 1)
				{
					await Task.Delay(150, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
				Stopwatch sw = Stopwatch.StartNew();
				try
				{
					ManualShare manual = _store.ManualTvShareFor(w.Title);
					CheckOutcome r;
					if (manual == null)
					{
						r = ((!_cfg.PatrolManualOnly) ? (await RunOneAsync(w.Id, progress, events, ct).ConfigureAwait(continueOnCapturedContext: false)) : new CheckOutcome(CheckState.NoChange));
					}
					else
					{
						ManualShare share = manual;
						Audit before = await LocalAuditAsync(share.Title, ct).ConfigureAwait(continueOnCapturedContext: false);
						TransferService.Outcome outcome = await _transfer.CheckManualSeriesLinkAsync(share, share.WatchedRange, ct).ConfigureAwait(continueOnCapturedContext: false);
						_store.UpdateWatchByName(share.Title, (WatchItem x) =>
						{
							x.CheckedAt = DateTime.Now;
						});
						if (!outcome.Ok)
						{
							if (outcome.Message.Contains("没有") || outcome.Message.Contains("已是最新") || outcome.Message.Contains("没有新增") || outcome.Message.Contains("只有已观看"))
							{
								r = (outcome.Message.Contains("只有已观看") ? new CheckOutcome(CheckState.Skipped, $"**{share.Title}** — {share.WatchedText}已看过，不用补；等更新到后面的新集再转存") : new CheckOutcome(CheckState.NoChange));
							}
							else
							{
								_store.MarkManualImport(share.Id, null, outcome.Message);
								r = new CheckOutcome(CheckState.Failed, "**" + share.Title + "** — 手动链接失败：" + outcome.Message);
							}
						}
						else
						{
							(string Name, bool Renamed, string Note) organized = await _transfer.OrganizeAfterTransferAsync(share.Folder, share.Title, share.Title, ct).ConfigureAwait(continueOnCapturedContext: false);
							_store.MarkManualImport(share.Id, DateTime.Now, organized.Renamed ? "" : "转存成功，但改名待补");
							WatchScheduler watchScheduler = this;
							string title;
							if (organized.Name.Length != 0)
							{
								(title, _, _) = organized;
							}
							else
							{
								title = share.Title;
							}
							Audit after = await watchScheduler.LocalAuditAsync(title, ct).ConfigureAwait(continueOnCapturedContext: false);
							List<int> newEps = (from x in after.Episodes
								where !before.Episodes.Contains(x)
								orderby x
								select x).ToList();
							if (((newEps.Count > 0) ? newEps.Count : outcome.AddedEpisodes.Count) == 0)
							{
								r = new CheckOutcome(CheckState.NoChange);
							}
							else
							{
								_store.UpdateWatchByName(share.Title, (WatchItem x) =>
								{
									x.MaxSeen = Math.Max(x.MaxSeen, after.MaxEpisode);
									if (after.MaxEpisode > 0)
									{
										x.LastEpisode = after.MaxEpisode.ToString(CultureInfo.InvariantCulture);
									}
									x.LastError = "";
								});
								Dictionary<(int, int), string> nameByKey = new Dictionary<(int, int), string>();
								foreach (string n in after.Names)
								{
									int? num = ShareRules.Episode(n);
									int num2;
									if (num.HasValue)
									{
										e2 = num.GetValueOrDefault();
										num2 = 1;
									}
									else
									{
										num2 = 0;
									}
									if (num2 != 0)
									{
										(int, int e2) k2 = (Math.Max(1, ShareRules.Season(n)), e2: e2);
										nameByKey.TryAdd(k2, n);
									}
								}
								List<(int Season, int Ep)> addedKeys = after.Keys.Where(((int Season, int Ep) item) => !before.Keys.Contains(item)).ToList();
								StringBuilder sb = new StringBuilder();
								sb.AppendLine("**" + share.Title + "** — " + (organized.Renamed ? "新增并改名完成" : "新增（改名待补）"));
								StringBuilder stringBuilder;
								StringBuilder.AppendInterpolatedStringHandler handler;
								if (before.Keys.Count == 0)
								{
									sb.AppendLine("原来 0 集（第一次转存）");
								}
								else
								{
									stringBuilder = sb;
									StringBuilder stringBuilder2 = stringBuilder;
									handler = new StringBuilder.AppendInterpolatedStringHandler(7, 1, stringBuilder);
									handler.AppendLiteral("原来有 ");
									handler.AppendFormatted(before.Keys.Count);
									handler.AppendLiteral(" 集：");
									stringBuilder2.AppendLine(ref handler);
									foreach (var k3 in before.Keys)
									{
										string nm = before.Names.FirstOrDefault((string name) =>
										{
											int? num3 = ShareRules.Episode(name);
											int result2;
											if (num3.HasValue)
											{
												int valueOrDefault = num3.GetValueOrDefault();
												int num4 = Math.Max(1, ShareRules.Season(name));
												int num5 = valueOrDefault;
												(int, int) tuple3 = k3;
												result2 = ((num4 == tuple3.Item1 && num5 == tuple3.Item2) ? 1 : 0);
											}
											else
											{
												result2 = 0;
											}
											return (byte)result2 != 0;
										});
										sb.AppendLine($"  第 {k3.Season} 季 第 {k3.Ep} 集" + ((nm == null) ? "" : ("  " + nm)));
									}
								}
								stringBuilder = sb;
								StringBuilder stringBuilder3 = stringBuilder;
								handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder);
								handler.AppendLiteral("这次新增 ");
								handler.AppendFormatted(addedKeys.Count);
								handler.AppendLiteral(" 集：");
								stringBuilder3.AppendLine(ref handler);
								foreach (var k4 in addedKeys)
								{
									sb.AppendLine($"  第 {k4.Season} 季 第 {k4.Ep} 集" + (nameByKey.TryGetValue(k4, out string nm2) ? ("  " + nm2) : ""));
									nm2 = null;
								}
								string text = after.Keys.Count.ToString();
								string text2;
								if (organized.Name.Length != 0)
								{
									(text2, _, _) = organized;
								}
								else
								{
									text2 = share.Title;
								}
								sb.AppendLine("现在共 " + text + " 集，目录：" + text2);
								sb.Append("Infuse 改名：" + (organized.Renamed ? "已完成" : "待补（下次会再试）"));
								r = new CheckOutcome(CheckState.Added, sb.ToString().TrimEnd());
							}
						}
					}
					switch (r.State)
					{
					case CheckState.Added:
						added.Add(r.Line);
						break;
					case CheckState.Skipped:
						skipped.Add(r.Line);
						break;
					case CheckState.Failed:
						failed.Add(r.Line);
						break;
					default:
						fresh.Add(w.Title);
						break;
					}
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (Exception ex2)
				{
					Exception ex3 = ex2;
					Log.Warn("巡检《" + w.Title + "》异常：" + ex3.Message);
					failed.Add("**" + w.Title + "** — " + ex3.Message);
				}
				finally
				{
					if (sw.ElapsedMilliseconds > 20000)
					{
						Log.Write($"巡检《{w.Title}》用了 {sw.ElapsedMilliseconds / 1000} 秒（偏慢，可能是内核/网络慢）");
					}
				}
			}
			_lastRunAt = DateTime.Now;
			_cfg.LastPatrolAt = _lastRunAt;
			try
			{
				SettingsStore.SaveIfDirty();
			}
			catch
			{
			}
			StringBuilder body = new StringBuilder();
			foreach (string line in added)
			{
				body.AppendLine(line);
			}
			foreach (string line2 in gaps)
			{
				body.AppendLine(line2);
			}
			foreach (string line3 in failed)
			{
				body.AppendLine(line3);
			}
			foreach (string line4 in skipped)
			{
				body.AppendLine(line4);
			}
			if (fresh.Count > 0)
			{
				if (body.Length > 0)
				{
					body.AppendLine();
				}
				body.AppendLine("其余已是最新：" + string.Join("、", fresh));
			}
			if (body.Length == 0)
			{
				body.Append("全部已是最新，没有更新");
			}
			string head = string.Join(" · ", new string[4]
			{
				(added.Count == 0) ? "" : $"新增 {added.Count} 部",
				(failed.Count == 0) ? "" : $"{failed.Count} 部失败",
				(skipped.Count == 0) ? "" : $"{skipped.Count} 部已看完不补",
				$"其余 {fresh.Count} 部已是最新"
			}.Where((string s) => s.Length > 0));
			PatrolOutcome result = new PatrolOutcome
			{
				Summary = ((added.Count > 0) ? ($"转存 {added.Count} 部，其余 {fresh.Count} 部无更新" + ((failed.Count > 0) ? $"，{failed.Count} 部失败" : "")) : ((skipped.Count > 0 && added.Count == 0) ? $"没有新集要补（{skipped.Count} 部已看完的集不补）" : ($"全部无更新（{fresh.Count} 部）" + ((failed.Count > 0) ? $"，{failed.Count} 部失败" : "")))),
				Detail = body.ToString().TrimEnd()
			};
			try
			{
				await Bark.SendAsync("巡检 · " + head, result.Detail, "资源中心", ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex5)
			{
				Log.Warn("巡检推送失败：" + ex5.Message);
			}
			try
			{
				Completed?.Invoke(new PatrolResult
				{
					Summary = result.Summary,
					Detail = result.Detail
				});
			}
			catch
			{
			}
			return result;
		}
		finally
		{
			_busy = false;
		}
	}

	public async Task<TransferOutcome> CheckOneAsync(string watchId)
	{
		WatchItem w = _store.WatchById(watchId);
		if (w == null)
		{
			return new TransferOutcome
			{
				Ok = false,
				Message = "追更项已不存在"
			};
		}
		ManualShare manual = _store.ManualTvShareFor(w.Title);
		if (manual != null)
		{
			return await CheckManualSeriesAsync(manual).ConfigureAwait(continueOnCapturedContext: false);
		}
		CheckOutcome r = await RunOneAsync(watchId, null, null, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false);
		return new TransferOutcome
		{
			Ok = (r.State == CheckState.Added || r.State == CheckState.NoChange),
			Message = ((r.Line.Length > 0) ? r.Line : ("《" + w.Title + "》已是最新")),
			AddedEpisodes = r.Added,
			AllEpisodes = r.All,
			AddedBytes = r.Bytes,
			OrganizedAs = r.OrganizedAs,
			Renamed = r.Renamed
		};
	}

	public Task<TransferOutcome> UpdateManualShareAsync(ManualShare share)
	{
		return CheckManualSeriesAsync(share);
	}

	public async Task<TransferOutcome> CheckManualSeriesAsync(ManualShare share)
	{
		if (share == null)
		{
			return new TransferOutcome
			{
				Ok = false,
				Message = "链接不存在"
			};
		}
		TransferService.Outcome outcome = await _transfer.CheckManualSeriesLinkAsync(share, share.WatchedRange).ConfigureAwait(continueOnCapturedContext: false);
		if (outcome.Ok)
		{
			(string Name, bool Renamed, string Note) organized = await _transfer.OrganizeAfterTransferAsync(share.Folder, share.Title, share.Title).ConfigureAwait(continueOnCapturedContext: false);
			_store.MarkManualImport(share.Id, DateTime.Now, organized.Renamed ? "" : "转存成功，但改名待补");
			TransferOutcome o = outcome.ToOutcome();
			o.OrganizedAs = organized.Name;
			o.Renamed = organized.Renamed;
			o.Message = outcome.Message + (organized.Renamed ? ("；已改名：" + organized.Name) : "；改名未完成，可稍后重试");
			bool noNewEp = !outcome.AddedEpisodes.Any();
			if (noNewEp)
			{
				o.Message = "这条手动链接里没有新集（目录里已经有了）";
			}
			try
			{
				int added = outcome.AddedEpisodes?.Count ?? 0;
				string head = (noNewEp ? ("《" + share.Title + "》已是最新") : $"《{share.Title}》新增 {added} 集");
				head += (organized.Renamed ? "并改名" : "（改名待补）");
				string body = string.Join("、", (from x in outcome.AddedEpisodes ?? new List<int>()
					orderby x
					select $"第 {x} 集").Take(30));
				body = ((body.Length != 0) ? (organized.Note + "\n" + body) : (organized.Note ?? ""));
				await Bark.SendAsync(head, body, "已保存链接").ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Log.Warn("【更新】推送失败：" + ex.Message);
			}
			return o;
		}
		TransferOutcome fail = outcome.ToOutcome();
		if (outcome.Message.Contains("没有新集") || outcome.Message.Contains("已是最新") || outcome.Message.Contains("只有已观看"))
		{
			_store.MarkManualImport(share.Id, null, "");
		}
		else
		{
			_store.MarkManualImport(share.Id, null, outcome.Message);
		}
		try
		{
			await Bark.SendAsync("《" + share.Title + "》更新失败", outcome.Message, "已保存链接").ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex2)
		{
			Log.Warn("【更新】推送失败消息失败：" + ex2.Message);
		}
		return fail;
	}

	private async Task<CheckOutcome> RunOneAsync(string watchId, IProgress<string>? progress, IProgress<PatrolEvent>? events, CancellationToken ct)
	{
		WatchItem w0 = _store.WatchById(watchId);
		if (w0 == null)
		{
			return new CheckOutcome(CheckState.Failed, "追更项已不存在");
		}
		if (w0.ManualLinkOwned)
		{
			_store.UpdateWatch(watchId, (WatchItem x) =>
			{
				x.ManualLinkOwned = false;
			});
		}
		try
		{
			await ResourceCenterHelpers.RefineMediaTypeAsync(watchId, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
		WatchItem w1 = _store.WatchById(watchId) ?? w0;
		MediaFolder folder = w1.MediaFolder;
		string official = await ResourceCenterHelpers.ResolvedFolderNameAsync(w1.Title, folder.IsMovie, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (official.Length > 0 && official != w1.Title && TransferService.NormalizeShowFolder(official) != TransferService.NormalizeShowFolder(w1.Title))
		{
			_store.UpdateWatch(watchId, (WatchItem x) =>
			{
				x.Title = official;
			});
			w1 = _store.WatchById(watchId) ?? w1;
			Log.Write($"目录名定为「{official}」（原名 {w0.Title}）");
		}
		Audit audit = await AuditLocalAsync(w1, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (audit != null && audit.MaxEpisode > w1.MaxSeen)
		{
			int maxSeen = audit.MaxEpisode;
			_store.UpdateWatch(watchId, (WatchItem x) =>
			{
				x.MaxSeen = maxSeen;
				if ((int.TryParse(x.LastEpisode, out var result) ? result : 0) < maxSeen)
				{
					x.LastEpisode = maxSeen.ToString(CultureInfo.InvariantCulture);
				}
			});
		}
		string preRename = await RenameAfterTransferAsync(watchId, ct).ConfigureAwait(continueOnCapturedContext: false);
		string bare = TransferService.NormalizeShowFolder(w1.Title);
		List<string> keywords = new List<string> { string.IsNullOrEmpty(w1.Keyword) ? bare : w1.Keyword };
		string[] array = new string[2]
		{
			bare + " 更新",
			bare + " 全集"
		};
		foreach (string extra in array)
		{
			if (!keywords.Contains(extra))
			{
				keywords.Add(extra);
			}
		}
		List<SearchResult> results = new List<SearchResult>();
		foreach (string kw in keywords)
		{
			ct.ThrowIfCancellationRequested();
			Report(progress, events, "搜索《" + w1.Title + "》：" + kw);
			try
			{
				List<SearchResult> list = results;
				list.AddRange(await ResourceSearch.SearchAllAsync(kw, null, ct).ConfigureAwait(continueOnCapturedContext: false));
			}
			catch (OperationCanceledException)
			{
				throw;
			}
		}
		TransferService.Outcome outcome = await _transfer.AcquireAsync(results, w1.Title, folder, watchId, TransferService.EpisodePickPolicy.All, progress, w1.WatchedRange, w1.WatchedText, null, manualImport: false, Math.Max(1, _cfg.MaxAttempts), ct).ConfigureAwait(continueOnCapturedContext: false);
		_store.UpdateWatch(watchId, (WatchItem x) =>
		{
			x.CheckedAt = DateTime.Now;
		});
		if (!outcome.Ok)
		{
			if (outcome.Message.Contains("没有可转存"))
			{
				return new CheckOutcome(CheckState.NoChange);
			}
			if (outcome.Message.Contains("只有已观看") || outcome.Message.Contains("已观看的集"))
			{
				return new CheckOutcome(CheckState.Skipped, $"**{w1.Title}** — {w1.WatchedText}已看过，不用补；等更新到后面的新集再转存");
			}
			_store.UpdateWatch(watchId, (WatchItem x) =>
			{
				x.LastError = outcome.Message;
			});
			return new CheckOutcome(CheckState.Failed, "**" + w1.Title + "** — 巡检失败：" + outcome.Message);
		}
		string renameNote = await RenameAfterTransferAsync(watchId, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (renameNote.Length == 0)
		{
			renameNote = preRename;
		}
		Audit after = await AuditLocalAsync(_store.WatchById(watchId) ?? w1, ct).ConfigureAwait(continueOnCapturedContext: false);
		int beforeMax = audit?.MaxEpisode ?? w1.MaxSeen;
		int afterMax = after?.MaxEpisode ?? beforeMax;
		List<int> have = after?.Episodes ?? new List<int>();
		List<int> added = outcome.AddedEpisodes;
		List<int> missing = GapsIn(have, w1.WatchedRange);
		if (added.Count > 0 || afterMax > beforeMax || beforeMax == 0)
		{
			_store.UpdateWatch(watchId, (WatchItem x) =>
			{
				x.MaxSeen = afterMax;
				if (afterMax > 0)
				{
					x.LastEpisode = afterMax.ToString(CultureInfo.InvariantCulture);
				}
			});
			string note = renameNote;
			if (outcome.Switched > 0)
			{
				note = note + ((note.Length > 0) ? " · " : "") + $"原分享没更新，已换用第 {outcome.Switched + 1} 条链接";
			}
			string line = NewsLine(w1.Title, added, outcome.AddedBytes, missing, note);
			string titleLine;
			if (outcome.Renamed)
			{
				titleLine = ((added.Count == 0) ? ("《" + w1.Title + "》巡检完成（无新增）") : $"《{w1.Title}》新增 {added.Count} 集");
			}
			else
			{
				titleLine = ((added.Count == 0) ? ("《" + w1.Title + "》巡检完成，改名待补") : $"《{w1.Title}》新增 {added.Count} 集（改名待补）");
			}
			(List<(int Season, int Ep)> Keys, List<string> Names) tuple = ((audit == null) ? (await SnapshotAsync(w1.Title, folder, ct).ConfigureAwait(continueOnCapturedContext: false)) : (Keys: audit.Keys, Names: audit.Names));
			(List<(int Season, int Ep)> Keys, List<string> Names) beforeSnap = tuple;
			string afterTitle = ((outcome.OrganizedAs.Length == 0) ? w1.Title : outcome.OrganizedAs);
			string body = PushDetail(after: await SnapshotAsync(afterTitle, folder, ct).ConfigureAwait(continueOnCapturedContext: false), title: w1.Title, before: beforeSnap, dir: afterTitle, renamed: outcome.Renamed);
			if (!outcome.Renamed)
			{
				body += "\n⚠\ufe0f 已存进网盘，但改名没完成（下次巡检会再试）";
			}
			try
			{
				await Bark.SendAsync(titleLine, body, "资源中心", ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
			return new CheckOutcome(CheckState.Added, line ?? $"**{w1.Title}** — 已更新到第 {afterMax} 集")
			{
				Added = added,
				All = outcome.AllEpisodes,
				Bytes = outcome.AddedBytes,
				OrganizedAs = outcome.OrganizedAs,
				Renamed = outcome.Renamed
			};
		}
		return new CheckOutcome(CheckState.NoChange);
	}

	private async Task<string> RenameAfterTransferAsync(string watchId, CancellationToken ct)
	{
		try
		{
			await ResourceCenterHelpers.ConfirmFromDiskAsync(watchId, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
		}
		WatchItem w = _store.WatchById(watchId);
		if (w == null)
		{
			return "";
		}
		string name = TransferService.NormalizeShowFolder(w.Title);
		try
		{
			bool? mode;
			if (w.Folder.Contains("电影", StringComparison.OrdinalIgnoreCase))
			{
				mode = true;
			}
			else
			{
				mode = (w.Folder.Contains("剧集", StringComparison.OrdinalIgnoreCase) ? new bool?(false) : ((bool?)null));
			}
			(string Name, bool Renamed, string Note) r = await new RenameFeature(_store).OrganizeAsync(w.MediaFolder, name, w.Title, ct, mode).ConfigureAwait(continueOnCapturedContext: false);
			Log.Write("巡修改名 " + name + "：" + r.Note.Replace("\n", " / "));
			if (!r.Renamed)
			{
				return "";
			}
			string head = r.Note.Split('\n')[0];
			int colon = head.IndexOf('：');
			return (colon >= 0) ? ("已改名 " + head.Substring(colon + 1)) : "已改名";
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Log.Warn("巡修改名失败 " + name + "：" + ex2.Message);
			return "";
		}
	}

	private static string? NewsLine(string title, List<int> added, long bytes, List<int> missing, string renamed)
	{
		List<string> list = new List<string>();
		if (added.Count > 0)
		{
			list.Add((added.Count > 20) ? $"新增 E{added.First()}–E{added.Last()} · 共 {added.Count} 集" : ("新增 " + string.Join("、", added.Select((int e) => "E" + e))));
		}
		string text = TransferOutcome.SizeText(bytes);
		if (text.Length > 0)
		{
			list.Add("约 " + text);
		}
		if (list.Count == 0)
		{
			return null;
		}
		string text2 = "- **" + title + "** — " + string.Join(" · ", list);
		if (renamed.Length > 0)
		{
			text2 = text2 + " · " + renamed;
		}
		if (missing.Count > 0)
		{
			text2 = text2 + "\n  缺 " + CompactRanges(missing);
		}
		return text2;
	}

	public static string CompactRanges(IEnumerable<int> numbers)
	{
		List<int> list = numbers.OrderBy((int x) => x).ToList();
		if (list.Count == 0)
		{
			return "";
		}
		List<string> list2 = new List<string>();
		int num = list[0];
		int num2 = list[0];
		foreach (int item in list.Skip(1))
		{
			if (item == num2 + 1)
			{
				num2 = item;
				continue;
			}
			list2.Add((num == num2) ? $"E{num}" : $"E{num}–E{num2}");
			num = item;
			num2 = item;
		}
		list2.Add((num == num2) ? $"E{num}" : $"E{num}–E{num2}");
		return string.Join("、", list2);
	}

	public static List<int> GapsIn(IReadOnlyCollection<int> have, (int Lo, int Hi)? skip = null)
	{
		if (have.Count <= 1)
		{
			return new List<int>();
		}
		int num = have.Max();
		if (num <= 0)
		{
			return new List<int>();
		}
		double num2 = (double)num / (double)have.Count;
		int num3 = Math.Max(1, num - (int)(num2 * 3.0));
		HashSet<int> set = have.ToHashSet();
		return (from e in Enumerable.Range(num3, num - num3 + 1)
			where !set.Contains(e) && !WatchedRangeHelper.Contains(skip, e)
			select e).ToList();
	}

	public async Task<(List<(int Season, int Ep)> Keys, List<string> Names)> SnapshotAsync(string title, MediaFolder folder, CancellationToken ct = default(CancellationToken))
	{
		Audit a = (await AuditLocalAsync(title, ct, folder).ConfigureAwait(continueOnCapturedContext: false)) ?? new Audit();
		return (Keys: a.Keys, Names: a.Names);
	}

	public static string PushDetail(string title, (List<(int Season, int Ep)> Keys, List<string> Names) before, (List<(int Season, int Ep)> Keys, List<string> Names) after, string dir, bool renamed)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("《" + title + "》" + (renamed ? "已更新并改名" : "已更新（改名待补）"));
		StringBuilder stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler;
		if (before.Keys.Count == 0)
		{
			stringBuilder.AppendLine("原来 0 集（第一次转存）");
		}
		else
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(7, 1, stringBuilder2);
			handler.AppendLiteral("原来有 ");
			handler.AppendFormatted(before.Keys.Count);
			handler.AppendLiteral(" 集：");
			stringBuilder3.AppendLine(ref handler);
			foreach (var k in before.Keys)
			{
				string text = before.Names.FirstOrDefault((string n) =>
				{
					int? num = ShareRules.Episode(n);
					int result;
					if (num.HasValue)
					{
						int valueOrDefault = num.GetValueOrDefault();
						int num2 = Math.Max(1, ShareRules.Season(n));
						int num3 = valueOrDefault;
						(int, int) tuple = k;
						result = ((num2 == tuple.Item1 && num3 == tuple.Item2) ? 1 : 0);
					}
					else
					{
						result = 0;
					}
					return (byte)result != 0;
				});
				stringBuilder.AppendLine($"  第 {k.Season} 季 第 {k.Ep} 集" + ((text == null) ? "" : ("  " + text)));
			}
		}
		List<(int, int)> list = after.Keys.Where(((int Season, int Ep) item) => !before.Keys.Contains(item)).ToList();
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(8, 1, stringBuilder2);
		handler.AppendLiteral("这次新增 ");
		handler.AppendFormatted(list.Count);
		handler.AppendLiteral(" 集：");
		stringBuilder4.AppendLine(ref handler);
		foreach (var k2 in list)
		{
			string text2 = after.Names.FirstOrDefault((string n) =>
			{
				int? num = ShareRules.Episode(n);
				int result;
				if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					int num2 = Math.Max(1, ShareRules.Season(n));
					int num3 = valueOrDefault;
					(int, int) tuple = k2;
					result = ((num2 == tuple.Item1 && num3 == tuple.Item2) ? 1 : 0);
				}
				else
				{
					result = 0;
				}
				return (byte)result != 0;
			});
			stringBuilder.AppendLine($"  第 {k2.Item1} 季 第 {k2.Item2} 集" + ((text2 == null) ? "" : ("  " + text2)));
		}
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(6, 1, stringBuilder2);
		handler.AppendLiteral("现在共 ");
		handler.AppendFormatted(after.Keys.Count);
		handler.AppendLiteral(" 集");
		stringBuilder5.AppendLine(ref handler);
		if (dir.Length > 0)
		{
			stringBuilder.AppendLine("目录：" + dir);
		}
		stringBuilder.Append("Infuse 改名：" + (renamed ? "已完成" : "待补（下次会再试）"));
		return stringBuilder.ToString().TrimEnd();
	}

	private async Task<Audit> LocalAuditAsync(string title, CancellationToken ct = default(CancellationToken))
	{
		MediaFolder kind;
		if (_store.TmdbKindCache.TryGetValue(title, out string k))
		{
			kind = ((k == "movie") ? MediaFolder.Movie : MediaFolder.Tv);
		}
		else
		{
			kind = MediaFolder.Tv;
		}
		return (await AuditLocalAsync(title, ct, kind).ConfigureAwait(continueOnCapturedContext: false)) ?? new Audit();
	}

	private async Task<Audit?> AuditLocalAsync(WatchItem w, CancellationToken ct = default(CancellationToken))
	{
		return await AuditLocalAsync(w.Title, ct, w.MediaFolder).ConfigureAwait(continueOnCapturedContext: false);
	}

	private async Task<Audit?> AuditLocalAsync(string title, CancellationToken ct, MediaFolder folder)
	{
		if (!_store.IsQuarkConnected)
		{
			return null;
		}
		try
		{
			QuarkClient client = new QuarkClient(_store.QuarkCookie);
			string parent = _store.RootFid;
			string catName = folder.FolderName(_cfg);
			QuarkItem cat = (await client.ListAllItemsAsync(parent, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((QuarkItem c) => c.IsDir && c.Name == catName);
			if (cat == null)
			{
				return new Audit();
			}
			string showName = TransferService.NormalizeShowFolder(title);
			List<QuarkItem> shows = await client.ListAllItemsAsync(cat.Fid, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
			QuarkItem show = shows.FirstOrDefault((QuarkItem s) => s.IsDir && s.Name == showName) ?? (from s in shows
				where s.IsDir && ShareRules.FolderIsShow(s.Name, showName)
				orderby s.Name.Length
				select s).FirstOrDefault();
			if (show == null)
			{
				return new Audit();
			}
			List<QuarkItem> videos = await _transfer.ListVideosAsync(client, show.Fid, 0, ct).ConfigureAwait(continueOnCapturedContext: false);
			List<int> eps = (from v in videos
				select ShareRules.Episode(v.Name) into e
				where e.HasValue
				select e.Value).ToList();
			List<(int Season, int Ep)> keys = (from k in (from v in videos
					where ShareRules.Episode(v.Name).HasValue
					select (Season: Math.Max(1, ShareRules.Season(v.Name)), Ep: ShareRules.Episode(v.Name).Value)).Distinct()
				orderby k.Season, k.Ep
				select k).ToList();
			return new Audit
			{
				Episodes = (from x in eps.Distinct()
					orderby x
					select x).ToList(),
				MaxEpisode = eps.DefaultIfEmpty(0).Max(),
				Names = videos.Select((QuarkItem v) => v.Name).ToList(),
				Keys = keys
			};
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Log.Warn("审计本地目录失败（" + title + "）：" + ex2.Message);
			return null;
		}
	}
}
