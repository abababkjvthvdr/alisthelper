using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace AListHelper;

public sealed class KernelProcess
{
	private readonly AppSettings _cfg;

	private readonly object _gate = new object();

	private Process? _process;

	private TimeSpan? _lastCpu;

	private DateTime _lastCpuAt;

	private string? _lastError;

	private int? _lastPid;

	private bool _externalRunning;

	private readonly SemaphoreSlim _startGate = new SemaphoreSlim(1, 1);

	private bool _passwordPrompted;

	private volatile bool _stopRequested;

	private static DateTime _loginBlockedUntil = DateTime.MinValue;

	public bool IsRunning
	{
		get
		{
			lock (_gate)
			{
				try
				{
					return _externalRunning || (_process != null && !_process.HasExited);
				}
				catch
				{
					return false;
				}
			}
		}
	}

	public string ExeDisplayName
	{
		get
		{
			string text = Path.GetFileNameWithoutExtension(SelectedExecutablePath);
			if (string.IsNullOrEmpty(text))
			{
				text = (IsAlist ? "alist" : "openlist");
			}
			return (text.Equals("alist", StringComparison.OrdinalIgnoreCase) ? "AList" : "OpenList") + " 内核";
		}
	}

	public bool IsAlist => string.Equals(_cfg.SelectedKernel, "alist", StringComparison.OrdinalIgnoreCase);

	public string CpuText
	{
		get
		{
			if (!IsRunning)
			{
				return "CPU：--";
			}
			try
			{
				Process process = _process;
				process.Refresh();
				DateTime utcNow = DateTime.UtcNow;
				TimeSpan totalProcessorTime = process.TotalProcessorTime;
				double num = 0.0;
				if (_lastCpu.HasValue)
				{
					double totalMilliseconds = (utcNow - _lastCpuAt).TotalMilliseconds;
					if (totalMilliseconds > 0.0)
					{
						num = Math.Max(0.0, (totalProcessorTime - _lastCpu.Value).TotalMilliseconds / totalMilliseconds / (double)Environment.ProcessorCount * 100.0);
					}
				}
				_lastCpu = totalProcessorTime;
				_lastCpuAt = utcNow;
				return "CPU：" + ((num < 0.05) ? "<0.1" : num.ToString("0.0")) + "%";
			}
			catch
			{
				return "CPU：--";
			}
		}
	}

	public string MemoryText
	{
		get
		{
			if (!IsRunning)
			{
				return "内存：--";
			}
			try
			{
				return $"内存：{Math.Max(0L, _process.WorkingSet64 / 1024 / 1024)} MB";
			}
			catch
			{
				return "内存：--";
			}
		}
	}

	public string PidText
	{
		get
		{
			try
			{
				if (IsRunning)
				{
					return _process.Id.ToString();
				}
			}
			catch
			{
			}
			return _lastPid?.ToString() ?? "--";
		}
	}

	public string UptimeText
	{
		get
		{
			if (!IsRunning)
			{
				return "运行时间：--";
			}
			try
			{
				return "运行时间：" + (DateTime.Now - _process.StartTime).ToString("dd\\.hh\\:mm\\:ss");
			}
			catch
			{
				return "运行时间：--";
			}
		}
	}

	public string? LastError => _lastError;

	public string DataDir
	{
		get
		{
			if (!string.IsNullOrWhiteSpace(_cfg.DataDir))
			{
				return _cfg.DataDir;
			}
			string baseDirectory = AppContext.BaseDirectory;
			string text = Path.Combine(baseDirectory, "data");
			string text2 = Environment.ProcessPath ?? "";
			if (text2.EndsWith("AListHelper.exe", StringComparison.OrdinalIgnoreCase) && !text2.StartsWith(baseDirectory, StringComparison.OrdinalIgnoreCase))
			{
				text = Path.Combine(Path.GetDirectoryName(text2) ?? baseDirectory, "data");
			}
			string result = Path.Combine(AppSettings.Dir, "data", IsAlist ? "alist" : "openlist");
			try
			{
				Directory.CreateDirectory(text);
				string path = Path.Combine(text, ".write-test");
				File.WriteAllText(path, "1");
				File.Delete(path);
				return text;
			}
			catch
			{
				return result;
			}
		}
	}

	public string LogDir
	{
		get
		{
			try
			{
				string text = Path.Combine(Path.GetDirectoryName(DataDir.TrimEnd(Path.DirectorySeparatorChar)) ?? AppContext.BaseDirectory, "logs");
				Directory.CreateDirectory(text);
				return text;
			}
			catch
			{
				string text2 = Path.Combine(AppSettings.Dir, "logs");
				try
				{
					Directory.CreateDirectory(text2);
				}
				catch
				{
				}
				return text2;
			}
		}
	}

	public string KernelLogPath => Path.Combine(LogDir, "kernel.log");

	public string SelectedExecutablePath
	{
		get
		{
			if (_cfg.UserPickedKernel && !string.IsNullOrWhiteSpace(_cfg.KernelPath) && File.Exists(_cfg.KernelPath))
			{
				return _cfg.KernelPath;
			}
			string text = (IsAlist ? _cfg.BuiltinAlistPath : _cfg.BuiltinOpenListPath);
			if (!string.IsNullOrWhiteSpace(text) && File.Exists(text))
			{
				return text;
			}
			return ChooseExecutable(_cfg, IsAlist);
		}
	}

	public string BuiltinExecutablePath => IsAlist ? _cfg.BuiltinAlistPath : _cfg.BuiltinOpenListPath;

	public static KernelProcess? Current { get; set; }

	public string BackupDir
	{
		get
		{
			string text = Path.Combine(AppSettings.Dir, "backups");
			Directory.CreateDirectory(text);
			return text;
		}
	}

	public event Action? StateChanged;

	public KernelProcess(AppSettings cfg)
	{
		_cfg = cfg;
	}

	private static string ChooseExecutable(AppSettings cfg, bool isAlist)
	{
		string text = (isAlist ? "alist" : "openlist") + ".exe";
		string baseDirectory = AppContext.BaseDirectory;
		List<string> list = new List<string>
		{
			Path.Combine(baseDirectory, text),
			Path.Combine(baseDirectory, "Kernels", text),
			Path.Combine(baseDirectory, "kernel", text),
			Path.Combine(baseDirectory, "kernel", isAlist ? "alist" : "openlist", text),
			Path.Combine(AppSettings.Dir, "kernels", text),
			Path.Combine(AppSettings.Dir, text)
		};
		if (!string.IsNullOrWhiteSpace(cfg.KernelPath))
		{
			list.Add(Path.Combine(Path.GetDirectoryName(cfg.KernelPath) ?? "", text));
		}
		foreach (string item in list)
		{
			if (File.Exists(item))
			{
				return item;
			}
		}
		try
		{
			string path = Path.Combine(AppSettings.Dir, "kernels");
			if (Directory.Exists(path))
			{
				string[] files = Directory.GetFiles(path, (isAlist ? "alist" : "openlist") + "-*.exe");
				int num = 0;
				if (num < files.Length)
				{
					return files[num];
				}
			}
		}
		catch
		{
		}
		return "";
	}

	public void RestoreKernelPathIfNeeded()
	{
		if (!_cfg.UserPickedKernel || string.IsNullOrWhiteSpace(_cfg.KernelPath) || !File.Exists(_cfg.KernelPath))
		{
			if (!_cfg.UserPickedKernel && !string.IsNullOrWhiteSpace(_cfg.KernelPath))
			{
				Log.Write("设置里的程序路径（" + _cfg.KernelPath + "）不再使用：改为内置内核");
				_cfg.KernelPath = "";
			}
			if (_cfg.UserPickedKernel)
			{
				_cfg.UserPickedKernel = false;
				_cfg.KernelPath = "";
			}
			SettingsStore.SaveIfDirty();
		}
	}

	public async Task<bool> StartAsync()
	{
		await _startGate.WaitAsync().ConfigureAwait(continueOnCapturedContext: false);
		try
		{
			return await StartCoreAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		finally
		{
			_startGate.Release();
		}
	}

	private async Task<bool> StartCoreAsync()
	{
		if (IsRunning)
		{
			return true;
		}
		_stopRequested = false;
		_lastError = null;
		string exe = SelectedExecutablePath;
		if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
		{
			_lastError = "内置 " + (_cfg.IsAlist() ? "AList" : "OpenList") + " 还没准备好。点「检查内核更新」会自动从 GitHub 下载安装；或者重启一次软件。";
			Log.Warn(_lastError);
			try
			{
				StateChanged?.Invoke();
			}
			catch
			{
			}
			return false;
		}
		try
		{
			Directory.CreateDirectory(DataDir);
			Directory.CreateDirectory(LogDir);
			ApplyLocalWebDavPlaybackOptimizations();
			for (int i = 0; i < 15; i++)
			{
				if (!IsPortOpenSync(_cfg.EffectivePort))
				{
					break;
				}
				await Task.Delay(200).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (IsPortOpenSync(_cfg.EffectivePort))
			{
				_lastError = null;
				_externalRunning = true;
				Log.Write($"端口 {_cfg.EffectivePort} 上已经有内核在运行（沿用，不重复启动、不清理任何进程）");
				try
				{
					StateChanged?.Invoke();
				}
				catch
				{
				}
				return true;
			}
			if (KillStaleKernelProcesses())
			{
				for (int j = 0; j < 25; j++)
				{
					if (!IsPortOpenSync(_cfg.EffectivePort))
					{
						break;
					}
					await Task.Delay(200).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			if (IsPortOpenSync(_cfg.EffectivePort))
			{
				_lastError = $"端口 {_cfg.EffectivePort} 已经被占用（可能是上次的内核还没退干净，或者别的软件在用）。" + "到「仪表盘 → 端口」换一个，例如 5250，会自动重启。";
				Log.Warn(_lastError);
				try
				{
					StateChanged?.Invoke();
				}
				catch
				{
				}
				return false;
			}
			_externalRunning = false;
			List<string> args = new List<string> { "server", "--data", DataDir };
			if (!string.IsNullOrWhiteSpace(_cfg.ExtraArguments))
			{
				args.AddRange(SplitArgs(_cfg.ExtraArguments));
			}
			string workDir = DataDir;
			EnsureAbsoluteConfigPaths();
			ProcessStartInfo psi = new ProcessStartInfo(exe)
			{
				WorkingDirectory = workDir,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = false,
				RedirectStandardError = false,
				RedirectStandardInput = false
			};
			foreach (string a in args)
			{
				psi.ArgumentList.Add(a);
			}
			psi.Environment["OPENLIST_PORT"] = _cfg.EffectivePort.ToString();
			psi.Environment["ALIST_PORT"] = _cfg.EffectivePort.ToString();
			psi.Environment["OPENLIST_SITE_URL"] = $"http://127.0.0.1:{_cfg.EffectivePort}";
			Process p = new Process
			{
				StartInfo = psi,
				EnableRaisingEvents = true
			};
			TaskCompletionSource<bool> ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			StringBuilder output = new StringBuilder();
			p.Exited += (object? _, EventArgs _) =>
			{
				lock (_gate)
				{
					_lastPid = p.Id;
				}
				string text = "";
				try
				{
					lock (_gate)
					{
						text = Tail(output.ToString(), 400);
					}
				}
				catch
				{
				}
				if (!_stopRequested)
				{
					_lastError = "内核意外退出：" + text;
					Log.Error(_lastError);
				}
				else
				{
					Log.Write("内核已按要求停止");
				}
				try
				{
					StateChanged?.Invoke();
				}
				catch
				{
				}
			};
			if (!p.Start())
			{
				_lastError = "内核进程启动失败";
				return false;
			}
			lock (_gate)
			{
				_passwordPrompted = false;
				_process = p;
				_lastPid = p.Id;
				_lastCpu = null;
				_lastError = null;
			}
			Log.Write($"内核已启动：{exe}（PID {p.Id}，端口 {_cfg.EffectivePort}，数据目录 {DataDir}）");
			DateTime deadline = DateTime.Now.AddSeconds(45.0);
			while (DateTime.Now < deadline && !p.HasExited)
			{
				if (await PortOpenAsync(_cfg.EffectivePort, 300).ConfigureAwait(continueOnCapturedContext: false))
				{
					Task.Run(async () =>
					{
						try
						{
							await EnsureAdminAsync(p).ConfigureAwait(continueOnCapturedContext: false);
						}
						catch
						{
						}
					});
					return true;
				}
				await Task.Delay(300).ConfigureAwait(continueOnCapturedContext: false);
			}
			if (p.HasExited)
			{
				string tail = Tail(output.ToString(), 600);
				string code = "";
				try
				{
					code = p.ExitCode.ToString();
				}
				catch
				{
				}
				_lastError = "内核启动后立即退出（退出码 " + code + "）：" + tail;
				if (tail.Contains("address already in use", StringComparison.OrdinalIgnoreCase) || tail.Contains("address already", StringComparison.OrdinalIgnoreCase))
				{
					_lastError = $"端口 {_cfg.EffectivePort} 被别的程序占用了，换个端口再启动（仪表盘 → 端口，例如 5250）。内核输出：{tail}";
				}
				lock (_gate)
				{
					_process = null;
				}
				Log.Error(_lastError);
				try
				{
					StateChanged?.Invoke();
				}
				catch
				{
				}
				return false;
			}
			Log.Warn("内核进程已拉起，但端口还没响应（可能启动较慢）");
			return true;
		}
		catch (Exception ex)
		{
			_lastError = "内核启动失败：" + ex.Message;
			Log.Error(_lastError);
			try
			{
				StateChanged?.Invoke();
			}
			catch
			{
			}
			return false;
		}
	}

	private bool AutoFilledPassword(string line)
	{
		lock (_gate)
		{
			if (_passwordPrompted)
			{
				return false;
			}
			bool flag = line.Contains("initial password", StringComparison.OrdinalIgnoreCase) || (line.Contains("password", StringComparison.OrdinalIgnoreCase) && (line.Contains("please enter", StringComparison.OrdinalIgnoreCase) || line.Contains("enter password", StringComparison.OrdinalIgnoreCase) || line.Contains("input", StringComparison.OrdinalIgnoreCase) || line.Contains("口令", StringComparison.Ordinal)) && !line.Contains("admin password", StringComparison.OrdinalIgnoreCase) && !line.Contains("random password", StringComparison.OrdinalIgnoreCase));
			if (flag)
			{
				_passwordPrompted = true;
			}
			return flag;
		}
	}

	public async Task<string> LoginWithAsync(string user, string pass, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			using HttpClient http = new HttpClient
			{
				Timeout = TimeSpan.FromSeconds(15L)
			};
			string body = JsonSerializer.Serialize(new
			{
				username = user,
				password = pass
			});
			using StringContent content = new StringContent(body, Encoding.UTF8, "application/json");
			using HttpResponseMessage resp = await http.PostAsync($"http://127.0.0.1:{_cfg.EffectivePort}/api/auth/login", content, ct).ConfigureAwait(continueOnCapturedContext: false);
			string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			if (text.Contains("\"token\""))
			{
				return "OK";
			}
			return "失败：" + Tail(text, 160);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			return "失败：" + ex2.Message;
		}
	}

	public async Task<string> VerifyLoginAsync(CancellationToken ct = default(CancellationToken))
	{
		if (DateTime.Now < _loginBlockedUntil)
		{
			return $"跳过（内核限流中，{_loginBlockedUntil:HH:mm:ss} 后再试）";
		}
		if (string.IsNullOrWhiteSpace(_cfg.LastKnownAdminPassword))
		{
			return "跳过（当前密码未知，输入新密码即可重设）";
		}
		try
		{
			using HttpClient http = new HttpClient
			{
				Timeout = TimeSpan.FromSeconds(10L)
			};
			string body = JsonSerializer.Serialize(new
			{
				username = _cfg.EffectiveAdminUser,
				password = _cfg.EffectiveAdminPass
			});
			using StringContent content = new StringContent(body, Encoding.UTF8, "application/json");
			using HttpResponseMessage resp = await http.PostAsync($"http://127.0.0.1:{_cfg.EffectivePort}/api/auth/login", content, ct).ConfigureAwait(continueOnCapturedContext: false);
			string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			if (text.Contains("\"token\""))
			{
				return "OK";
			}
			if (resp.StatusCode == HttpStatusCode.TooManyRequests || text.Contains("\"code\":429") || text.Contains("Too many unsuccessful"))
			{
				_loginBlockedUntil = DateTime.Now.AddMinutes(5.0);
				Log.Warn("内核安全限流（429）：5 分钟内不再自动尝试登录。网页请用你初始化时设的账号密码；App 里的密码记录已按数据库同步。");
				return "跳过（内核限流中）";
			}
			return "失败：" + Tail(text, 160);
		}
		catch (Exception ex)
		{
			return "失败：" + ex.Message;
		}
	}

	public (string Username, string Hash)? ReadAdminFromDb()
	{
		try
		{
			string text = Path.Combine(DataDir, "data.db");
			if (!File.Exists(text))
			{
				return null;
			}
			using SqliteConnection sqliteConnection = new SqliteConnection("Data Source=" + text + ";Mode=ReadOnly;Pooling=False;Default Timeout=3");
			sqliteConnection.Open();
			using SqliteCommand sqliteCommand = sqliteConnection.CreateCommand();
			sqliteCommand.CommandText = "SELECT username, COALESCE(pwd_hash,'') || '|' || COALESCE(salt,'')\n                                  FROM x_users\n                                 WHERE username <> 'guest' AND disabled = 0\n                                 ORDER BY CASE WHEN CAST(role AS INTEGER) = 2 THEN 0 ELSE 1 END, id\n                                 LIMIT 1";
			using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
			if (!sqliteDataReader.Read())
			{
				return null;
			}
			string text2 = (sqliteDataReader.IsDBNull(0) ? "" : sqliteDataReader.GetString(0));
			string item = (sqliteDataReader.IsDBNull(1) ? "" : sqliteDataReader.GetString(1));
			return string.IsNullOrWhiteSpace(text2) ? (((string, string)?)null) : new (string, string)?((text2, item));
		}
		catch
		{
			return null;
		}
	}

	public string? SyncAdminAccountFromDb()
	{
		(string, string)? tuple = ReadAdminFromDb();
		if (!tuple.HasValue)
		{
			return null;
		}
		(string, string) value = tuple.Value;
		string item = value.Item1;
		string item2 = value.Item2;
		List<string> list = new List<string>();
		if (!string.Equals(item, _cfg.LastKnownAdminUsername, StringComparison.Ordinal))
		{
			list.Add($"账号已按内核同步：「{_cfg.LastKnownAdminUsername}」→「{item}」");
			_cfg.LastKnownAdminUsername = item;
			_cfg.AdminUser = item;
			_cfg.LastKnownAdminPassword = "";
			_cfg.HasCustomAdminPassword = false;
			_cfg.KnownAdminHash = item2;
			_cfg.Save();
			return string.Join("；", list);
		}
		if (!string.IsNullOrEmpty(item2) && !string.Equals(item2, _cfg.KnownAdminHash, StringComparison.Ordinal))
		{
			_cfg.KnownAdminHash = item2;
			_cfg.Save();
		}
		return null;
	}

	public async Task<string> SetAdminAccountForBothAsync(string user, string pass)
	{
		return await SetAdminAccountAsync(user, pass).ConfigureAwait(continueOnCapturedContext: false);
	}

	public string DataDirFor(string kind)
	{
		if (!string.IsNullOrWhiteSpace(_cfg.DataDir))
		{
			return _cfg.DataDir;
		}
		string baseDirectory = AppContext.BaseDirectory;
		string text = Path.Combine(baseDirectory, "data");
		string text2 = Environment.ProcessPath ?? "";
		if (text2.EndsWith("AListHelper.exe", StringComparison.OrdinalIgnoreCase) && !text2.StartsWith(baseDirectory, StringComparison.OrdinalIgnoreCase))
		{
			text = Path.Combine(Path.GetDirectoryName(text2) ?? baseDirectory, "data");
		}
		try
		{
			Directory.CreateDirectory(text);
			return text;
		}
		catch
		{
			return Path.Combine(AppSettings.Dir, "data", kind);
		}
	}

	private static string Label(string kind)
	{
		return (kind == "alist") ? "AList" : "OpenList";
	}

	public async Task<string> EnsureAdminPasswordAsync()
	{
		return await SetAdminAccountAsync(_cfg.EffectiveAdminUser, _cfg.EffectiveAdminPass).ConfigureAwait(continueOnCapturedContext: false);
	}

	private string NormalizeAdminRows(string dbPath, string user, string pass)
	{
		using SqliteConnection sqliteConnection = new SqliteConnection("Data Source=" + dbPath + ";Pooling=False");
		sqliteConnection.Open();
		List<long> list = new List<long>();
		using (SqliteCommand sqliteCommand = sqliteConnection.CreateCommand())
		{
			sqliteCommand.CommandText = "SELECT id FROM x_users ORDER BY id";
			using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
			while (sqliteDataReader.Read())
			{
				list.Add(sqliteDataReader.GetInt64(0));
			}
		}
		if (list.Count == 0)
		{
			return "数据库里没有用户（网页会自己走初始化）";
		}
		string value = HashPassword(pass);
		using (SqliteTransaction sqliteTransaction = sqliteConnection.BeginTransaction())
		{
			long num = list[0];
			using (SqliteCommand sqliteCommand2 = sqliteConnection.CreateCommand())
			{
				sqliteCommand2.Transaction = sqliteTransaction;
				sqliteCommand2.CommandText = "UPDATE x_users SET username = username || '-old-' || id WHERE id <> $keep AND username = $u";
				sqliteCommand2.Parameters.AddWithValue("$keep", num);
				sqliteCommand2.Parameters.AddWithValue("$u", user);
				sqliteCommand2.ExecuteNonQuery();
			}
			using (SqliteCommand sqliteCommand3 = sqliteConnection.CreateCommand())
			{
				sqliteCommand3.Transaction = sqliteTransaction;
				sqliteCommand3.CommandText = "UPDATE x_users SET username = $u, password = $p, disabled = 0 WHERE id = $id";
				sqliteCommand3.Parameters.AddWithValue("$u", user);
				sqliteCommand3.Parameters.AddWithValue("$p", value);
				sqliteCommand3.Parameters.AddWithValue("$id", num);
				sqliteCommand3.ExecuteNonQuery();
			}
			using (SqliteCommand sqliteCommand4 = sqliteConnection.CreateCommand())
			{
				sqliteCommand4.Transaction = sqliteTransaction;
				sqliteCommand4.CommandText = "DELETE FROM x_users WHERE id <> $keep AND (username LIKE $old OR username = $u)";
				sqliteCommand4.Parameters.AddWithValue("$keep", num);
				sqliteCommand4.Parameters.AddWithValue("$old", user + "-old-%");
				sqliteCommand4.Parameters.AddWithValue("$u", user);
				sqliteCommand4.ExecuteNonQuery();
			}
			sqliteTransaction.Commit();
		}
		return $"已把管理员设为 {user}（原 {list.Count} 行用户已规整为 1 行）";
	}

	private static List<string> SplitArgs(string raw)
	{
		List<string> list = new List<string>();
		foreach (Match item in Regex.Matches(raw, "\"([^\"]*)\"|(\\S+)"))
		{
			list.Add(item.Groups[1].Success ? item.Groups[1].Value : item.Groups[2].Value);
		}
		return list;
	}

	private static string Tail(string s, int n)
	{
		string result;
		if (s.Length > n)
		{
			result = s.Substring(s.Length - n);
		}
		else
		{
			result = s;
		}
		return result;
	}

	public static async Task<bool> PortOpenAsync(int port, int timeoutMs)
	{
		try
		{
			using TcpClient client = new TcpClient();
			Task task = client.ConnectAsync("127.0.0.1", port);
			return await Task.WhenAny(task, Task.Delay(timeoutMs)).ConfigureAwait(continueOnCapturedContext: false) == task && client.Connected;
		}
		catch
		{
			return false;
		}
	}

	public void Stop()
	{
		_stopRequested = true;
		if (_externalRunning)
		{
			_externalRunning = false;
			if (StopBundledKernelProcesses())
			{
				for (int i = 0; i < 20; i++)
				{
					if (!IsPortOpenSync(_cfg.EffectivePort))
					{
						break;
					}
					Thread.Sleep(100);
				}
				Log.Write("已停止正在运行的内置内核（沿用的那一个）");
			}
			else
			{
				Log.Write("端口上的内核不在本程序的 kernels 目录里，不做处理");
			}
			try
			{
				StateChanged?.Invoke();
				return;
			}
			catch
			{
				return;
			}
		}
		Process process;
		lock (_gate)
		{
			process = _process;
		}
		if (process == null)
		{
			return;
		}
		try
		{
			if (!process.HasExited)
			{
				try
				{
					process.CloseMainWindow();
				}
				catch
				{
				}
				if (!process.WaitForExit(1500))
				{
					process.Kill(entireProcessTree: true);
					process.WaitForExit(5000);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("停止内核失败：" + ex.Message);
		}
		lock (_gate)
		{
			try
			{
				_lastPid = process.Id;
			}
			catch
			{
			}
			_process = null;
			_lastCpu = null;
		}
		for (int j = 0; j < 20; j++)
		{
			if (!IsPortOpenSync(_cfg.EffectivePort))
			{
				break;
			}
			Thread.Sleep(100);
		}
		if (IsPortOpenSync(_cfg.EffectivePort))
		{
			KillStaleKernelProcesses();
		}
		Log.Write("内核已停止");
		try
		{
			StateChanged?.Invoke();
		}
		catch
		{
		}
	}

	private void EnsureAbsoluteConfigPaths()
	{
		try
		{
			string path = Path.Combine(DataDir, "config.json");
			if (!File.Exists(path))
			{
				return;
			}
			string text = File.ReadAllText(path);
			if (string.IsNullOrWhiteSpace(text))
			{
				return;
			}
			using (JsonDocument.Parse(text))
			{
				JsonNode jsonNode = JsonNode.Parse(text);
				if (!(jsonNode is JsonObject jsonObject))
				{
					return;
				}
				bool flag = false;
				if (jsonObject["database"] is JsonObject jsonObject2 && jsonObject2["db_file"] is JsonValue jsonValue && jsonValue.TryGetValue<string>(out string value) && !string.IsNullOrWhiteSpace(value))
				{
					string text2 = Abs(value);
					if (text2 != value)
					{
						jsonObject2["db_file"] = text2;
						flag = true;
					}
				}
				if (jsonObject["temp_dir"] is JsonValue jsonValue2 && jsonValue2.TryGetValue<string>(out string value2) && !string.IsNullOrWhiteSpace(value2))
				{
					string text3 = Abs(value2);
					if (text3 != value2)
					{
						jsonObject["temp_dir"] = text3;
						flag = true;
					}
				}
				if (jsonObject["bleve_dir"] is JsonValue jsonValue3 && jsonValue3.TryGetValue<string>(out string value3) && !string.IsNullOrWhiteSpace(value3))
				{
					string text4 = Abs(value3);
					if (text4 != value3)
					{
						jsonObject["bleve_dir"] = text4;
						flag = true;
					}
				}
				if (jsonObject["log"] is JsonObject jsonObject3 && jsonObject3["name"] is JsonValue jsonValue4 && jsonValue4.TryGetValue<string>(out string value4) && !string.IsNullOrWhiteSpace(value4))
				{
					string text5 = Abs(value4);
					if (text5 != value4)
					{
						jsonObject3["name"] = text5;
						flag = true;
					}
				}
				if (jsonObject["scheme"] is JsonObject jsonObject4)
				{
					int effectivePort = _cfg.EffectivePort;
					if (jsonObject4["http_port"] is JsonValue jsonValue5 && jsonValue5.TryGetValue<int>(out var value5))
					{
						if (value5 != effectivePort)
						{
							jsonObject4["http_port"] = effectivePort;
							flag = true;
						}
					}
					else
					{
						jsonObject4["http_port"] = effectivePort;
						flag = true;
					}
					string text6 = (string.IsNullOrWhiteSpace(_cfg.BindAddress) ? "0.0.0.0" : _cfg.BindAddress.Trim());
					if (jsonObject4["address"] is JsonValue jsonValue6 && jsonValue6.TryGetValue<string>(out string value6))
					{
						if (!string.Equals(value6, text6, StringComparison.OrdinalIgnoreCase))
						{
							jsonObject4["address"] = text6;
							flag = true;
						}
					}
					else
					{
						jsonObject4["address"] = text6;
						flag = true;
					}
				}
				if (flag)
				{
					JsonSerializerOptions options = new JsonSerializerOptions
					{
						WriteIndented = true
					};
					File.WriteAllText(path, jsonObject.ToJsonString(options), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
					Log.Write("已对齐内核配置：相对路径改成绝对路径、端口/绑定地址跟程序设置一致");
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("改写内核配置路径失败（不影响启动）：" + ex.Message);
		}
		string Abs(string v)
		{
			return Path.IsPathRooted(v) ? v : Path.GetFullPath(Path.Combine(DataDir, v));
		}
	}

	private void NormalizeUserRoles(SqliteConnection conn)
	{
		if (!TableExists(conn, "x_users") || !HasColumn(conn, "x_users", "role"))
		{
			return;
		}
		List<(long, int)> list = new List<(long, int)>();
		using (SqliteCommand sqliteCommand = conn.CreateCommand())
		{
			sqliteCommand.CommandText = "SELECT id, role, typeof(role) FROM x_users";
			using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
			while (sqliteDataReader.Read())
			{
				long @int = sqliteDataReader.GetInt64(0);
				string text = (sqliteDataReader.IsDBNull(2) ? "" : sqliteDataReader.GetString(2));
				if (text == "integer")
				{
					continue;
				}
				int item = 1;
				try
				{
					if (!sqliteDataReader.IsDBNull(1))
					{
						object value = sqliteDataReader.GetValue(1);
						if (value is byte[] bytes)
						{
							item = ParseRoleText(Encoding.UTF8.GetString(bytes));
						}
						else
						{
							item = (int)((!(value is long num) || 1 == 0) ? ParseRoleText(Convert.ToString(value) ?? "") : num);
						}
					}
				}
				catch
				{
					item = 1;
				}
				list.Add((@int, item));
			}
		}
		if (list.Count == 0)
		{
			return;
		}
		foreach (var (num2, num3) in list)
		{
			using SqliteCommand sqliteCommand2 = conn.CreateCommand();
			sqliteCommand2.CommandText = "UPDATE x_users SET role = $r WHERE id = $i";
			sqliteCommand2.Parameters.AddWithValue("$r", num3);
			sqliteCommand2.Parameters.AddWithValue("$i", num2);
			sqliteCommand2.ExecuteNonQuery();
		}
		Log.Write($"已经把 {list.Count} 个用户的 role 从文本/BLOB 迁成整数（OpenList 4.x 只认整数，" + "这一步不做的话网页登录和 WebDAV 会一直 401）");
	}

	private void RepairInvalidPermissions(SqliteConnection conn)
	{
		if (!TableExists(conn, "x_users") || !HasColumn(conn, "x_users", "permission"))
		{
			return;
		}
		try
		{
			using SqliteCommand sqliteCommand = conn.CreateCommand();
			sqliteCommand.CommandText = "\nUPDATE x_users\n   SET permission = CASE WHEN CAST(role AS INTEGER) = 2 THEN 65535 ELSE 0 END\n WHERE permission IS NULL OR permission < 0";
			int num = sqliteCommand.ExecuteNonQuery();
			if (num > 0)
			{
				Log.Write($"已修复 {num} 个用户的 permission（旧版本写成了 -1，WebDAV 会当成无权限而 401）");
			}
		}
		catch (Exception ex)
		{
			Log.Warn("修复 permission 失败（不影响启动）：" + ex.Message);
		}
	}

	private static int ParseRoleText(string raw)
	{
		string text = (raw ?? "").Trim().Trim('"').Trim();
		text = text.Trim(new char[4] { '[', ']', ' ', '"' });
		int result;
		return (!int.TryParse(text, out result)) ? 1 : result;
	}

	private void ApplyLocalWebDavPlaybackOptimizations()
	{
		string text = Path.Combine(DataDir, "data.db");
		if (!File.Exists(text))
		{
			return;
		}
		try
		{
			using SqliteConnection sqliteConnection = new SqliteConnection("Data Source=" + text + ";Mode=ReadWrite;Pooling=False;Default Timeout=5");
			sqliteConnection.Open();
			NormalizeUserRoles(sqliteConnection);
			RepairInvalidPermissions(sqliteConnection);
			if (HasColumn(sqliteConnection, "x_storages", "driver") && HasColumn(sqliteConnection, "x_storages", "proxy_range"))
			{
				using SqliteCommand sqliteCommand = sqliteConnection.CreateCommand();
				sqliteCommand.CommandText = "UPDATE x_storages SET proxy_range = 1 WHERE lower(driver) IN ('quark','uc') AND (proxy_range IS NULL OR proxy_range = 0)";
				int num = sqliteCommand.ExecuteNonQuery();
				if (num > 0)
				{
					Log.Write($"已为 {num} 个夸克挂载启用 Range 代理（局域网拖动进度、长时间播放靠它）");
				}
			}
			if (!TableExists(sqliteConnection, "x_setting_items"))
			{
				return;
			}
			List<string> list = new List<string>();
			using (SqliteCommand sqliteCommand2 = sqliteConnection.CreateCommand())
			{
				sqliteCommand2.CommandText = "SELECT `key`, value FROM x_setting_items WHERE `key` IN ('link_expiration','sign_all')";
				using SqliteDataReader sqliteDataReader = sqliteCommand2.ExecuteReader();
				while (sqliteDataReader.Read())
				{
					string text2 = (sqliteDataReader.IsDBNull(0) ? "" : sqliteDataReader.GetString(0));
					string text3 = (sqliteDataReader.IsDBNull(1) ? "" : sqliteDataReader.GetString(1));
					if (text2 == "link_expiration")
					{
						if (text3 != "0")
						{
							using SqliteCommand sqliteCommand3 = sqliteConnection.CreateCommand();
							sqliteCommand3.CommandText = "UPDATE x_setting_items SET value='0' WHERE `key`='link_expiration'";
							sqliteCommand3.ExecuteNonQuery();
							list.Add("link_expiration " + text3 + "→0");
						}
					}
					else if (text2 == "sign_all" && !string.Equals(text3, "true", StringComparison.OrdinalIgnoreCase))
					{
						using SqliteCommand sqliteCommand4 = sqliteConnection.CreateCommand();
						sqliteCommand4.CommandText = "UPDATE x_setting_items SET value='true' WHERE `key`='sign_all'";
						sqliteCommand4.ExecuteNonQuery();
						list.Add("sign_all " + text3 + "→true");
					}
				}
			}
			if (list.Count > 0)
			{
				Log.Write("链接有效期已修正：" + string.Join("，", list));
			}
		}
		catch (Exception ex)
		{
			Log.Warn("启动前修库失败（不影响启动）：" + ex.Message);
		}
	}

	private bool StopBundledKernelProcesses()
	{
		bool result = false;
		try
		{
			int num = _process?.Id ?? (-1);
			string[] array = new string[4] { "openlist-builtin", "alist-builtin", "openlist", "alist" };
			foreach (string text in array)
			{
				Process[] processesByName = Process.GetProcessesByName(text);
				foreach (Process process in processesByName)
				{
					try
					{
						if (process.Id == num)
						{
							continue;
						}
						string text2 = "";
						try
						{
							text2 = process.MainModule?.FileName ?? "";
						}
						catch
						{
							goto end_IL_0066;
						}
						if (text2.Contains(Path.Combine("AListHelper", "kernels"), StringComparison.OrdinalIgnoreCase))
						{
							try
							{
								process.CloseMainWindow();
							}
							catch
							{
							}
							if (!process.WaitForExit(1200))
							{
								process.Kill(entireProcessTree: true);
								process.WaitForExit(4000);
							}
							result = true;
							Log.Write($"已结束内置内核进程：{text}（PID {process.Id}）");
						}
						end_IL_0066:;
					}
					catch (Exception ex)
					{
						Log.Warn("结束内置内核失败：" + ex.Message);
					}
					finally
					{
						try
						{
							process.Dispose();
						}
						catch
						{
						}
					}
				}
			}
		}
		catch (Exception ex2)
		{
			Log.Warn("查找内置内核进程失败：" + ex2.Message);
		}
		return result;
	}

	private static bool TableExists(SqliteConnection conn, string table)
	{
		using SqliteCommand sqliteCommand = conn.CreateCommand();
		sqliteCommand.CommandText = "SELECT 1 FROM sqlite_master WHERE type='table' AND name=$t LIMIT 1";
		sqliteCommand.Parameters.AddWithValue("$t", table);
		return sqliteCommand.ExecuteScalar() != null;
	}

	private static bool HasColumn(SqliteConnection conn, string table, string column)
	{
		try
		{
			using SqliteCommand sqliteCommand = conn.CreateCommand();
			sqliteCommand.CommandText = "PRAGMA table_info(" + table + ")";
			using SqliteDataReader sqliteDataReader = sqliteCommand.ExecuteReader();
			while (sqliteDataReader.Read())
			{
				if (!sqliteDataReader.IsDBNull(1) && string.Equals(sqliteDataReader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private bool KillStaleKernelProcesses()
	{
		bool result = false;
		try
		{
			int num = _process?.Id ?? (-1);
			string[] array = new string[4] { "alist-builtin", "openlist-builtin", "alist", "openlist" };
			foreach (string text in array)
			{
				Process[] processesByName = Process.GetProcessesByName(text);
				foreach (Process process in processesByName)
				{
					try
					{
						if (process.Id != num)
						{
							string text2 = process.MainModule?.FileName ?? "";
							if (text2.Contains(Path.Combine("AListHelper", "kernels"), StringComparison.OrdinalIgnoreCase))
							{
								process.Kill(entireProcessTree: true);
								process.WaitForExit(3000);
								result = true;
								Log.Write($"清理残留内核进程：{text}（PID {process.Id}）");
							}
						}
					}
					catch
					{
					}
					finally
					{
						process.Dispose();
					}
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("清理残留内核失败：" + ex.Message);
		}
		return result;
	}

	private async Task<bool> KernelRespondsAsync()
	{
		try
		{
			using HttpClient http = new HttpClient
			{
				Timeout = TimeSpan.FromSeconds(2L)
			};
			using HttpResponseMessage resp = await http.GetAsync($"http://127.0.0.1:{_cfg.EffectivePort}/api/public/settings").ConfigureAwait(continueOnCapturedContext: false);
			return resp.StatusCode < HttpStatusCode.InternalServerError;
		}
		catch
		{
			return false;
		}
	}

	private static bool IsPortOpenSync(int port)
	{
		try
		{
			using TcpClient tcpClient = new TcpClient();
			Task task = tcpClient.ConnectAsync("127.0.0.1", port);
			return task.Wait(200) && tcpClient.Connected;
		}
		catch
		{
			return false;
		}
	}

	public async Task<bool> RestartAsync()
	{
		Stop();
		await Task.Delay(800).ConfigureAwait(continueOnCapturedContext: false);
		return await StartAsync().ConfigureAwait(continueOnCapturedContext: false);
	}

	public async Task<string> SetAdminAccountAsync(string user, string pass)
	{
		user = (string.IsNullOrWhiteSpace(user) ? "admin" : user.Trim());
		if (string.IsNullOrWhiteSpace(pass))
		{
			return "新密码是空的：为了安全，不允许把管理员密码设成空";
		}
		(string Username, string Hash)? dbAdmin = ReadAdminFromDb();
		if (dbAdmin.HasValue && !string.Equals(dbAdmin.Value.Username, user, StringComparison.Ordinal))
		{
			Log.Write($"改密码的账号以内核为准：「{user}」→「{dbAdmin.Value.Username}」");
			user = dbAdmin.Value.Username;
			_cfg.LastKnownAdminUsername = user;
			_cfg.AdminUser = user;
			_cfg.Save();
		}
		string exe = SelectedExecutablePath;
		if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
		{
			return "找不到内核程序，无法改管理员：先确认「仪表盘」里内置内核已就绪";
		}
		List<string> notes = new List<string>();
		string dbPath = Path.Combine(DataDir, "data.db");
		bool httpDone = false;
		if (IsRunning || IsPortOpenSync(_cfg.EffectivePort))
		{
			string r = await UpdatePasswordOverHttpAsync(user, pass).ConfigureAwait(continueOnCapturedContext: false);
			notes.Add(r);
			Log.Write("改密码（HTTP）：" + r);
			httpDone = r.StartsWith("OK");
		}
		if (!httpDone)
		{
			bool wasRunning = IsRunning || IsPortOpenSync(_cfg.EffectivePort);
			if (wasRunning)
			{
				Stop();
				await Task.Delay(700).ConfigureAwait(continueOnCapturedContext: false);
			}
			string before = ReadHashFor(dbPath, user);
			string[][] variants = new string[3][]
			{
				new string[5] { "admin", "set", pass, "--data", DataDir },
				new string[5] { "--data", DataDir, "admin", "set", pass },
				new string[5] { "admin", "set", pass, "-data", DataDir }
			};
			bool cliWorked = false;
			string[][] array = variants;
			foreach (string[] args in array)
			{
				(bool Ok, string Output) tuple = await RunKernelCommandAsync(exe, args, 90).ConfigureAwait(continueOnCapturedContext: false);
				bool ok = tuple.Ok;
				string output = tuple.Output;
				string shown = string.Join(" ", args).Replace(pass, "******");
				Log.Write($"内核命令 [{shown}] → {(ok ? "成功" : "失败")}｜输出：{Tail(output, 240).Replace("\n", " ")}");
				if (ok)
				{
					string after = ReadHashFor(dbPath, user);
					if (after != before && after.Length > 0)
					{
						cliWorked = true;
						break;
					}
				}
			}
			notes.Add(cliWorked ? "已用内核命令设置密码" : "内核命令没生效，改用直接写库（sha256 双哈希，和内核算法一致）");
			if (!cliWorked)
			{
				string write = WriteAdminPasswordRow(dbPath, user, pass);
				notes.Add(write);
				Log.Write("直接写库结果：" + write);
			}
			if (wasRunning)
			{
				notes.Add((await StartAsync().ConfigureAwait(continueOnCapturedContext: false)) ? "内核已重启" : "内核重启失败");
			}
		}
		_cfg.LastKnownAdminUsername = user;
		_cfg.LastKnownAdminPassword = pass;
		_cfg.AdminUser = user;
		_cfg.AdminPass = "";
		_cfg.HasCustomAdminPassword = true;
		_cfg.KnownAdminHash = ReadHashFor(dbPath, user);
		_cfg.Save();
		if (!IsRunning && !IsPortOpenSync(_cfg.EffectivePort))
		{
			notes.Add("内核没在运行，启动后才能验证");
		}
		else
		{
			for (int j = 0; j < 40; j++)
			{
				if (IsPortOpenSync(_cfg.EffectivePort))
				{
					break;
				}
				await Task.Delay(300).ConfigureAwait(continueOnCapturedContext: false);
			}
			string verify = await LoginWithAsync(user, pass).ConfigureAwait(continueOnCapturedContext: false);
			notes.Add(verify.StartsWith("OK") ? ("登录验证：OK（" + user + " 已能用新密码登录）") : ("登录验证失败：" + verify));
			if (!verify.StartsWith("OK"))
			{
				notes.Add("密码可能没写进你用的那个账号：确认仪表盘上的账号，或到网页后台改一次");
			}
		}
		return string.Join("；", notes);
	}

	private async Task<string> UpdatePasswordOverHttpAsync(string user, string newPass)
	{
		string root = $"http://127.0.0.1:{_cfg.EffectivePort}";
		try
		{
			using HttpClient http = new HttpClient
			{
				Timeout = TimeSpan.FromSeconds(20L)
			};
			string realUser = ReadAdminFromDb()?.Username;
			if (string.IsNullOrWhiteSpace(realUser))
			{
				realUser = user;
			}
			List<(string User, string Pass)> candidates = new List<(string, string)>();
			Add(realUser, _cfg.LastKnownAdminPassword);
			Add(realUser, _cfg.EffectiveAdminPass);
			Add(realUser, "admin");
			Add(user, _cfg.LastKnownAdminPassword);
			Add(user, "admin");
			Add("admin", _cfg.LastKnownAdminPassword);
			Add("admin", "admin");
			string token = null;
			string lastError = "";
			foreach (var (u, p) in candidates)
			{
				try
				{
					string body = JsonSerializer.Serialize(new
					{
						username = u,
						password = p
					});
					JsonElement c;
					JsonElement d;
					JsonElement t;
					JsonElement m;
					using (StringContent content = new StringContent(body, Encoding.UTF8, "application/json"))
					{
						using HttpResponseMessage resp = await http.PostAsync(root + "/api/auth/login", content).ConfigureAwait(continueOnCapturedContext: false);
						using JsonDocument doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false));
						JsonElement rootEl = doc.RootElement;
						int code = ((rootEl.TryGetProperty("code", out c) && c.TryGetInt32(out var ci)) ? ci : (-1));
						if (code != 200 || !rootEl.TryGetProperty("data", out d) || !d.TryGetProperty("token", out t))
						{
							goto IL_04cd;
						}
						token = t.GetString();
						if (string.IsNullOrEmpty(token))
						{
							goto IL_04cd;
						}
						Log.Write($"改密码：用账号「{u}」登录成功，准备写入「{realUser}」");
						goto end_IL_0213;
						IL_04cd:
						lastError = (rootEl.TryGetProperty("message", out m) ? (m.GetString() ?? "") : "登录失败");
					}
					c = default;
					d = default;
					t = default;
					m = default;
					continue;
					end_IL_0213:;
				}
				catch (Exception ex)
				{
					Exception ex2 = ex;
					lastError = ex2.Message;
					continue;
				}
				break;
			}
			if (string.IsNullOrEmpty(token))
			{
				return "HTTP 改密码失败：用记着的密码登不进内核（" + lastError + "），改走本地写库";
			}
			string updateBody = JsonSerializer.Serialize(new
			{
				username = realUser,
				password = newPass
			});
			using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, root + "/api/me/update")
			{
				Content = new StringContent(updateBody, Encoding.UTF8, "application/json")
			})
			{
				req.Headers.TryAddWithoutValidation("Authorization", token);
				using HttpResponseMessage up = await http.SendAsync(req).ConfigureAwait(continueOnCapturedContext: false);
				string upText = await up.Content.ReadAsStringAsync().ConfigureAwait(continueOnCapturedContext: false);
				try
				{
					using JsonDocument doc2 = JsonDocument.Parse(upText);
					JsonElement e = doc2.RootElement;
					int code2 = ((e.TryGetProperty("code", out var c2) && c2.TryGetInt32(out var ci2)) ? ci2 : (-1));
					if (code2 == 200)
					{
						return "OK：已通过内核接口改好（立刻生效，不需要重启）";
					}
					string msg = (e.TryGetProperty("message", out var m2) ? (m2.GetString() ?? "") : upText);
					return "HTTP 改密码失败：" + msg;
				}
				catch
				{
					return "HTTP 改密码失败：" + Tail(upText, 160);
				}
			}
			void Add(string text, string text2)
			{
				if (!string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(text2) && !candidates.Contains((text, text2)))
				{
					candidates.Add((text, text2));
				}
			}
		}
		catch (Exception ex)
		{
			Exception ex3 = ex;
			return "HTTP 改密码失败：" + ex3.Message;
		}
	}

	private string ReadHashFor(string dbPath, string user)
	{
		try
		{
			if (!File.Exists(dbPath))
			{
				return "";
			}
			SqliteConnection conn = new SqliteConnection("Data Source=" + dbPath + ";Pooling=False");
			try
			{
				conn.Open();
				string text = Query("SELECT COALESCE(pwd_hash, '') || '|' || COALESCE(salt, '') FROM x_users WHERE username = $u COLLATE NOCASE ORDER BY id LIMIT 1");
				if (text.Replace("|", "").Trim().Length > 0)
				{
					return text;
				}
				string text2 = Query("SELECT COALESCE(pwd_hash, '') || '|' || COALESCE(salt, '') FROM x_users WHERE username <> 'guest' ORDER BY role DESC, id LIMIT 1");
				if (text2.Replace("|", "").Trim().Length > 0)
				{
					return text2;
				}
				return Query("SELECT COALESCE(password, '') FROM x_users WHERE username <> 'guest' ORDER BY role DESC, id LIMIT 1");
			}
			finally
			{
				if (conn != null)
				{
					((IDisposable)conn).Dispose();
				}
			}
			string Query(string sql)
			{
				using SqliteCommand sqliteCommand = conn.CreateCommand();
				sqliteCommand.CommandText = sql;
				sqliteCommand.Parameters.AddWithValue("$u", user);
				object obj2 = sqliteCommand.ExecuteScalar();
				return (obj2 == null || obj2 == DBNull.Value) ? "" : (obj2.ToString() ?? "");
			}
		}
		catch
		{
			return "";
		}
	}

	private string WriteAdminPasswordRow(string dbPath, string user, string pass)
	{
		KernelPassword.Result result = KernelPassword.SetPassword(dbPath, user, pass);
		Log.Write("直接写库：" + result.Message);
		return result.Message;
	}

	private async Task<(bool Ok, string Output)> RunKernelCommandAsync(string exe, string[] args, int timeoutSeconds)
	{
		try
		{
			ProcessStartInfo psi = new ProcessStartInfo(exe)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8,
				WorkingDirectory = DataDir
			};
			foreach (string a in args)
			{
				psi.ArgumentList.Add(a);
			}
			using Process p = Process.Start(psi);
			if (p == null)
			{
				return (Ok: false, Output: "进程没起来");
			}
			Task<string> outTask = p.StandardOutput.ReadToEndAsync();
			Task<string> errTask = p.StandardError.ReadToEndAsync();
			if (await Task.WhenAny(p.WaitForExitAsync(), Task.Delay(TimeSpan.FromSeconds(timeoutSeconds))).ConfigureAwait(continueOnCapturedContext: false) != p.WaitForExitAsync())
			{
				try
				{
					p.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return (Ok: false, Output: "命令超时");
			}
			return new ValueTuple<bool, string>(item2: (await outTask.ConfigureAwait(continueOnCapturedContext: false) + await errTask.ConfigureAwait(continueOnCapturedContext: false)).Trim(), item1: p.ExitCode == 0);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			return (Ok: false, Output: ex2.Message);
		}
	}

	private async Task<bool> TryRunAsync(string exe, string[] args, int timeoutSeconds)
	{
		try
		{
			ProcessStartInfo psi = new ProcessStartInfo(exe)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				WorkingDirectory = DataDir
			};
			foreach (string a in args)
			{
				psi.ArgumentList.Add(a);
			}
			using Process p = Process.Start(psi);
			if (p == null)
			{
				return false;
			}
			if (await Task.WhenAny(p.WaitForExitAsync(), Task.Delay(TimeSpan.FromSeconds(timeoutSeconds))).ConfigureAwait(continueOnCapturedContext: false) != p.WaitForExitAsync())
			{
				try
				{
					p.Kill(entireProcessTree: true);
				}
				catch
				{
				}
				return false;
			}
			return p.ExitCode == 0;
		}
		catch
		{
			return false;
		}
	}

	public static string HashPassword(string password)
	{
		return Bcrypt.HashPassword(password);
	}

	private bool UpdateUserRow(string dbPath, string user, string hash)
	{
		try
		{
			using SqliteConnection sqliteConnection = new SqliteConnection("Data Source=" + dbPath + ";Pooling=False");
			sqliteConnection.Open();
			using SqliteCommand sqliteCommand = sqliteConnection.CreateCommand();
			sqliteCommand.CommandText = "UPDATE x_users SET password = $p, disabled = 0 WHERE username = $u";
			sqliteCommand.Parameters.AddWithValue("$p", hash);
			sqliteCommand.Parameters.AddWithValue("$u", user);
			if (sqliteCommand.ExecuteNonQuery() > 0)
			{
				return true;
			}
			using SqliteCommand sqliteCommand2 = sqliteConnection.CreateCommand();
			sqliteCommand2.CommandText = "UPDATE x_users SET password = $p, disabled = 0 WHERE id = (SELECT id FROM x_users WHERE username <> 'guest' ORDER BY role DESC, id LIMIT 1)";
			sqliteCommand2.Parameters.AddWithValue("$p", hash);
			return sqliteCommand2.ExecuteNonQuery() > 0;
		}
		catch
		{
			return false;
		}
	}

	private async Task EnsureAdminAsync(Process p)
	{
		try
		{
			await Task.Yield();
			string dbPath = Path.Combine(DataDir, "data.db");
			if (!File.Exists(dbPath))
			{
				return;
			}
			bool hasAdmin = false;
			string realUser = "";
			string realHash = "";
			try
			{
				using SqliteConnection conn = new SqliteConnection("Data Source=" + dbPath + ";Pooling=False");
				conn.Open();
				using (SqliteCommand cmd = conn.CreateCommand())
				{
					cmd.CommandText = "SELECT COUNT(1) FROM x_users WHERE username <> 'guest'";
					hasAdmin = Convert.ToInt64(cmd.ExecuteScalar() ?? ((object)0L)) > 0;
				}
				if (hasAdmin)
				{
					using SqliteCommand cmd2 = conn.CreateCommand();
					cmd2.CommandText = "SELECT username, COALESCE(pwd_hash,'') || '|' || COALESCE(salt,'') FROM x_users WHERE username <> 'guest' ORDER BY disabled ASC, role DESC, id ASC LIMIT 1";
					using SqliteDataReader r = cmd2.ExecuteReader();
					if (r.Read())
					{
						realUser = (r.IsDBNull(0) ? "" : r.GetString(0));
						realHash = (r.IsDBNull(1) ? "" : r.GetString(1));
					}
				}
			}
			catch
			{
				return;
			}
			if (!hasAdmin)
			{
				string user = (string.IsNullOrWhiteSpace(_cfg.EffectiveAdminUser) ? "admin" : _cfg.EffectiveAdminUser);
				string pass = (string.IsNullOrWhiteSpace(_cfg.EffectiveAdminPass) ? "admin" : _cfg.EffectiveAdminPass);
				KernelPassword.Result result = KernelPassword.SetPassword(dbPath, user, pass);
				Log.Write("首次启动初始化管理员：" + result.Message);
				if (result.Ok)
				{
					_cfg.LastKnownAdminUsername = result.Username;
					_cfg.LastKnownAdminPassword = pass;
					_cfg.AdminUser = result.Username;
					_cfg.AdminPass = pass;
					_cfg.KnownAdminHash = ReadHashFor(dbPath, result.Username);
					_cfg.Save();
				}
				return;
			}
			if (!string.IsNullOrEmpty(realUser) && !string.Equals(realUser, _cfg.EffectiveAdminUser, StringComparison.Ordinal))
			{
				Log.Write($"账号以数据库为准：「{_cfg.EffectiveAdminUser}」→「{realUser}」");
				_cfg.LastKnownAdminUsername = realUser;
				_cfg.AdminUser = realUser;
				_cfg.Save();
			}
			if (!string.IsNullOrEmpty(realHash) && !string.Equals(realHash, _cfg.KnownAdminHash, StringComparison.Ordinal))
			{
				Log.Write("检测到内核密码在网页里被改过，更新本地记录（不再用旧密码重试）");
				_cfg.KnownAdminHash = realHash;
				_cfg.HasCustomAdminPassword = true;
				_cfg.Save();
			}
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Log.Warn("初始化管理员失败：" + ex2.Message);
		}
	}

	public string ReadAdminHash()
	{
		try
		{
			string text = Path.Combine(DataDir, "data.db");
			if (!File.Exists(text))
			{
				return "";
			}
			using SqliteConnection sqliteConnection = new SqliteConnection("Data Source=" + text + ";Pooling=False");
			sqliteConnection.Open();
			using SqliteCommand sqliteCommand = sqliteConnection.CreateCommand();
			sqliteCommand.CommandText = "SELECT password FROM x_users WHERE username = $u ORDER BY id LIMIT 1";
			sqliteCommand.Parameters.AddWithValue("$u", _cfg.EffectiveAdminUser);
			object obj = sqliteCommand.ExecuteScalar();
			return (obj == null || obj == DBNull.Value) ? "" : (obj.ToString() ?? "");
		}
		catch
		{
			return "";
		}
	}

	public async Task<KernelDetectedInfo> DetectAsync(CancellationToken ct = default(CancellationToken))
	{
		KernelDetectedInfo info = new KernelDetectedInfo();
		try
		{
			string dbPath = Path.Combine(DataDir, "data.db");
			if (File.Exists(dbPath))
			{
				using SqliteConnection conn = new SqliteConnection("Data Source=" + dbPath + ";Mode=ReadOnly;Cache=Shared;Default Timeout=1");
				conn.Open();
				ct.ThrowIfCancellationRequested();
				List<(long Id, string User, long Role, bool Disabled, string Hash)> rows = new List<(long, string, long, bool, string)>();
				try
				{
					using SqliteCommand cmd = conn.CreateCommand();
					cmd.CommandText = "SELECT id, username, role, disabled, COALESCE(pwd_hash,'') || '|' || COALESCE(salt,'') FROM x_users ORDER BY id";
					using SqliteDataReader r = cmd.ExecuteReader();
					while (r.Read())
					{
						rows.Add((r.GetInt64(0), r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? 0 : r.GetInt64(2), !r.IsDBNull(3) && r.GetInt64(3) != 0, r.IsDBNull(4) ? "" : r.GetString(4)));
					}
				}
				catch
				{
					using SqliteCommand cmd2 = conn.CreateCommand();
					cmd2.CommandText = "SELECT id, username, password FROM x_users ORDER BY id";
					using SqliteDataReader r2 = cmd2.ExecuteReader();
					while (r2.Read())
					{
						rows.Add((r2.GetInt64(0), r2.IsDBNull(1) ? "" : r2.GetString(1), 0L, false, r2.IsDBNull(2) ? "" : r2.GetString(2)));
					}
				}
				info.UserCount = rows.Count;
				(long Id, string User, long Role, bool Disabled, string Hash)? admin = PickAdmin(rows);
				if (admin.HasValue)
				{
					info.Username = admin.Value.User;
					info.Role = admin.Value.Role;
					info.Disabled = admin.Value.Disabled;
					info.PasswordHash = admin.Value.Hash;
				}
			}
		}
		catch (OperationCanceledException)
		{
			Log.Warn("读取内核账号超时（内核正忙），下次再试");
			return info;
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Log.Warn("读取内核账号失败（内核可能正在写库，稍后自动重试）：" + ex3.Message);
		}
		try
		{
			string exe = SelectedExecutablePath;
			if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
			{
				string version = (TryGetVersion(exe, out string v) ? v : "");
				if (version.Length == 0)
				{
					version = await TryRunAsyncCapture(exe, new string[1] { "version" }, 10).ConfigureAwait(continueOnCapturedContext: false);
				}
				info.Version = (version ?? "").Trim();
			}
		}
		catch
		{
		}
		info.Hint = "这里显示的是内核数据库里的管理员账号（网页后台用同一组账号密码；guest 之类内置账号不会被同步）。";
		await Task.CompletedTask.ConfigureAwait(continueOnCapturedContext: false);
		return info;
	}

	private static (long Id, string User, long Role, bool Disabled, string Hash)? PickAdmin(List<(long Id, string User, long Role, bool Disabled, string Hash)> rows)
	{
		if (rows.Count == 0)
		{
			return null;
		}
		List<(long, string, long, bool, string)> list = rows.Where(((long Id, string User, long Role, bool Disabled, string Hash) r) => !r.Disabled && !string.IsNullOrWhiteSpace(r.User) && !string.Equals(r.User, "guest", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count == 0)
		{
			list = rows.Where(((long Id, string User, long Role, bool Disabled, string Hash) r) => !string.Equals(r.User, "guest", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(r.User)).ToList();
		}
		if (list.Count == 0)
		{
			return null;
		}
		long topRole = list.Max(((long Id, string User, long Role, bool Disabled, string Hash) r) => r.Role);
		List<(long, string, long, bool, string)> source = list.Where(((long Id, string User, long Role, bool Disabled, string Hash) r) => r.Role == topRole).ToList();
		(long, string, long, bool, string) tuple = source.FirstOrDefault(((long Id, string User, long Role, bool Disabled, string Hash) r) => string.Equals(r.User, "admin", StringComparison.OrdinalIgnoreCase));
		return (tuple.Item2 != null) ? tuple : source.OrderBy(((long Id, string User, long Role, bool Disabled, string Hash) r) => r.Id).First();
	}

	private static bool TryGetVersion(string exe, out string version)
	{
		try
		{
			FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(exe);
			version = versionInfo.ProductVersion ?? versionInfo.FileVersion ?? "";
			return version.Length > 0;
		}
		catch
		{
			version = "";
			return false;
		}
	}

	private async Task<string> TryRunAsyncCapture(string exe, string[] args, int timeoutSeconds)
	{
		try
		{
			ProcessStartInfo psi = new ProcessStartInfo(exe)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				WorkingDirectory = DataDir
			};
			foreach (string a in args)
			{
				psi.ArgumentList.Add(a);
			}
			using Process p = Process.Start(psi);
			if (p == null)
			{
				return "";
			}
			string text = await p.StandardOutput.ReadToEndAsync().ConfigureAwait(continueOnCapturedContext: false);
			if (await Task.WhenAny(p.WaitForExitAsync(), Task.Delay(TimeSpan.FromSeconds(timeoutSeconds))).ConfigureAwait(continueOnCapturedContext: false) != p.WaitForExitAsync())
			{
				try
				{
					p.Kill(entireProcessTree: true);
				}
				catch
				{
				}
			}
			return (from l in text.Split('\n')
				select l.Trim()).FirstOrDefault((string l) => l.Length > 0) ?? "";
		}
		catch
		{
			return "";
		}
	}

	public void BackupConfig(out string message)
	{
		try
		{
			string text = Path.Combine(BackupDir, $"配置备份-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
			if (File.Exists(text))
			{
				File.Delete(text);
			}
			using (FileStream stream = new FileStream(text, FileMode.CreateNew))
			{
				using ZipArchive zipArchive = new ZipArchive(stream, ZipArchiveMode.Create);
				string dataDir = DataDir;
				if (Directory.Exists(dataDir))
				{
					foreach (string item in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
					{
						string relativePath = Path.GetRelativePath(dataDir, item);
						if (relativePath.EndsWith("-wal", StringComparison.OrdinalIgnoreCase) || relativePath.EndsWith("-shm", StringComparison.OrdinalIgnoreCase))
						{
							continue;
						}
						ZipArchiveEntry zipArchiveEntry = zipArchive.CreateEntry(Path.Combine("data", relativePath).Replace('\\', '/'), CompressionLevel.Optimal);
						using Stream destination = zipArchiveEntry.Open();
						using FileStream fileStream = File.OpenRead(item);
						fileStream.CopyTo(destination);
					}
				}
				string path = Path.Combine(DataDir, "config.json");
				if (File.Exists(path))
				{
					ZipArchiveEntry zipArchiveEntry2 = zipArchive.CreateEntry("config.json", CompressionLevel.Optimal);
					using Stream destination2 = zipArchiveEntry2.Open();
					using FileStream fileStream2 = File.OpenRead(path);
					fileStream2.CopyTo(destination2);
				}
				ZipArchiveEntry zipArchiveEntry3 = zipArchive.CreateEntry("backup-info.txt");
				using StreamWriter streamWriter = new StreamWriter(zipArchiveEntry3.Open(), Encoding.UTF8);
				streamWriter.WriteLine("内核：" + ExeDisplayName);
				streamWriter.WriteLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
				streamWriter.WriteLine("数据目录：" + DataDir);
				streamWriter.WriteLine($"端口：{_cfg.EffectivePort}");
			}
			message = "配置已备份到：\n" + text;
			Log.Write("配置备份：" + text);
		}
		catch (Exception ex)
		{
			message = "备份失败：" + ex.Message;
			Log.Warn(message);
		}
	}

	public void RestoreConfig(out string message)
	{
		try
		{
			FileInfo fileInfo = (Directory.Exists(BackupDir) ? (from f in new DirectoryInfo(BackupDir).GetFiles("*.zip")
				orderby f.LastWriteTime descending
				select f).FirstOrDefault() : null);
			if (fileInfo == null)
			{
				message = "还没有备份文件（先点「配置备份」）";
				return;
			}
			bool isRunning = IsRunning;
			if (isRunning)
			{
				Stop();
			}
			string dataDir = DataDir;
			Directory.CreateDirectory(dataDir);
			string path = Path.Combine(BackupDir, $"恢复前-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
			if (!Directory.Exists(dataDir) || Directory.EnumerateFiles(dataDir).Any())
			{
				using FileStream stream = new FileStream(path, FileMode.CreateNew);
				using ZipArchive zipArchive = new ZipArchive(stream, ZipArchiveMode.Create);
				foreach (string item in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
				{
					string relativePath = Path.GetRelativePath(dataDir, item);
					if (relativePath.EndsWith("-wal", StringComparison.OrdinalIgnoreCase) || relativePath.EndsWith("-shm", StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					ZipArchiveEntry zipArchiveEntry = zipArchive.CreateEntry(Path.Combine("data", relativePath).Replace('\\', '/'));
					using Stream destination = zipArchiveEntry.Open();
					using FileStream fileStream = File.OpenRead(item);
					fileStream.CopyTo(destination);
				}
			}
			using (FileStream stream2 = File.OpenRead(fileInfo.FullName))
			{
				using ZipArchive zipArchive2 = new ZipArchive(stream2, ZipArchiveMode.Read);
				foreach (ZipArchiveEntry entry in zipArchive2.Entries)
				{
					string text = (string.IsNullOrEmpty(entry.Name) ? null : Path.Combine(dataDir, entry.FullName.Replace('/', Path.DirectorySeparatorChar).Replace("data" + Path.DirectorySeparatorChar, "", StringComparison.Ordinal)));
					if (text != null)
					{
						Directory.CreateDirectory(Path.GetDirectoryName(text));
						entry.ExtractToFile(text, overwrite: true);
					}
				}
			}
			message = $"已从「{fileInfo.Name}」恢复配置（恢复前的数据另存为 {Path.GetFileName(path)}）";
			Log.Write(message);
			if (isRunning)
			{
				StartAsync();
			}
		}
		catch (Exception ex)
		{
			message = "恢复失败：" + ex.Message;
			Log.Warn(message);
		}
	}

	public string TailKernelLog(int lines = 200)
	{
		try
		{
			if (!File.Exists(KernelLogPath))
			{
				return "";
			}
			string[] array = File.ReadAllLines(KernelLogPath);
			return string.Join(Environment.NewLine, array.Skip(Math.Max(0, array.Length - lines)));
		}
		catch (Exception ex)
		{
			return "读取失败：" + ex.Message;
		}
	}
}
