using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class OpenListClient : IFileOps
{
	private readonly HttpClient _http;

	private readonly string _root;

	private readonly string _user;

	private readonly string _pass;

	private string _token = "";

	public static string StorageRoot = "";

	public static bool DavUsable = true;

	public string BaseUrl => _root;

	public string Token => _token;

	public OpenListClient(int port, string user, string pass)
		: this(port.ToString(), user, pass)
	{
	}

	public OpenListClient(string portOrBaseUrl, string user, string pass)
	{
		string text = (portOrBaseUrl ?? "").Trim();
		string text2;
		if (text.StartsWith("http", StringComparison.OrdinalIgnoreCase))
		{
			text2 = text.TrimEnd('/');
			int num = text2.IndexOf("/dav", StringComparison.OrdinalIgnoreCase);
			if (num > 0)
			{
				text2 = text2.Substring(0, num);
			}
		}
		else
		{
			int value = ((int.TryParse(text, out var result) && result > 0) ? result : 5244);
			text2 = $"http://127.0.0.1:{value}";
		}
		_root = text2;
		_user = (string.IsNullOrWhiteSpace(user) ? "admin" : user.Trim());
		_pass = (string.IsNullOrWhiteSpace(pass) ? "admin" : pass.Trim());
		_http = new HttpClient(new HttpClientHandler
		{
			AutomaticDecompression = DecompressionMethods.All,
			UseCookies = false
		})
		{
			Timeout = TimeSpan.FromSeconds(60L)
		};
	}

	public static OpenListClient FromSettings()
	{
		AppSettings settings = AppServices.Settings;
		return new OpenListClient(settings.EffectivePort.ToString(), settings.EffectiveAdminUser, settings.EffectiveAdminPass);
	}

	public async Task<JsonElement?> HttpJsonAsync(string apiPath, object? body, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			JsonElement data = await PostApiAsync(apiPath, body ?? new { }, ct).ConfigureAwait(continueOnCapturedContext: false);
			return (data.ValueKind == JsonValueKind.Undefined) ? ((JsonElement?)null) : new JsonElement?(data);
		}
		catch (Exception)
		{
			return null;
		}
	}

	public async Task<string> LoginAsync(CancellationToken ct = default(CancellationToken))
	{
		if (!string.IsNullOrEmpty(_token))
		{
			return _token;
		}
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, _root + "/api/auth/login");
		req.Content = new StringContent(JsonSerializer.Serialize(new
		{
			username = _user,
			password = _pass
		}), Encoding.UTF8, "application/json");
		HttpResponseMessage resp;
		try
		{
			resp = await _http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			throw new OpenListException(-1, "连不上本地 OpenList（端口未启动？）：" + ex.Message);
		}
		using (resp)
		{
			string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			JsonElement root;
			try
			{
				using JsonDocument doc = JsonDocument.Parse(text);
				root = doc.RootElement.Clone();
			}
			catch
			{
				throw new OpenListException((int)resp.StatusCode, "OpenList 登录返回无法解析：" + Truncate(text, 100));
			}
			int code = ((root.TryGetProperty("code", out var c) && c.TryGetInt32(out var ci)) ? ci : (-1));
			string msg = ((root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String) ? (m.GetString() ?? "") : "");
			if (code != 200)
			{
				throw new OpenListException(code, "OpenList 登录失败（" + code + "）：" + msg);
			}
			_token = ((root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("token", out var t) && t.ValueKind == JsonValueKind.String) ? (t.GetString() ?? "") : "");
			if (string.IsNullOrEmpty(_token))
			{
				throw new OpenListException(-1, "OpenList 登录没有返回 token");
			}
			return _token;
		}
	}

	public void ResetToken()
	{
		_token = "";
	}

	public async Task<(bool Ok, string Message)> PingAsync(CancellationToken ct = default(CancellationToken))
	{
		try
		{
			await LoginAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			List<RemoteEntry> list = await ListAsync("/", ct).ConfigureAwait(continueOnCapturedContext: false);
			return (Ok: true, Message: $"连接正常（根目录 {list.Count} 项）");
		}
		catch (OpenListException ex)
		{
			OpenListException ex2 = ex;
			return (Ok: false, Message: ex2.Message);
		}
		catch (Exception ex3)
		{
			Exception ex4 = ex3;
			return (Ok: false, Message: ex4.Message);
		}
	}

	private static string Truncate(string s, int n)
	{
		return (s.Length <= n) ? s : (s.Substring(0, n) + "…");
	}

	private async Task<JsonElement> PostApiAsync(string api, object body, CancellationToken ct, bool retried = false)
	{
		string token = await LoginAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, _root + api);
		req.Headers.TryAddWithoutValidation("Authorization", token);
		req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
		HttpResponseMessage resp;
		try
		{
			resp = await _http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex) when (!(ex is OperationCanceledException))
		{
			throw new OpenListException(-1, "OpenList 请求失败：" + ex.Message);
		}
		using (resp)
		{
			string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			JsonElement root;
			try
			{
				using JsonDocument doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
				root = doc.RootElement.Clone();
			}
			catch
			{
				throw new OpenListException((int)resp.StatusCode, "OpenList 返回无法解析：" + Truncate(text, 100));
			}
			int code = ((root.TryGetProperty("code", out var c) && c.TryGetInt32(out var ci)) ? ci : 0);
			string msg = ((root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String) ? (m.GetString() ?? "") : "");
			if ((code == 401 || code == 403) && !retried)
			{
				_token = "";
				return await PostApiAsync(api, body, ct, retried: true).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (code != 200)
			{
				throw new OpenListException(code, string.IsNullOrEmpty(msg) ? $"OpenList 操作失败（{code}）" : msg);
			}
			JsonElement data;
			return root.TryGetProperty("data", out data) ? data : default(JsonElement);
		}
	}

	public async Task<List<RemoteEntry>> ListAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			List<RemoteEntry> list = await ApiListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			Log.Write($"【列目录·API】{DavClient.NormalizePath(path)} → {list.Count} 项" + ((list.Count > 0) ? ("：" + string.Join("、", from x in list.Take(6)
				select x.Name)) : ""));
			return list;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			if (!DavUsable)
			{
				throw;
			}
			Log.Warn($"【列目录·API 失败】{DavClient.NormalizePath(path)}：{ex2.Message}，改用 WebDAV");
			try
			{
				return await new DavClient(_root + "/dav/", _user, _pass).ListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch (Exception ex3)
			{
				DavUsable = false;
				Log.Warn("【WebDAV 不可用】之后只走内核 API：" + ex3.Message);
				throw;
			}
		}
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

	public async Task<bool> ExistsAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			await ApiListAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			try
			{
				return await new DavClient(_root + "/dav/", _user, _pass).ExistsAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
				return false;
			}
		}
	}

	public async Task<bool> MakeCollectionAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		string p = DavClient.NormalizePath(path);
		string parent = ((p.LastIndexOf('/') <= 0) ? "/" : p.Substring(0, p.LastIndexOf('/')));
		string name = p.Substring(p.LastIndexOf('/') + 1);
		try
		{
			await PostApiAsync("/api/fs/mkdir", new
			{
				path = ActualPath(parent + "/" + name)
			}, ct).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return await new DavClient(_root + "/dav/", _user, _pass).MakeCollectionAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	private string ActualPath(string path)
	{
		string text = DavClient.NormalizePath(path);
		string storageRoot = StorageRoot;
		if (string.IsNullOrEmpty(storageRoot) || storageRoot == "/")
		{
			return text;
		}
		string text2 = AppServices.Settings.TvRootFolder?.Trim('/') ?? "剧集";
		string text3 = AppServices.Settings.MovieRootFolder?.Trim('/') ?? "电影";
		string[] array = new string[2] { text2, text3 };
		foreach (string text4 in array)
		{
			if (text4.Length > 0 && text == "/" + text4)
			{
				return storageRoot;
			}
			if (text4.Length > 0 && text.StartsWith("/" + text4 + "/", StringComparison.Ordinal))
			{
				return storageRoot.TrimEnd('/') + text.Substring(text4.Length + 1);
			}
		}
		return storageRoot.TrimEnd('/') + text;
	}

	private async Task<bool> EnsureStorageRootAsync(CancellationToken ct)
	{
		if (!string.IsNullOrEmpty(StorageRoot))
		{
			return true;
		}
		try
		{
			await PostApiAsync("/api/fs/list", new Dictionary<string, object>
			{
				["path"] = "/",
				["password"] = "",
				["page"] = 1,
				["per_page"] = 0,
				["refresh"] = false
			}, ct).ConfigureAwait(continueOnCapturedContext: false);
			StorageRoot = "/";
			Log.Write("【路径】内核存储根 = /");
			return true;
		}
		catch (Exception ex)
		{
			Log.Warn("【路径】列 / 失败：" + ex.Message);
		}
		return false;
	}

	public async Task<List<RemoteEntry>> ApiListAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		await EnsureStorageRootAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		Dictionary<string, object> body = new Dictionary<string, object>
		{
			["path"] = ActualPath(path),
			["password"] = "",
			["page"] = 1,
			["per_page"] = 0,
			["refresh"] = false
		};
		JsonElement data = await PostApiAsync("/api/fs/list", body, ct).ConfigureAwait(continueOnCapturedContext: false);
		List<RemoteEntry> list = new List<RemoteEntry>();
		if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
		{
			return list;
		}
		string dir = DavClient.NormalizePath(path);
		foreach (JsonElement it in content.EnumerateArray())
		{
			if (it.ValueKind != JsonValueKind.Object)
			{
				continue;
			}
			string name = QuarkClient.Str(it, "name");
			if (name.Length != 0)
			{
				bool isDir = it.TryGetProperty("is_dir", out var d) && d.ValueKind == JsonValueKind.True;
				long size = ((it.TryGetProperty("size", out var sz) && sz.ValueKind == JsonValueKind.Number && sz.TryGetInt64(out var sv)) ? sv : 0);
				DateTime? modified = (DateTime.TryParse(QuarkClient.Str(it, "modified"), out var mt) ? new DateTime?(mt) : ((DateTime?)null));
				string fid0 = QuarkClient.Str(it, "fid");
				if (fid0.Length == 0)
				{
					fid0 = QuarkClient.Str(it, "id");
				}
				list.Add(new RemoteEntry
				{
					Name = name,
					Path = ((dir == "/") ? "" : dir) + "/" + name,
					IsDirectory = isDir,
					Size = size,
					Modified = modified,
					Fid = fid0
				});
				d = default;
				sz = default;
			}
		}
		return list;
	}

	public async Task<HashSet<string>> ListNamesAsync(string dirPath, CancellationToken ct = default(CancellationToken))
	{
		return new HashSet<string>((await TryListAsync(dirPath, ct).ConfigureAwait(continueOnCapturedContext: false)).Select((RemoteEntry x) => x.Name), StringComparer.Ordinal);
	}

	public async Task RenameAsync(string path, string newName, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			await PostApiAsync("/api/fs/rename", new
			{
				path = ActualPath(path),
				name = newName
			}, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (OpenListException ex)
		{
			OpenListException ex2 = ex;
			throw new OpenListException(ex2.Code, "改名失败：" + ex2.Message);
		}
	}

	public async Task MoveAsync(string srcPath, string dstDir, string? newName = null, CancellationToken ct = default(CancellationToken))
	{
		string src = ActualPath(srcPath);
		int last = src.LastIndexOf('/');
		string dir = ((last <= 0) ? "/" : src.Substring(0, last));
		string name = src.Substring(last + 1);
		Dictionary<string, object> body = new Dictionary<string, object>
		{
			["src_dir"] = dir,
			["dst_dir"] = ActualPath(dstDir),
			["names"] = new string[1] { name },
			["overwrite"] = false
		};
		if (!string.IsNullOrEmpty(newName) && newName != name)
		{
			body["rename"] = new Dictionary<string, string> { [name] = newName };
		}
		await PostApiAsync("/api/fs/move", body, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task MoveAndRenameAsync(string srcPath, string dstDir, string newName, string showName = "", CancellationToken ct = default(CancellationToken))
	{
		string src = DavClient.NormalizePath(srcPath);
		string stem = src.Split('/').Last();
		string tmpName = stem;
		int? num = TimedRenameHelper.EpisodeNumber(stem);
		int ep = default;
		int num2;
		if (num.HasValue)
		{
			ep = num.GetValueOrDefault();
			num2 = 1;
		}
		else
		{
			num2 = 0;
		}
		if (num2 != 0)
		{
			string suffix = ((stem.Contains("4K") || stem.ToLowerInvariant().Contains("2160p")) ? "-4K" : "");
			tmpName = $"{showName} s01e{ep:D2}{suffix}.zip.tmp";
		}
		else if (stem.StartsWith('.'))
		{
			tmpName = "_" + stem.Substring(1);
		}
		bool renamedToTmp = false;
		if (tmpName != stem)
		{
			try
			{
				await RenameAsync(src, tmpName, ct).ConfigureAwait(continueOnCapturedContext: false);
				renamedToTmp = true;
			}
			catch (OpenListException)
			{
				tmpName = stem;
			}
		}
		string tmpPath = ((DavClient.NormalizePath(dstDir) == "/") ? "" : DavClient.NormalizePath(dstDir)) + "/" + tmpName;
		bool moved = false;
		try
		{
			await MoveAsync(src, dstDir, null, ct).ConfigureAwait(continueOnCapturedContext: false);
			moved = true;
			await RenameAsync(tmpPath, newName, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch
		{
			try
			{
				if (moved)
				{
					await RenameAsync(tmpPath, stem, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
				else if (renamedToTmp)
				{
					await RenameAsync(src, stem, ct).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			catch
			{
			}
			throw;
		}
	}

	public async Task MoveBatchAsync(string srcDir, string dstDir, IEnumerable<string> names, CancellationToken ct = default(CancellationToken))
	{
		List<string> list = names.ToList();
		if (list.Count != 0)
		{
			await PostApiAsync("/api/fs/move", new
			{
				src_dir = DavClient.NormalizePath(srcDir),
				dst_dir = DavClient.NormalizePath(dstDir),
				names = list,
				overwrite = false
			}, ct).ConfigureAwait(continueOnCapturedContext: false);
		}
	}

	public async Task DeleteAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		string p = ActualPath(path);
		int last = p.LastIndexOf('/');
		string dir = ((last <= 0) ? "/" : p.Substring(0, last));
		string name = p.Substring(last + 1);
		await PostApiAsync("/api/fs/remove", new
		{
			dir = dir,
			names = new string[1] { name }
		}, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task<bool> TryDeleteAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			await DeleteAsync(path, ct).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return false;
		}
	}

	public Task<bool> TryDeleteDirectoryAsync(string path, CancellationToken ct = default(CancellationToken))
	{
		return TryDeleteAsync(path, ct);
	}

	public async Task<bool> TryRenameAsync(string path, string newName, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			await RenameAsync(path, newName, ct).ConfigureAwait(continueOnCapturedContext: false);
			return true;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return false;
		}
	}

	public async Task<bool> MoveItemAsync(RemoteEntry src, string parent, string newName, CancellationToken ct = default(CancellationToken))
	{
		return await MoveItemAsync(src, parent, newName, null, ct).ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task<bool> MoveItemAsync(RemoteEntry src, string parent, string newName, bool? quiet, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			if (string.Equals(DavClient.NormalizePath(src.ParentPath), DavClient.NormalizePath(parent), StringComparison.Ordinal))
			{
				if (src.Name == newName)
				{
					return true;
				}
				if (await TryRenameAsync(src.Path, newName, ct).ConfigureAwait(continueOnCapturedContext: false))
				{
					return true;
				}
				if (quiet == true)
				{
					return false;
				}
			}
			try
			{
				await MoveAsync(src.Path, parent, newName, ct).ConfigureAwait(continueOnCapturedContext: false);
				return true;
			}
			catch (OpenListException)
			{
				if (quiet == true)
				{
					return false;
				}
				string alt = ShareRules.UniqueName(newName, await ListNamesAsync(parent, ct).ConfigureAwait(continueOnCapturedContext: false));
				if (alt == newName)
				{
					return false;
				}
				await MoveAsync(src.Path, parent, alt, ct).ConfigureAwait(continueOnCapturedContext: false);
				return true;
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (OpenListException ex3)
		{
			OpenListException ex4 = ex3;
			Log.Warn("移动「" + src.Name + "」失败：" + ex4.Message);
			return false;
		}
		IL_03d1:
		throw null;
	}
}
