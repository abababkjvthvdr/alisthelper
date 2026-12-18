using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using AListHelper.Views;
using Microsoft.Win32;

namespace AListHelper;

public static class AppServices
{
	private static readonly object Gate = new object();

	private static ResourceStore? _store;

	private static TransferService? _transfer;

	private static KernelProcess? _kernel;

	private static WatchScheduler? _watch;

	private static RenameFeature? _rename;

	private static TmdbService? _tmdb;

	private static JudgeService? _judge;

	private static RecommendService? _recommend;

	private static DispatcherTimer? _persistTimer;

	private static MainWindow? _main;

	private static HubWindow? _hub;

	private static EventWaitHandle? _showEvent;

	public static Action? MainSearchFocus;

	private static QuarkQrService? _qr;

	private static Tray? _tray;

	private static DispatcherTimer? _kernelWatch;

	private static int _kernelPortFails;

	private static RenameWindow? _renameWindow;

	public static AppSettings Settings => SettingsStore.Current;

	public static ResourceStore Store => Lazy(ref _store, () => ResourceStore.Shared);

	public static TransferService Transfer => Lazy(ref _transfer, () => new TransferService(Settings));

	public static KernelProcess AList => Lazy(ref _kernel, () => new KernelProcess(Settings));

	public static WatchScheduler Watch => Lazy(ref _watch, () => new WatchScheduler(Settings, Store, Transfer));

	public static RenameFeature Rename => Lazy(ref _rename, () => new RenameFeature(Settings));

	public static TmdbService Tmdb => Lazy(ref _tmdb, () => new TmdbService(Settings));

	public static JudgeService Judge => Lazy(ref _judge, () => new JudgeService(Settings));

	public static RecommendService Recommend => Lazy(ref _recommend, () => new RecommendService(Settings, Tmdb));

	public static QuarkQrService QuarkQr => Lazy(ref _qr, () => new QuarkQrService());

	public static string AlistVersionText
	{
		get
		{
			string installedAlistVersion = Settings.InstalledAlistVersion;
			return string.IsNullOrWhiteSpace(installedAlistVersion) ? "3.66.0" : installedAlistVersion.TrimStart(new char[2] { 'v', 'V' });
		}
	}

	public static string OpenListVersionText
	{
		get
		{
			string installedOpenListVersion = Settings.InstalledOpenListVersion;
			return string.IsNullOrWhiteSpace(installedOpenListVersion) ? "4.2.9" : installedOpenListVersion.TrimStart(new char[2] { 'v', 'V' });
		}
	}

	public static string KernelVersionsText => "AList " + AlistVersionText + " / OpenList " + OpenListVersionText;

	public static string LastKernelCheckText { get; set; } = "每天会自动检查一次 GitHub 更新；有新版会自己下载安装，不用手动添加文件。";

	public static string KernelsDir
	{
		get
		{
			string text = Path.Combine(AppSettings.Dir, "kernels");
			try
			{
				Directory.CreateDirectory(text);
			}
			catch
			{
			}
			return text;
		}
	}

	public static string BundledKernelDir => Path.Combine(AppContext.BaseDirectory, "Kernels");

	public static bool UserStoppedKernel { get; private set; }

	public static string LastConnectionResult { get; private set; } = "";

	public static event Action<string>? SearchRequested;

	public static event Action<string>? Toast;

	public static event Action? SettingsChanged;

	public static event Action<string>? ConnectionResultChanged;

	public static void SaveSettings()
	{
		try
		{
			SettingsStore.Save();
		}
		catch (Exception ex)
		{
			Log.Warn("保存设置失败：" + ex.Message);
		}
	}

	internal static void RaiseSettingsChanged()
	{
		try
		{
			SettingsChanged?.Invoke();
		}
		catch
		{
		}
	}

	public static Task<List<SearchResult>> SearchAllAsync(string keyword, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return SearchSites.SearchAllAsync(keyword, progress, ct);
	}

	public static async Task RestartServer()
	{
		try
		{
			await AList.RestartAsync();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Log.Error("重启内核失败：" + ex2);
			Dialog.Error(_main, "重启失败", ex2.Message);
		}
	}

	private static T Lazy<T>(ref T? slot, Func<T> factory) where T : class
	{
		if (slot != null)
		{
			return slot;
		}
		lock (Gate)
		{
			return slot ?? (slot = factory());
		}
	}

	public static void EnsureBundledKernels(bool refreshPaths = true)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string[] array = new string[2] { "alist", "openlist" };
		foreach (string text in array)
		{
			try
			{
				string value = ExtractKernel(text, quiet: true);
				if (!string.IsNullOrEmpty(value))
				{
					dictionary[text] = value;
				}
				else
				{
					Log.Warn("内置内核 " + text + " 没能从 exe 里取出来");
				}
			}
			catch (Exception ex)
			{
				Log.Warn("准备内置内核 " + text + " 失败：" + ex.Message);
			}
		}
		if (!refreshPaths)
		{
			return;
		}
		AppSettings settings = Settings;
		if (!settings.UserPickedKernel)
		{
			if (dictionary.TryGetValue("alist", out var value2))
			{
				settings.BuiltinAlistPath = value2;
			}
			if (dictionary.TryGetValue("openlist", out var value3))
			{
				settings.BuiltinOpenListPath = value3;
			}
		}
		SettingsStore.SaveIfDirty();
	}

	public static string? ExtractKernel(string kind, bool quiet = false)
	{
		string exeName = kind + ".exe";
		AppSettings settings = Settings;
		string text = ((kind == "alist") ? settings.BuiltinAlistPath : settings.BuiltinOpenListPath);
		if (!string.IsNullOrWhiteSpace(text) && File.Exists(text) && new FileInfo(text).Length > 1048576)
		{
			return text;
		}
		string text2 = Path.Combine(KernelsDir, kind + "-" + BundledKernelVersion(kind) + ".exe");
		string text3 = Path.Combine(AppContext.BaseDirectory, "Kernels", exeName);
		if (File.Exists(text3))
		{
			try
			{
				CopyAtomic(text3, text2);
				if (!quiet)
				{
					Log.Write("内置内核已就绪（解压目录复制）：" + text2);
				}
				return text2;
			}
			catch (Exception ex)
			{
				Log.Warn("复制内置内核失败：" + ex.Message);
			}
		}
		try
		{
			string text4 = Environment.ProcessPath ?? "";
			if (!text4.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(text4))
			{
				return null;
			}
			using ZipArchive zipArchive = ZipFile.OpenRead(text4);
			ZipArchiveEntry zipArchiveEntry = zipArchive.Entries.FirstOrDefault((ZipArchiveEntry e) => string.Equals(e.FullName.Replace('\\', '/'), "Kernels/" + exeName, StringComparison.OrdinalIgnoreCase));
			if (zipArchiveEntry == null)
			{
				return ReadFromSelfBundle(kind, text2);
			}
			string text5 = text2 + ".part";
			zipArchiveEntry.ExtractToFile(text5, overwrite: true);
			if (File.Exists(text2))
			{
				File.Delete(text2);
			}
			File.Move(text5, text2);
			if (!quiet)
			{
				Log.Write("内置内核已释放：" + text2);
			}
			return text2;
		}
		catch (InvalidDataException)
		{
			return FindAnywhere(kind, exeName);
		}
		catch (Exception ex3)
		{
			Log.Warn("读取内置内核 " + kind + " 失败：" + ex3.Message);
			return FindAnywhere(kind, exeName);
		}
	}

	private static string? FindAnywhere(string kind, string exeName)
	{
		string[] array = new string[4]
		{
			AppContext.BaseDirectory,
			Path.GetDirectoryName(Environment.ProcessPath ?? "") ?? "",
			Path.Combine(AppContext.BaseDirectory, "Kernels"),
			KernelsDir
		};
		foreach (string text in array)
		{
			try
			{
				if (!string.IsNullOrEmpty(text) && Directory.Exists(text))
				{
					string text2 = Directory.GetFiles(text, exeName, SearchOption.TopDirectoryOnly).FirstOrDefault() ?? Directory.GetFiles(text, kind + "-*.exe", SearchOption.TopDirectoryOnly).FirstOrDefault();
					if (!string.IsNullOrEmpty(text2))
					{
						return text2;
					}
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static void CopyAtomic(string src, string target)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(target));
		string text = target + ".part";
		File.Copy(src, text, overwrite: true);
		if (File.Exists(target))
		{
			File.Delete(target);
		}
		File.Move(text, target);
	}

	private static string? ReadFromSelfBundle(string kind, string target)
	{
		try
		{
			string text = Environment.ProcessPath ?? "";
			if (!File.Exists(text))
			{
				return null;
			}
			byte[] array = SelfZip.FindEntry(text, "Kernels/" + kind + ".exe");
			if (array == null)
			{
				return null;
			}
			string text2 = target + ".part";
			File.WriteAllBytes(text2, array);
			if (File.Exists(target))
			{
				File.Delete(target);
			}
			File.Move(text2, target);
			Log.Write("内置内核已释放（自身 zip）：" + target);
			return target;
		}
		catch (Exception ex)
		{
			Log.Warn("从自身读取内核失败：" + ex.Message);
			return null;
		}
	}

	public static string BundledKernelVersion(string kind)
	{
		string[] array = new string[2]
		{
			kind + "-version.txt",
			kind + ".version"
		};
		foreach (string path in array)
		{
			string path2 = Path.Combine(AppContext.BaseDirectory, path);
			try
			{
				if (File.Exists(path2))
				{
					return File.ReadAllText(path2).Trim();
				}
			}
			catch
			{
			}
		}
		string result;
		if (kind == "openlist")
		{
			result = "4.2.9-fe4";
		}
		else
		{
			result = ((!(kind == "alist")) ? "builtin" : "3.66.0");
		}
		return result;
	}

	private static void StartKernelWatchdog()
	{
		if (_kernelWatch != null)
		{
			return;
		}
		_kernelWatch = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(45L)
		};
		_kernelWatch.Tick += async (object? _, EventArgs _) =>
		{
			try
			{
				if (Settings.AutoStartServer)
				{
					KernelProcess k = AList;
					if (!k.IsRunning)
					{
						_kernelPortFails = 0;
						Log.Warn("内核进程不在了，自动重新启动");
						await k.StartAsync().ConfigureAwait(continueOnCapturedContext: true);
					}
					else if (!(await KernelProcess.PortOpenAsync(Settings.EffectivePort, 8000).ConfigureAwait(continueOnCapturedContext: true)))
					{
						_kernelPortFails++;
						Log.Warn($"内核端口探测失败（连续 {_kernelPortFails}/3 次），先观察，不重启");
						if (_kernelPortFails >= 3)
						{
							_kernelPortFails = 0;
							Log.Warn("内核端口连续 3 次不通（累计约 2 分钟），判定真的卡死，自动重启内核");
							await k.RestartAsync().ConfigureAwait(continueOnCapturedContext: true);
						}
					}
					else
					{
						if (_kernelPortFails > 0)
						{
							Log.Write($"内核端口恢复正常，探测失败计数清零（之前连续失败 {_kernelPortFails} 次）");
						}
						_kernelPortFails = 0;
					}
				}
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				Log.Warn("内核看护出错：" + ex2.Message);
			}
		};
		_kernelWatch.Start();
	}

	public static void Startup()
	{
		// 防休眠 + 网络心跳：息屏后保持系统运行、唤醒 WiFi 网卡，保证局域网设备仍能连到内核
		try
		{
			KeepAwake.Apply(Settings.KeepAwakeForLan, Settings.KeepScreenOnForLan);
		}
		catch (Exception ex)
		{
			Log.Warn("防休眠设置失败：" + ex.Message);
		}
		EnsureBundledKernels();
		StartKernelWatchdog();
		try
		{
			Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		}
		catch
		{
		}
		Log.Write("AListHelper 启动，配置目录：" + AppSettings.Dir + "，程序目录：" + AppContext.BaseDirectory);
		Task.Run(async () =>
		{
			try
			{
				string msg = AList.SyncAdminAccountFromDb();
				if (!string.IsNullOrEmpty(msg))
				{
					Log.Write(msg);
				}
				if (!string.IsNullOrWhiteSpace(Settings.LastKnownAdminPassword))
				{
					for (int i = 0; i < 100; i++)
					{
						if (KernelProcess.PortOpenAsync(Settings.EffectivePort, 500).GetAwaiter().GetResult())
						{
							break;
						}
						await Task.Delay(300).ConfigureAwait(continueOnCapturedContext: false);
					}
					string v = await AList.VerifyLoginAsync().ConfigureAwait(continueOnCapturedContext: false);
					if (v.Contains("Invalid username or password", StringComparison.OrdinalIgnoreCase) || v.Contains("\"code\":401", StringComparison.Ordinal))
					{
						Settings.LastKnownAdminPassword = "";
						Settings.HasCustomAdminPassword = false;
						SaveSettings();
						Log.Write("内核明确回了 401：记着的密码已过时，仪表盘已清空密码框，输入新密码点「保存密码」即可重设");
					}
					else
					{
						Log.Write("账号密码检查：" + v);
					}
				}
			}
			catch (Exception ex4)
			{
				Exception ex5 = ex4;
				Log.Warn("同步账号失败（不影响启动）：" + ex5.Message);
			}
		});
		try
		{
			string[] array = new string[2] { "alist", "openlist" };
			foreach (string text in array)
			{
				string text2 = ExtractKernel(text);
				long value = ((text2 != null && File.Exists(text2)) ? (new FileInfo(text2).Length / 1024 / 1024) : 0);
				Log.Write($"内置内核 {text}：{(string.IsNullOrEmpty(text2) ? "未就绪" : text2)}（{value} MB）");
			}
			Log.Write($"数据目录：{AList.DataDir}，日志目录：{AList.LogDir}，端口：{Settings.EffectivePort}");
		}
		catch (Exception ex)
		{
			Log.Warn("内核自检失败：" + ex.Message);
		}
		Settings.Normalize();
		Task.Run(async () =>
		{
			try
			{
				await TmdbNet.ProbeAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
		});
		if (string.IsNullOrWhiteSpace(Settings.TmdbKey))
		{
			Settings.TmdbKey = "";
		}
		if (string.IsNullOrWhiteSpace(Settings.TmdbProxy))
		{
			Settings.TmdbProxy = "https://tmdb-proxy.mediaryscout.app";
			if (!Settings.TmdbProxyDisabled)
			{
				Settings.TmdbProxyEnabled = true;
			}
		}
		if ((Settings.BarkKeys ?? Array.Empty<string>()).All((string k) => string.IsNullOrWhiteSpace(k)))
		{
			Settings.BarkKeys = new string[1] { "" };
		}
		AList.RestoreKernelPathIfNeeded();
		try
		{
			_showEvent = EventWaitHandle.OpenExisting("Local\\AListHelper.ShowWindow");
		}
		catch
		{
			try
			{
				_showEvent = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\AListHelper.ShowWindow");
			}
			catch
			{
			}
		}
		StartShowListener();
		try
		{
			_tray = new Tray();
			_tray.Install();
		}
		catch (Exception ex2)
		{
			Log.Warn("托盘创建失败：" + ex2.Message);
		}
		try
		{
			if (Settings.LaunchAtLogin)
			{
				SetLaunchAtLogin(on: true);
			}
		}
		catch
		{
		}
		try
		{
			KernelUpdater.StartDailyCheck();
		}
		catch
		{
		}
		try
		{
			WebUi.Start(() => Settings.EffectivePort, (string x) =>
			{
				Log.Write(x);
			});
		}
		catch (Exception ex3)
		{
			Log.Warn("网页界面启动失败：" + ex3.Message);
		}
		if (Application.Current == null)
		{
			return;
		}
		_persistTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(3L)
		};
		_persistTimer.Tick += (object? _, EventArgs _) =>
		{
			try
			{
				SettingsStore.SaveIfDirty();
			}
			catch
			{
			}
		};
		_persistTimer.Start();
		if (Application.Current.MainWindow == null)
		{
			return;
		}
		Application.Current.MainWindow.Closing += (object? _, CancelEventArgs _) =>
		{
			try
			{
				SettingsStore.SaveIfDirty();
			}
			catch
			{
			}
		};
	}

	public static void MarkUserStoppedKernel()
	{
		UserStoppedKernel = true;
		Log.Write("用户手动停止了内核：本次运行期间不再自动启动");
	}

	public static async Task StartSchedulersAsync()
	{
		try
		{
			Watch.Start();
			if (Settings.AutoStartServer && !UserStoppedKernel)
			{
				if (!(await AList.StartAsync()))
				{
					Log.Error("自动启动内核失败：" + AList.LastError);
				}
				else
				{
					try
					{
						string login = await AList.VerifyLoginAsync();
						Log.Write("后台登录验证：" + login + (login.StartsWith("OK") ? "" : "（不影响使用：密码以网页后台里设置的为准）"));
					}
					catch (Exception ex)
					{
						Exception ex2 = ex;
						Log.Warn("登录验证失败：" + ex2.Message);
					}
				}
			}
			await Store.BackfillManualPostersAsync();
		}
		catch (Exception ex)
		{
			Exception ex3 = ex;
			Log.Warn("后台服务启动失败：" + ex3.Message);
		}
	}

	public static void Shutdown()
	{
		try
		{
			KeepAwake.Disable();
		}
		catch
		{
		}
		try
		{
			_persistTimer?.Stop();
		}
		catch
		{
		}
		try
		{
			Watch.Stop();
		}
		catch
		{
		}
		try
		{
			SettingsStore.SaveIfDirty();
		}
		catch
		{
		}
		try
		{
			AList.Stop();
		}
		catch
		{
		}
		try
		{
			WebUi.Stop();
		}
		catch
		{
		}
		try
		{
			_tray?.Dispose();
		}
		catch
		{
		}
	}

	private static void StartShowListener()
	{
		if (_showEvent == null)
		{
			return;
		}
		Thread thread = new Thread(() =>
		{
			while (true)
			{
				try
				{
					_showEvent.WaitOne();
					Application.Current?.Dispatcher.BeginInvoke(new Action(ShowMainWindow));
				}
				catch
				{
					break;
				}
			}
		})
		{
			IsBackground = true,
			Name = "AListHelper.ShowWindow"
		};
		thread.Start();
	}

	public static void OpenMainWindow()
	{
		if (_main == null || !SafeCanShow(_main))
		{
			MainWindow w = new MainWindow();
			_main = w;
			w.Closed += (object? _, EventArgs _) =>
			{
				if (_main == w)
				{
					_main = null;
				}
			};
			if (Application.Current != null)
			{
				Application.Current.MainWindow = w;
			}
		}
		try
		{
			if (_main.IsVisible)
			{
				_main.Activate();
			}
			else
			{
				_main.Show();
			}
		}
		catch (InvalidOperationException)
		{
			_main = null;
			OpenMainWindow();
		}
	}

	private static bool SafeCanShow(Window w)
	{
		try
		{
			return Application.Current == null || Application.Current.Windows.Cast<Window>().Contains(w);
		}
		catch
		{
			return true;
		}
	}

	public static void ShowMainWindow()
	{
		OpenMainWindow();
		if (_main != null && _main.WindowState == WindowState.Minimized)
		{
			_main.WindowState = WindowState.Normal;
		}
		_main?.Activate();
	}

	public static HubWindow OpenHub(string page = "search")
	{
		if (_hub == null)
		{
			HubWindow hub = new HubWindow();
			_hub = hub;
			hub.Closed += (object? _, EventArgs _) =>
			{
				if (_hub == hub)
				{
					_hub = null;
				}
			};
		}
		_hub.Show();
		if (_hub.WindowState == WindowState.Minimized)
		{
			_hub.WindowState = WindowState.Normal;
		}
		_hub.OpenPage(page);
		_hub.Activate();
		return _hub;
	}

	public static void ToggleHub()
	{
		if (_hub != null && _hub.IsVisible && _hub.IsActive)
		{
			_hub.Hide();
			ShowMainWindow();
		}
		else
		{
			OpenHub();
		}
	}

	public static void OpenHubAndSearch(string keyword)
	{
		HubWindow hub = OpenHub();
		hub.Dispatcher.BeginInvoke((Action)(() =>
		{
			if (hub.PageContent("搜索") is PageSearch pageSearch)
			{
				pageSearch.SearchAsync(keyword);
			}
			else
			{
				SearchRequested?.Invoke(keyword);
			}
		}), DispatcherPriority.Background);
	}

	public static void RequestSearch(string keyword)
	{
		RaiseSearchRequested(keyword);
	}

	public static void OpenRename()
	{
		try
		{
			if (_renameWindow != null && _renameWindow.IsVisible)
			{
				if (_renameWindow.WindowState == WindowState.Minimized)
				{
					_renameWindow.WindowState = WindowState.Normal;
				}
				_renameWindow.Activate();
				return;
			}
			RenameWindow w = new RenameWindow
			{
				Owner = ((_main != null && _main.IsVisible) ? _main : null)
			};
			_renameWindow = w;
			w.Closed += (object? _, EventArgs _) =>
			{
				if (_renameWindow == w)
				{
					_renameWindow = null;
				}
			};
			w.Show();
		}
		catch (Exception ex)
		{
			Dialog.Error(_main, "改名窗口打开失败", ex.Message);
		}
	}

	public static void ToastMessage(string text)
	{
		Action<string> handler = Toast;
		if (handler == null)
		{
			return;
		}
		try
		{
			Application current = Application.Current;
			if (current == null)
			{
				return;
			}
			if (current.Dispatcher.CheckAccess())
			{
				handler(text);
				return;
			}
			current.Dispatcher.BeginInvoke((Action)(() =>
			{
				handler(text);
			}));
		}
		catch
		{
		}
	}

	public static void RaiseSearchRequested(string keyword)
	{
		Action<string> handler = SearchRequested;
		if (handler == null)
		{
			return;
		}
		Application current = Application.Current;
		if (current == null)
		{
			return;
		}
		if (current.Dispatcher.CheckAccess())
		{
			handler(keyword);
			return;
		}
		current.Dispatcher.BeginInvoke((Action)(() =>
		{
			handler(keyword);
		}));
	}

	public static void OpenLinks()
	{
		Application app = Application.Current;
		if (app != null)
		{
			if (app.Dispatcher.CheckAccess())
			{
				Go();
			}
			else
			{
				app.Dispatcher.BeginInvoke(new Action(Go));
			}
		}
		void Go()
		{
			if (app.MainWindow is NavHost navHost)
			{
				navHost.SelectPage("已保存链接");
			}
			else
			{
				HubWindow hub = OpenHub("links");
				hub?.Dispatcher.BeginInvoke((Action)(() =>
				{
					hub.SelectPage("已保存链接");
				}), DispatcherPriority.Background);
			}
		}
	}

	public static void RunPatrolNow()
	{
		Task.Run(async () =>
		{
			try
			{
				PatrolResult r = await Watch.RunPatrolAsync().ConfigureAwait(continueOnCapturedContext: false);
				string msg = (string.IsNullOrWhiteSpace(r.Summary) ? "巡检完成" : r.Summary);
				Application.Current?.Dispatcher.BeginInvoke((Action)(() =>
				{
					ToastMessage(msg);
				}));
			}
			catch (Exception ex)
			{
				Log.Error("立即巡检失败：" + ex);
			}
		});
	}

	private static void SetConnectionResult(string text)
	{
		LastConnectionResult = text;
		try
		{
			ConnectionResultChanged?.Invoke(text);
		}
		catch
		{
		}
	}

	public static async Task ApplyConnectionChangesAsync(int port, string user, string pass, bool portChanged, bool userChanged, bool passChanged)
	{
		AppSettings s = Settings;
		bool wasRunning = AList.IsRunning;
		try
		{
			if (portChanged)
			{
				if (wasRunning)
				{
					AList.Stop();
					await Task.Delay(800);
				}
				s.Port = port;
			}
			if (userChanged)
			{
				s.LastKnownAdminUsername = user;
			}
			if (passChanged)
			{
				s.LastKnownAdminPassword = pass;
				s.HasCustomAdminPassword = true;
			}
			SaveSettings();
			if (passChanged | userChanged)
			{
				string msg = await AList.SetAdminAccountAsync(user, pass);
				Log.Write("更新管理员密码：" + msg);
				SetConnectionResult((passChanged ? "改密码：" : "改账号：") + msg);
				if (passChanged)
				{
					ToastMessage(msg.StartsWith("OK") ? "密码已改好，网页后台和 Infuse 立刻用新密码" : ("密码没改成：" + msg));
				}
				else
				{
					ToastMessage("账号信息已保存");
				}
			}
			if (portChanged)
			{
				await AList.StartAsync();
				ToastMessage($"端口已改为 {port}，内核已重启");
				SetConnectionResult($"端口已改为 {port}，内核已重启");
			}
			else if (wasRunning && !AList.IsRunning)
			{
				await AList.StartAsync();
			}
			if ((passChanged | userChanged) && (AList.IsRunning | portChanged))
			{
				string verify = await AList.VerifyLoginAsync();
				Log.Write("改完密码后登录验证：" + verify);
				if (!verify.StartsWith("OK"))
				{
					string extra = "（没通过：说明内核里实际生效的密码不是这一组，点「打开网页后台」在里面改一次最稳）";
					SetConnectionResult(LastConnectionResult + "；登录验证：" + verify + extra);
					ToastMessage("密码已写进内核，但登录验证没通过：" + verify);
				}
				else
				{
					SetConnectionResult(LastConnectionResult + "；登录验证：OK");
				}
			}
		}
		catch (Exception ex)
		{
			Log.Error("应用连接设置失败：" + ex);
			SetConnectionResult("保存失败：" + ex.Message);
			Dialog.Error(_main, "保存连接信息失败", ex.Message);
			if (wasRunning && !AList.IsRunning)
			{
				await AList.StartAsync();
			}
		}
	}

	public static void OnUi(Action action)
	{
		try
		{
			Application current = Application.Current;
			if (current != null)
			{
				if (current.Dispatcher.CheckAccess())
				{
					action();
				}
				else
				{
					current.Dispatcher.BeginInvoke(action);
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("UI 回调失败：" + ex.Message);
		}
	}

	public static async Task<string> RecheckTmdbAsync()
	{
		await TmdbNet.ProbeAsync().ConfigureAwait(continueOnCapturedContext: false);
		return TmdbNet.Summary;
	}

	public static void ReconcileAccountsAndClients()
	{
		Task.Run(async () =>
		{
			try
			{
				if (AList.IsRunning)
				{
					Log.Write("账号变更后登录验证：" + await AList.VerifyLoginAsync().ConfigureAwait(continueOnCapturedContext: false));
				}
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				Log.Warn("账号变更后验证失败：" + ex2.Message);
			}
		});
	}

	public static void OpenWebPage()
	{
		if (!AList.IsRunning && !Dialog.Confirm(_main, "内核还没运行", "内核还没启动，现在启动并打开网页吗？", "启动并打开"))
		{
			return;
		}
		if (!AList.IsRunning)
		{
			AList.StartAsync();
		}
		WebUi.Start(() => Settings.EffectivePort, (string x) =>
		{
			Log.Write(x);
		});
		int port = WebUi.Port;
		Task.Run(async () =>
		{
			try
			{
				using HttpClient http = new HttpClient
				{
					Timeout = TimeSpan.FromSeconds(3L)
				};
				for (int i = 0; i < 20; i++)
				{
					try
					{
						using (HttpResponseMessage r = await http.GetAsync($"http://127.0.0.1:{port}/api/public/settings").ConfigureAwait(continueOnCapturedContext: false))
						{
							if (!r.IsSuccessStatusCode)
							{
								goto end_IL_0123;
							}
							goto end_IL_005e;
							end_IL_0123:;
						}
						goto IL_0163;
						end_IL_005e:;
					}
					catch
					{
						goto IL_0163;
					}
					break;
					IL_0163:
					await Task.Delay(500).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			catch
			{
			}
			OpenUrl($"http://127.0.0.1:{port}");
		});
	}

	public static void OpenUrl(string url)
	{
		try
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Dialog.Error(_main, "打不开链接", ex.Message);
		}
	}

	public static void OpenFolder(string path)
	{
		try
		{
			if (!string.IsNullOrWhiteSpace(path))
			{
				Directory.CreateDirectory(path);
				Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"")
				{
					UseShellExecute = true
				});
			}
		}
		catch (Exception ex)
		{
			Dialog.Error(_main, "打不开目录", ex.Message);
		}
	}

	public static void SetLaunchAtLogin(bool on)
	{
		try
		{
			string text = Environment.ProcessPath ?? "";
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
			if (registryKey != null)
			{
				if (on)
				{
					registryKey.SetValue("AListHelper", "\"" + text + "\"");
				}
				else
				{
					registryKey.DeleteValue("AListHelper", throwOnMissingValue: false);
				}
			}
			Settings.LaunchAtLogin = on;
			SaveSettings();
		}
		catch (Exception ex)
		{
			Log.Warn("设置开机启动失败：" + ex.Message);
		}
	}
}
