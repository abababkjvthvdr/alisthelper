using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class FakeKernel : IFileOps
{
	private readonly object _lock = new object();

	private readonly Dictionary<string, (bool IsDir, long Size)> _nodes = new Dictionary<string, (bool, long)>(StringComparer.Ordinal);

	public FakeKernel()
	{
		_nodes["/"] = (true, 0L);
		_nodes["/剧集"] = (true, 0L);
	}

	public void AddFile(string path, long size = 1000L, bool createDirs = true)
	{
		lock (_lock)
		{
			if (createDirs)
			{
				string text = Parent(path);
				while (text.Length > 0 && !_nodes.ContainsKey(text))
				{
					_nodes[text] = (true, 0L);
					text = Parent(text);
					if (text == "/")
					{
						break;
					}
				}
			}
			_nodes[path] = (false, size);
		}
	}

	public void AddDir(string path)
	{
		lock (_lock)
		{
			if (!_nodes.ContainsKey(path))
			{
				_nodes[path] = (true, 0L);
			}
		}
	}

	public List<string> FilesIn(string dir)
	{
		lock (_lock)
		{
			string d = Normalize(dir);
			return (from kv in _nodes
				where !kv.Value.IsDir && Parent(kv.Key) == d
				select kv.Key).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		}
	}

	public List<string> DirsIn(string dir)
	{
		lock (_lock)
		{
			string d = Normalize(dir);
			return (from kv in _nodes
				where kv.Value.IsDir && kv.Key != "/" && Parent(kv.Key) == d
				select kv.Key).OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		}
	}

	public bool Exists(string path)
	{
		lock (_lock)
		{
			return _nodes.ContainsKey(Normalize(path));
		}
	}

	public long SizeOf(string path)
	{
		lock (_lock)
		{
			(bool, long) value;
			return _nodes.TryGetValue(Normalize(path), out value) ? value.Item2 : 0;
		}
	}

	public IEnumerable<string> AllNodes()
	{
		lock (_lock)
		{
			return _nodes.Keys.OrderBy((string x) => x, StringComparer.Ordinal).ToList();
		}
	}

	public Task<List<RemoteEntry>> TryListAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			return Task.FromResult(List(path));
		}
		catch
		{
			return Task.FromResult(new List<RemoteEntry>());
		}
	}

	public Task<List<RemoteEntry>> ListAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		return Task.FromResult(List(path));
	}

	public Task<bool> ExistsAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		return Task.FromResult(Exists(path));
	}

	public Task<bool> TryRenameAsync(string path, string newName, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			string text = Normalize(path);
			string text2 = Parent(text) + "/" + newName;
			if (text2 == text)
			{
				return Task.FromResult(result: true);
			}
			lock (_lock)
			{
				if (_nodes.ContainsKey(text2))
				{
					return Task.FromResult(result: false);
				}
				(bool, long) value = _nodes[text];
				_nodes.Remove(text);
				_nodes[text2] = value;
			}
			return Task.FromResult(result: true);
		}
		catch
		{
			return Task.FromResult(result: false);
		}
	}

	public Task<bool> TryDeleteAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		string text = Normalize(path);
		if (!_nodes.ContainsKey(text))
		{
			return Task.FromResult(result: false);
		}
		if (_nodes[text].IsDir)
		{
			return Task.FromResult(result: false);
		}
		try
		{
			Remove(text);
			return Task.FromResult(result: true);
		}
		catch
		{
			return Task.FromResult(result: false);
		}
	}

	public Task<bool> TryDeleteDirectoryAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		string p = Normalize(path);
		if (!_nodes.TryGetValue(p, out (bool, long) value) || !value.Item1)
		{
			return Task.FromResult(result: false);
		}
		lock (_lock)
		{
			if (_nodes.Keys.Any((string k) => k != p && Parent(k) == p))
			{
				return Task.FromResult(result: false);
			}
			_nodes.Remove(p);
		}
		return Task.FromResult(result: true);
	}

	public Task<bool> MoveItemAsync(RemoteEntry src, string parent, string newName, bool? quiet, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			string text = Normalize(src.Path);
			string text2 = Normalize(parent);
			string text3 = text2 + "/" + newName;
			lock (_lock)
			{
				if (!_nodes.ContainsKey(text))
				{
					return Task.FromResult(result: false);
				}
				if (text3 != text && _nodes.ContainsKey(text3))
				{
					return Task.FromResult(result: false);
				}
				(bool, long) value = _nodes[text];
				_nodes.Remove(text);
				_nodes[text3] = value;
			}
			return Task.FromResult(result: true);
		}
		catch
		{
			return Task.FromResult(result: false);
		}
	}

	public List<RemoteEntry> List(string dir)
	{
		lock (_lock)
		{
			string d = Normalize(dir);
			if (!_nodes.TryGetValue(d, out (bool, long) value) || !value.Item1)
			{
				throw new InvalidOperationException("目录不存在：" + d);
			}
			return (from kv in _nodes
				where kv.Key != d && Parent(kv.Key) == d
				select new RemoteEntry
				{
					Name = Base(kv.Key),
					Path = kv.Key,
					IsDirectory = kv.Value.IsDir,
					Size = kv.Value.Size
				}).ToList();
		}
	}

	public bool ProbeMove(string from, string toDir, string name)
	{
		return MoveItemAsync(new RemoteEntry
		{
			Name = name,
			Path = from
		}, toDir, name, true).GetAwaiter().GetResult();
	}

	public void Move(string src, string dstDir, string? newName = null)
	{
		lock (_lock)
		{
			src = Normalize(src);
			dstDir = Normalize(dstDir);
			if (!_nodes.ContainsKey(src))
			{
				throw new InvalidOperationException("源不存在：" + src);
			}
			string text = dstDir + "/" + (newName ?? Base(src));
			if (_nodes.ContainsKey(text) && text != src)
			{
				throw new InvalidOperationException("file exists：" + text);
			}
			(bool, long) value = _nodes[src];
			_nodes.Remove(src);
			_nodes[text] = value;
		}
	}

	public void Remove(string path)
	{
		lock (_lock)
		{
			path = Normalize(path);
			if (_nodes.TryGetValue(path, out (bool, long) value) && value.Item1 && _nodes.Keys.Any((string k) => k != path && Parent(k) == path))
			{
				throw new InvalidOperationException("目录非空：" + path);
			}
			_nodes.Remove(path);
		}
	}

	public static string Parent(string path)
	{
		string text = Normalize(path);
		int num = text.LastIndexOf('/');
		return (num <= 0) ? "/" : text.Substring(0, num);
	}

	public static string Base(string path)
	{
		string text = Normalize(path);
		int num = text.LastIndexOf('/');
		return (num >= 0) ? text.Substring(num + 1) : text;
	}

	public static string Normalize(string? path)
	{
		string text = (path ?? "").Trim().Replace('\\', '/');
		if (!text.StartsWith('/'))
		{
			text = "/" + text;
		}
		while (text.Length > 1 && text.EndsWith('/'))
		{
			string text2 = text;
			text = text2.Substring(0, text2.Length - 1);
		}
		return (text.Length == 0) ? "/" : text;
	}
}
