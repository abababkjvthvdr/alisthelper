using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace AListHelper;

public static class KernelUpdater
{
	private const string OpenListLatest = "https://api.github.com/repos/OpenListTeam/OpenList/releases/latest";

	private const string AlistLatest = "https://api.github.com/repos/AlistGo/alist/releases/latest";

	private static readonly HttpClient Http = CreateHttp();

	private static DateTime _lastCheck = DateTime.MinValue;

	private static DispatcherTimer? _timer;

	private static DateTime LastCheckAt
	{
		get
		{
			if (_lastCheck == DateTime.MinValue)
			{
				DateTime? lastKernelCheckAt = AppServices.Settings.LastKernelCheckAt;
				if (lastKernelCheckAt.HasValue)
				{
					DateTime valueOrDefault = lastKernelCheckAt.GetValueOrDefault();
					if (true)
					{
						_lastCheck = valueOrDefault;
					}
				}
			}
			return _lastCheck;
		}
	}

	private static HttpClient CreateHttp()
	{
		HttpClient httpClient = new HttpClient(new HttpClientHandler
		{
			AutomaticDecompression = DecompressionMethods.All
		})
		{
			Timeout = TimeSpan.FromMinutes(10L)
		};
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "AListHelper-Windows/1.1.2");
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
		return httpClient;
	}

	private static async Task CheckOnlyAsync()
	{
		try
		{
			bool has = false;
			string text = "";
			(string, string, string)[] array = new (string, string, string)[2]
			{
				("AList", "https://api.github.com/repos/AlistGo/alist/releases/latest", AppServices.AlistVersionText),
				("OpenList", "https://api.github.com/repos/OpenListTeam/OpenList/releases/latest", AppServices.OpenListVersionText)
			};
			for (int i = 0; i < array.Length; i++)
			{
				var (name, api, current) = array[i];
				try
				{
					string tag = (await LatestReleaseAsync(api, CancellationToken.None).ConfigureAwait(continueOnCapturedContext: false)).Item1;
					string newest = (tag ?? "").TrimStart(new char[2] { 'v', 'V' });
					if (newest.Length > 0 && newest != current)
					{
						has = true;
						text += $"{name} 最新 {newest}（本机 {current}） ";
					}
					else
					{
						text = text + name + " " + current + " ";
					}
				}
				catch
				{
					text = text + name + " 检查失败 ";
				}
			}
			_lastCheck = DateTime.Now;
			try
			{
				AppServices.Settings.LastKernelCheckAt = _lastCheck;
				AppServices.Settings.Save();
			}
			catch
			{
			}
			AppServices.LastKernelCheckText = (has ? ("检测到内核有新版本（" + text + "）。到「仪表盘 → 检查内核更新」可手动安装。") : ("内核已是最新（" + text + "）"));
			Log.Write("内核版本检查：" + AppServices.LastKernelCheckText);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Log.Warn("内核版本检查失败：" + ex2.Message);
		}
	}

	public static void StartDailyCheck()
	{
		try
		{
			_timer?.Stop();
			_timer = new DispatcherTimer
			{
				Interval = TimeSpan.FromHours(6)
			};
			_timer.Tick += (object? _, EventArgs _) =>
			{
				if (!(DateTime.Now - LastCheckAt < TimeSpan.FromHours(24)))
				{
					CheckOnlyAsync();
				}
			};
			_timer.Start();
			Task.Delay(TimeSpan.FromSeconds(30L)).ContinueWith((Func<Task, Task>)(async (Task _) =>
			{
				try
				{
					if (DateTime.Now - LastCheckAt >= TimeSpan.FromHours(20))
					{
						await CheckOnlyAsync();
					}
					else
					{
						AppServices.LastKernelCheckText = "上次检查：" + LastCheckAt.ToString("MM-dd HH:mm") + "（一天检查一次）";
					}
				}
				catch
				{
				}
			}));
		}
		catch (Exception ex)
		{
			Log.Warn("启动内核更新检查失败：" + ex.Message);
		}
	}

	public static async Task<string> CheckAndInstallAsync(IProgress<string>? progress, CancellationToken ct = default(CancellationToken))
	{
		progress?.Report("正在检查 GitHub 上的 AList / OpenList 新版本…");
		List<string> lines = new List<string>();
		bool installed = false;
		(string, string)[] array = new (string, string)[2]
		{
			("openlist", "https://api.github.com/repos/OpenListTeam/OpenList/releases/latest"),
			("alist", "https://api.github.com/repos/AlistGo/alist/releases/latest")
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (kind, api) = array[i];
			try
			{
				var (tag, url, assetSize) = await LatestReleaseAsync(api, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (string.IsNullOrEmpty(tag) || string.IsNullOrEmpty(url))
				{
					lines.Add(Label(kind) + "：没找到 Windows 版发布包");
					continue;
				}
				string current = AppServices.BundledKernelVersion(kind);
				string installedVersion = VersionOf(kind);
				string newest = VersionOf(tag);
				string local = AppServices.ExtractKernel(kind);
				if (string.IsNullOrEmpty(local) || !File.Exists(local))
				{
					lines.Add(Label(kind) + "：本地内核缺失，正在重新安装…");
					goto IL_02c4;
				}
				if (string.IsNullOrEmpty(installedVersion) || IsNewer(newest, installedVersion))
				{
					goto IL_02c4;
				}
				lines.Add(Label(kind) + "：已是最新（" + installedVersion + "）");
				continue;
				IL_02c4:
				if (string.IsNullOrEmpty(current) && string.IsNullOrEmpty(tag))
				{
					lines.Add(Label(kind) + "：已是最新");
				}
				else if (IsNewer(newest, current) || IsNewer(newest, installedVersion))
				{
					progress?.Report($"正在下载 {Label(kind)} {tag}（{assetSize / 1024 / 1024} MB）…");
					if (await InstallAsync(kind, tag, url, progress, ct).ConfigureAwait(continueOnCapturedContext: false))
					{
						installed = true;
						lines.Add(Label(kind) + "：已更新到 " + tag);
					}
					else
					{
						lines.Add(Label(kind) + "：下载失败，继续用内置版本");
					}
				}
				else
				{
					lines.Add(Label(kind) + "：已是最新（" + tag + "）");
				}
			}
			catch (Exception ex)
			{
				Log.Warn("检查 " + kind + " 更新失败：" + ex.Message);
				lines.Add(Label(kind) + "：检查失败（" + ex.Message + "）");
			}
		}
		_lastCheck = DateTime.Now;
		AppServices.Settings.LastKernelCheckAt = _lastCheck;
		SettingsStore.SaveIfDirty();
		string text = string.Join("；", lines);
		if (installed)
		{
			AppServices.Settings.VersionsSavedAt = DateTime.Now;
			SettingsStore.SaveIfDirty();
			text += "。已自动切换，重启内核生效";
			try
			{
				if (AppServices.AList.IsRunning)
				{
					AppServices.AList.Stop();
					AppServices.AList.StartAsync();
				}
			}
			catch
			{
			}
		}
		AppServices.LastKernelCheckText = $"{DateTime.Now:MM-dd HH:mm} 检查：{text}";
		Log.Write("内核更新检查：" + text);
		return text;
	}

	private static string Label(string kind)
	{
		return (kind == "alist") ? "AList" : "OpenList";
	}

	private static async Task<(string Tag, string Url, long Size)> LatestReleaseAsync(string api, CancellationToken ct)
	{
		using HttpResponseMessage resp = await Http.GetAsync(api, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (!resp.IsSuccessStatusCode)
		{
			return (Tag: "", Url: "", Size: 0L);
		}
		using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
		JsonElement root = doc.RootElement;
		string tag = (root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "") : "");
		if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
		{
			return (Tag: tag, Url: "", Size: 0L);
		}
		string best = null;
		long size = 0L;
		foreach (JsonElement a in assets.EnumerateArray())
		{
			string name = (a.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "");
			if (name.Contains("windows", StringComparison.OrdinalIgnoreCase) && name.Contains("amd64", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
			{
				string url = (a.TryGetProperty("browser_download_url", out var u) ? (u.GetString() ?? "") : "");
				long sz = ((a.TryGetProperty("size", out var s) && s.TryGetInt64(out var v)) ? v : 0);
				if (best == null || (name.Contains("lite") && !best.Contains("lite")))
				{
					best = url;
					size = sz;
				}
				n = default;
				u = default;
				s = default;
			}
		}
		return (Tag: tag, Url: best ?? "", Size: size);
	}

	private static async Task<bool> InstallAsync(string kind, string tag, string url, IProgress<string>? progress, CancellationToken ct)
	{
		string dir = AppServices.KernelsDir;
		Directory.CreateDirectory(dir);
		string zipPath = Path.Combine(dir, kind + "-" + tag + ".zip");
		using (HttpResponseMessage resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(continueOnCapturedContext: false))
		{
			resp.EnsureSuccessStatusCode();
			long total = resp.Content.Headers.ContentLength.GetValueOrDefault();
			await using FileStream fs = File.Create(zipPath);
			await using Stream stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			byte[] buffer = new byte[81920];
			long done = 0L;
			while (true)
			{
				int num;
				int n = (num = await stream.ReadAsync(buffer, ct).ConfigureAwait(continueOnCapturedContext: false));
				if (num <= 0)
				{
					break;
				}
				await fs.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(continueOnCapturedContext: false);
				done += n;
				if (total > 0)
				{
					progress?.Report($"正在下载 {Label(kind)} {tag}：{done * 100 / total}%");
				}
			}
		}
		string exeName = kind + ".exe";
		string extractDir = Path.Combine(dir, kind + "-" + tag + "-tmp");
		try
		{
			if (Directory.Exists(extractDir))
			{
				Directory.Delete(extractDir, recursive: true);
			}
			ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
			string exe = Directory.GetFiles(extractDir, exeName, SearchOption.AllDirectories).FirstOrDefault();
			if (exe == null)
			{
				Log.Warn("下载的包里没有 " + exeName);
				return false;
			}
			long downloadedSize = new FileInfo(exe).Length;
			if (downloadedSize < 10485760)
			{
				Log.Warn($"下载的 {exeName} 只有 {downloadedSize / 1024 / 1024} MB，不像完整程序，放弃这次更新");
				return false;
			}
			string target = Path.Combine(dir, kind + "-" + NormalizeTag(tag) + ".exe");
			string tmp = target + ".part";
			File.Copy(exe, tmp, overwrite: true);
			if (File.Exists(target))
			{
				File.Delete(target);
			}
			File.Move(tmp, target);
			AppSettings s = AppServices.Settings;
			if (kind == "alist")
			{
				s.BuiltinAlistPath = target;
			}
			else
			{
				s.BuiltinOpenListPath = target;
			}
			SettingsStore.SaveIfDirty();
			if (kind == "alist")
			{
				s.InstalledAlistVersion = tag;
			}
			else
			{
				s.InstalledOpenListVersion = tag;
			}
			string[] files = Directory.GetFiles(dir, kind + "-*.exe");
			foreach (string old in files)
			{
				if (!string.Equals(old, target, StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						File.Delete(old);
					}
					catch
					{
					}
				}
			}
			SettingsStore.SaveIfDirty();
			Log.Write($"内核已更新：{kind} {tag} → {target}");
			return true;
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Log.Warn("安装内核更新失败：" + ex2.Message);
			return false;
		}
		finally
		{
			try
			{
				if (File.Exists(zipPath))
				{
					File.Delete(zipPath);
				}
			}
			catch
			{
			}
			try
			{
				if (Directory.Exists(extractDir))
				{
					Directory.Delete(extractDir, recursive: true);
				}
			}
			catch
			{
			}
		}
	}

	private static string NormalizeTag(string tag)
	{
		return (tag ?? "").Trim().TrimStart(new char[2] { 'v', 'V' });
	}

	public static string VersionOf(string kind)
	{
		AppSettings settings = AppServices.Settings;
		return (kind == "alist") ? settings.InstalledAlistVersion : settings.InstalledOpenListVersion;
	}

	public static bool IsNewer(string a, string b)
	{
		if (string.IsNullOrWhiteSpace(a))
		{
			return false;
		}
		if (string.IsNullOrWhiteSpace(b))
		{
			return true;
		}
		if (Version.TryParse(NormalizeTag(a), out Version result) && Version.TryParse(NormalizeTag(b), out Version result2))
		{
			return result > result2;
		}
		return !string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
	}
}
