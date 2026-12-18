using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class ResourceCenterHelpers
{
	public static bool LooksLikeMovieName(string? title)
	{
		string text = (title ?? "").Trim();
		if (text.Length == 0)
		{
			return false;
		}
		return Regex.IsMatch(text, "[(（\\[【]\\s*(19|20)\\d{2}\\s*[)）\\]】]") || Regex.IsMatch(text, "\\.(19|20)\\d{2}\\.");
	}

	public static bool LooksLikeSeriesName(string? title)
	{
		return !string.IsNullOrEmpty(title) && Regex.IsMatch(title, "(s\\d{1,2}\\s*e\\d{1,4}|第\\s*\\d+\\s*[集话話季]|season\\s*\\d|全集|更新至|共\\s*\\d+\\s*集)", RegexOptions.IgnoreCase);
	}

	public static bool LooksLikeMovieFile(string? title)
	{
		return !string.IsNullOrEmpty(title) && Regex.IsMatch(title, "(blu-?ray|web-?dl|webrip|bdrip|hdtv|remux|h\\.?26[45]|x26[45]|[48]k|2160p|1080p|720p|\\b(19|20)\\d{2}\\b)", RegexOptions.IgnoreCase);
	}

	public static string NormalizeForKind(string? title)
	{
		return NamingRules.CleanMovieName(NamingRules.CleanShow(title ?? ""));
	}

	public static async Task<string?> TmdbKindAsync(string title, CancellationToken ct = default(CancellationToken))
	{
		string key = (title ?? "").Trim();
		if (key.Length == 0)
		{
			return null;
		}
		IReadOnlyDictionary<string, string> cache = ResourceStore.Shared.TmdbKindCache;
		if (cache.TryGetValue(key, out string cached))
		{
			return cached;
		}
		string kind = await SearchKindAsync(key, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (kind != null)
		{
			ResourceStore.Shared.RememberKind(key, kind == "movie");
		}
		return kind;
	}

	private static async Task<string?> SearchKindAsync(string title, CancellationToken ct)
	{
		if (!TmdbClient.HasAccess)
		{
			return null;
		}
		List<TmdbItem> tv = await TmdbClient.Shared.SearchAsync(title, "tv", ct).ConfigureAwait(continueOnCapturedContext: false);
		List<TmdbItem> movie = await TmdbClient.Shared.SearchAsync(title, "movie", ct).ConfigureAwait(continueOnCapturedContext: false);
		if (tv.Count == 0 && movie.Count == 0)
		{
			string alt = PinyinOrEnglish.EnglishHint(title);
			if (alt != null && alt != title)
			{
				tv = await TmdbClient.Shared.SearchAsync(alt, "tv", ct).ConfigureAwait(continueOnCapturedContext: false);
				movie = await TmdbClient.Shared.SearchAsync(alt, "movie", ct).ConfigureAwait(continueOnCapturedContext: false);
			}
		}
		if (tv.Count == 0 && movie.Count == 0)
		{
			return null;
		}
		string want = Norm(title);
		if (want.Length == 0)
		{
			return null;
		}
		TmdbItem tvHit = Best(tv, want, Norm);
		TmdbItem movieHit = Best(movie, want, Norm);
		if (tvHit != null && movieHit == null)
		{
			return tvHit.Kind;
		}
		if (tvHit == null && movieHit != null)
		{
			return movieHit.Kind;
		}
		if (tvHit == null && movieHit == null)
		{
			return null;
		}
		string mt = NamingRules.CleanMovieName(title);
		if (Norm(movieHit.Name) == Norm(mt) || Norm(movieHit.OriginalName) == Norm(mt))
		{
			return "movie";
		}
		if (Norm(tvHit.Name) == Norm(mt))
		{
			return "tv";
		}
		return null;
		static TmdbItem? Best(List<TmdbItem> items, string text, Func<string, string> norm)
		{
			TmdbItem tmdbItem = items.FirstOrDefault((TmdbItem i) => norm(i.Name) == text || norm(i.OriginalName) == text);
			if (tmdbItem != null)
			{
				return tmdbItem;
			}
			return items.FirstOrDefault((TmdbItem i) =>
			{
				string text2 = norm(i.Name);
				return text2.Length > 0 && (text2.StartsWith(text, StringComparison.Ordinal) || text.StartsWith(text2, StringComparison.Ordinal));
			});
		}
		static string Norm(string s)
		{
			return new string((from ch in (NamingRules.CleanShow(s) + s).Replace(" ", "").Replace("：", "").Replace(":", "")
					.ToLowerInvariant()
				where !char.IsWhiteSpace(ch)
				select ch).ToArray());
		}
	}

	public static Task<string> ResolvedFolderNameAsync(string raw, bool? kind = null, CancellationToken ct = default(CancellationToken))
	{
		string text = TransferService.NormalizeShowFolder(raw);
		string text2 = NamingRules.CleanMovieName(NamingRules.CleanShow(text));
		string text3 = ((text2.Length == 0) ? text : text2);
		string input = text3;
		input = Regex.Replace(input, "\\s*[\\[【][^\\]】]*[\\]】]\\s*", " ");
		input = Regex.Replace(input, "  ", " ");
		input = input.Trim();
		return Task.FromResult((input.Length == 0) ? text3 : input);
	}

	public static async Task<TmdbItem?> MatchTmdbAsync(string title, string? kind, CancellationToken ct = default(CancellationToken))
	{
		if (!TmdbClient.HasAccess)
		{
			return null;
		}
		string bare = TransferService.ShowPureName(title);
		string first = (string.IsNullOrEmpty(bare) ? title : bare);
		List<TmdbItem> items = await TmdbClient.Shared.SearchAsync(first, kind, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (items.Count == 0)
		{
			items = await TmdbClient.Shared.SearchAsync(title, kind, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		if (items.Count == 0)
		{
			return null;
		}
		string want = Norm(first);
		if (want.Length == 0)
		{
			return null;
		}
		TmdbItem exact = items.FirstOrDefault((TmdbItem i) => Norm(i.Name) == want || Norm(i.OriginalName) == want);
		if (exact != null)
		{
			return exact;
		}
		return items.FirstOrDefault((TmdbItem i) =>
		{
			string text = Norm(i.Name);
			return text.Length > 0 && (text.StartsWith(want, StringComparison.Ordinal) || want.StartsWith(text, StringComparison.Ordinal));
		});
		static string Norm(string s)
		{
			return new string((from ch in NamingRules.CleanShow(s).Replace(" ", "").Replace("：", "")
					.Replace(":", "")
					.ToLowerInvariant()
				where !char.IsWhiteSpace(ch)
				select ch).ToArray());
		}
	}

	public static async Task<bool?> ConfirmFromDiskAsync(string watchId, CancellationToken ct = default(CancellationToken))
	{
		ResourceStore store = ResourceStore.Shared;
		WatchItem w = store.WatchById(watchId);
		AppSettings cfg = AppServices.Settings;
		if (w == null || !store.IsQuarkConnected)
		{
			return null;
		}
		DavClient dav = new DavClient(cfg.DavBaseUrl, cfg.EffectiveAdminUser, cfg.EffectiveAdminPass);
		string show = TransferService.NormalizeShowFolder(w.Title);
		List<(MediaFolder Folder, bool Movie, int Videos, int Dirs)> found = new List<(MediaFolder, bool, int, int)>();
		MediaFolder[] array = new MediaFolder[2]
		{
			MediaFolder.Movie,
			MediaFolder.Tv
		};
		foreach (MediaFolder folder in array)
		{
			try
			{
				List<RemoteEntry> list = await dav.ListAsync(folder.DavPath(cfg) + "/" + show, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (list.Count != 0)
				{
					found.Add((folder, folder.IsMovie, Enumerable.Count(list, (RemoteEntry x) => !x.IsDirectory && ShareRules.IsVideo(x.Name)), Enumerable.Count(list, (RemoteEntry x) => x.IsDirectory)));
				}
			}
			catch (Exception ex)
			{
				Log.Write("磁盘确认「" + show + "」读取失败：" + ex.Message);
			}
		}
		if (found.Count == 0)
		{
			return null;
		}
		(MediaFolder Folder, bool Movie, int Videos, int Dirs) best = found[0];
		if (found.Count > 1)
		{
			int movieScore = found.Where(((MediaFolder Folder, bool Movie, int Videos, int Dirs) f) => f.Movie).Sum(((MediaFolder Folder, bool Movie, int Videos, int Dirs) f) => f.Videos);
			int tvScore = found.Where(((MediaFolder Folder, bool Movie, int Videos, int Dirs) f) => !f.Movie).Sum(((MediaFolder Folder, bool Movie, int Videos, int Dirs) f) => f.Videos + f.Dirs);
			best = ((movieScore > tvScore) ? found.First(((MediaFolder Folder, bool Movie, int Videos, int Dirs) f) => f.Movie) : found.First(((MediaFolder Folder, bool Movie, int Videos, int Dirs) f) => !f.Movie));
		}
		store.UpdateWatch(watchId, (WatchItem x) =>
		{
			x.IsMovie = best.Movie;
			x.FolderWasLearned = true;
			x.Folder = best.Folder.RawValue;
		});
		store.RememberKind(NamingRules.CleanShow(NormalizeForKind(w.Title)), best.Movie);
		store.RememberKind(w.Title, best.Movie);
		return best.Movie;
	}

	public static async Task<bool> RefineMediaTypeAsync(string watchId, CancellationToken ct = default(CancellationToken))
	{
		ResourceStore store = ResourceStore.Shared;
		WatchItem w = store.WatchById(watchId);
		if (w == null)
		{
			return false;
		}
		string kind = await TmdbKindAsync(w.Title, ct).ConfigureAwait(continueOnCapturedContext: false);
		bool movie;
		if (kind != null)
		{
			movie = kind == "movie";
		}
		else
		{
			bool? flag = await ConfirmFromDiskAsync(watchId, ct).ConfigureAwait(continueOnCapturedContext: false);
			bool onDisk = default;
			int num;
			if (flag.HasValue)
			{
				onDisk = flag == true;
				num = 1;
			}
			else
			{
				num = 0;
			}
			if (num != 0)
			{
				return onDisk;
			}
			if (LooksLikeSeriesName(w.Title))
			{
				movie = false;
			}
			else
			{
				if (!LooksLikeMovieName(w.Title) && !LooksLikeMovieFile(w.Title))
				{
					return w.MediaFolder.IsMovie;
				}
				movie = true;
			}
		}
		store.UpdateWatch(watchId, (WatchItem x) =>
		{
			x.IsMovie = movie;
			x.FolderWasLearned = true;
			x.Folder = (movie ? MediaFolder.Movie : MediaFolder.Tv).RawValue;
		});
		return movie;
	}
}
