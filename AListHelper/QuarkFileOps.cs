using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class QuarkFileOps : IFileOps
{
	private readonly QuarkClient _q;

	private readonly Dictionary<string, string> _ids = new Dictionary<string, string>(StringComparer.Ordinal);

	private readonly string _rootFid;

	public QuarkFileOps(QuarkClient client, string rootFid)
	{
		_q = client;
		_rootFid = (string.IsNullOrEmpty(rootFid) ? "0" : rootFid);
		_ids["/"] = _rootFid;
	}

	public static QuarkFileOps FromStore(ResourceStore store)
	{
		return new QuarkFileOps(new QuarkClient(store.QuarkCookie), store.RootFid);
	}

	private async Task<string?> IdOfAsync(string path, CancellationToken ct)
	{
		string p = DavClient.NormalizePath(path);
		if (_ids.TryGetValue(p, out string hit))
		{
			return hit;
		}
		if (p == "/")
		{
			return _rootFid;
		}
		string parent = DavClient.NormalizePath(p.Substring(0, p.LastIndexOf('/')));
		string parentId = await IdOfAsync(parent, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (parentId == null)
		{
			return null;
		}
		string name = p.Substring(p.LastIndexOf('/') + 1);
		QuarkItem dir = (await _q.ListAllItemsAsync(parentId, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((QuarkItem x) => x.IsDir && x.Name == name);
		if (dir != null)
		{
			_ids[p] = dir.Fid;
			return dir.Fid;
		}
		return null;
	}

	public void Remember(string path, string fid)
	{
		_ids[DavClient.NormalizePath(path)] = fid;
	}

	public async Task<string?> FindPathByFidAsync(string fid, CancellationToken ct = default(CancellationToken))
	{
		if (string.IsNullOrEmpty(fid))
		{
			return null;
		}
		Queue<(string Path, string Id)> queue = new Queue<(string, string)>();
		queue.Enqueue(("/", _rootFid));
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		while (queue.Count > 0)
		{
			var (dir, id) = queue.Dequeue();
			if (!seen.Add(id))
			{
				continue;
			}
			if (dir != "/" && id == fid)
			{
				return dir;
			}
			List<QuarkItem> kids;
			try
			{
				kids = await _q.ListAllItemsAsync(id, 100, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex)
			{
				Log.Warn("【整理】列目录失败 " + dir + "：" + ex.Message);
				continue;
			}
			foreach (QuarkItem k in kids.Where((QuarkItem x) => x.IsDir))
			{
				string full = ((dir == "/") ? ("/" + k.Name) : (dir.TrimEnd('/') + "/" + k.Name));
				_ids[full] = k.Fid;
				if (k.Fid == fid)
				{
					return full;
				}
				queue.Enqueue((full, k.Fid));
			}
		}
		return null;
	}

	public async Task<List<RemoteEntry>> ListAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		string p = DavClient.NormalizePath(path);
		string id = await IdOfAsync(p, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (id == null)
		{
			Log.Warn("【目录不存在】" + p);
			throw new OpenListException(-1, "目录不存在：" + p);
		}
		return (await _q.ListAllItemsAsync(id, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).Select((QuarkItem x) => new RemoteEntry
		{
			Name = x.Name,
			Path = ((p == "/") ? "" : p) + "/" + x.Name,
			IsDirectory = x.IsDir,
			Size = x.Size,
			Fid = x.Fid
		}).ToList();
	}

	public async Task<List<RemoteEntry>> TryListAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			return await ListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Log.Warn("【列目录失败】" + DavClient.NormalizePath(path) + "：" + ex3.Message);
			return new List<RemoteEntry>();
		}
	}

	public async Task<List<RemoteEntry>> ListVideosDeepAsync(string dirPath, CancellationToken ct = default(CancellationToken))
	{
		List<RemoteEntry> result = new List<RemoteEntry>();
		Queue<string> queue = new Queue<string>();
		queue.Enqueue(DavClient.NormalizePath(dirPath));
		int guard = 0;
		while (queue.Count > 0 && guard++ < 300)
		{
			string dir = queue.Dequeue();
			foreach (RemoteEntry e in await TryListAsync(dir, ct).ConfigureAwait(continueOnCapturedContext: false))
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
						Size = e.Size,
						Fid = e.Fid
					});
				}
			}
		}
		return result;
	}

	public async Task<bool> ExistsAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		return await IdOfAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false) != null;
	}

	public async Task<bool> TryRenameAsync(string path, string newName, CancellationToken ct = default(CancellationToken))
	{
		string p = DavClient.NormalizePath(path);
		string id = await IdOfAsync(DavClient.NormalizePath(p.Substring(0, (p.LastIndexOf('/') <= 0) ? 1 : p.LastIndexOf('/'))), ct).ConfigureAwait(continueOnCapturedContext: false);
		if (id == null)
		{
			return false;
		}
		string name = p.Substring(p.LastIndexOf('/') + 1);
		try
		{
			QuarkItem item = (await _q.ListAllItemsAsync(id, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((QuarkItem x) => x.Name == name);
			if (item == null)
			{
				return false;
			}
			await _q.RenameAsync(item.Fid, newName, ct).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch (Exception ex)
		{
			Log.Warn($"【改名失败】{p} → {newName}：{ex.Message}");
			return false;
		}
	}

	public async Task<bool> TryDeleteAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		string p = DavClient.NormalizePath(path);
		string parent = DavClient.NormalizePath(p.Substring(0, (p.LastIndexOf('/') <= 0) ? 1 : p.LastIndexOf('/')));
		string id = await IdOfAsync(parent, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (id == null)
		{
			return false;
		}
		string name = p.Substring(p.LastIndexOf('/') + 1);
		try
		{
			QuarkItem item = (await _q.ListAllItemsAsync(id, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((QuarkItem x) => x.Name == name);
			if (item == null)
			{
				return false;
			}
			await _q.DeleteAsync(new string[1] { item.Fid }, ct).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch (Exception ex)
		{
			Log.Warn("【删除失败】" + p + "：" + ex.Message);
			return false;
		}
	}

	public Task<bool> TryDeleteDirectoryAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		return TryDeleteAsync(path, ct);
	}

	public async Task<string?> EnsureFolderAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		string p = DavClient.NormalizePath(path);
		string existing = await IdOfAsync(p, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (existing != null)
		{
			return existing;
		}
		string parent = DavClient.NormalizePath(p.Substring(0, p.LastIndexOf('/')));
		string parentId = await IdOfAsync(parent, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (parentId == null)
		{
			return null;
		}
		string name = p.Substring(p.LastIndexOf('/') + 1);
		try
		{
			string id = await _q.CreateFolderAsync(name, parentId, ct).ConfigureAwait(continueOnCapturedContext: false);
			_ids[p] = id;
			return id;
		}
		catch (Exception ex)
		{
			Log.Warn("【建目录失败】" + p + "：" + ex.Message);
			return null;
		}
	}

	public async Task<int> MergeSiblingFoldersAsync(string categoryPath, string showName, string keepPath, CancellationToken ct = default(CancellationToken))
	{
		List<RemoteEntry> list = await TryListAsync(categoryPath, ct).ConfigureAwait(continueOnCapturedContext: false);
		string key = NamingRules.ShowKey(showName);
		List<RemoteEntry> dups = (from x in list
			where x.IsDirectory
			where DavClient.NormalizePath(x.Path) != DavClient.NormalizePath(keepPath)
			where NamingRules.ShowKey(x.Name) == key || (NamingRules.ShowKey(x.Name).Contains(key) && key.Length >= 2)
			orderby x.Name.Length
			select x).ToList();
		int moved = 0;
		foreach (RemoteEntry dup in dups)
		{
			foreach (RemoteEntry k in (await TryListAsync(dup.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Where((RemoteEntry x) => !x.IsDirectory))
			{
				if (await MoveItemAsync(k, keepPath, k.Name, true, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					moved++;
				}
			}
			if ((await TryListAsync(dup.Path, ct).ConfigureAwait(continueOnCapturedContext: false)).Count == 0)
			{
				await TryDeleteDirectoryAsync(dup.Path, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			Log.Write($"【整理】合并重复目录「{dup.Name}」→「{keepPath.Split('/').Last()}」（搬 {moved} 个）");
		}
		return moved;
	}

	public async Task<bool> MoveItemAsync(RemoteEntry src, string parent, string newName, bool? quiet, CancellationToken ct = default(CancellationToken))
	{
		string from = DavClient.NormalizePath(src.Path);
		string srcParent = DavClient.NormalizePath(from.Substring(0, (from.LastIndexOf('/') <= 0) ? 1 : from.LastIndexOf('/')));
		string srcId = await IdOfAsync(srcParent, ct).ConfigureAwait(continueOnCapturedContext: false);
		string dstId = await IdOfAsync(DavClient.NormalizePath(parent), ct).ConfigureAwait(continueOnCapturedContext: false);
		if (srcId == null || dstId == null)
		{
			return false;
		}
		try
		{
			string name = ((src.Name.Length > 0) ? src.Name : from.Substring(from.LastIndexOf('/') + 1));
			QuarkItem item = (await _q.ListAllItemsAsync(srcId, 100, ct).ConfigureAwait(continueOnCapturedContext: false)).FirstOrDefault((QuarkItem x) => x.Name == name);
			if (item == null)
			{
				return false;
			}
			await _q.MoveAsync(new string[1] { item.Fid }, dstId, ct).ConfigureAwait(continueOnCapturedContext: false);
			if (!string.IsNullOrEmpty(newName) && newName != name)
			{
				await _q.RenameAsync(item.Fid, newName, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			return true;
		}
		catch (Exception ex)
		{
			Log.Warn($"【移动失败】{from} → {parent}/{newName}：{ex.Message}");
			return false;
		}
	}
}
