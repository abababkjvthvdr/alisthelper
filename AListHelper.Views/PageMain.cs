using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AListHelper.Views;

public sealed class PageMain : UserControl
{
	private sealed class LinkLabel : TextBlock
	{
		public LinkLabel()
		{
			Foreground = Ui.AppBrush("AccentBrush");
			FontFamily = ((FontFamily)(Application.Current?.TryFindResource("MonoFont"))) ?? new FontFamily("Consolas");
			FontSize = 13.0;
			Cursor = Cursors.Hand;
			TextDecorations = System.Windows.TextDecorations.Underline;
			VerticalAlignment = VerticalAlignment.Center;
			ToolTip = "点击复制";
		}
	}

	private readonly StackPanel _root = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly Ellipse _dot = new Ellipse
	{
		Width = 10.0,
		Height = 10.0,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock _statusText = new TextBlock
	{
		FontSize = 16.0,
		FontWeight = FontWeights.SemiBold,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock _statusDetail = Ui.Caption("");

	private readonly Button _startStop;

	private readonly Button _restart;

	private readonly TextBlock _kernelName = Ui.Caption("");

	private readonly TextBlock _resourceLine = Ui.Caption("");

	private readonly TextBlock _uptimeLine = Ui.Caption("");

	private readonly TextBox _port;

	private readonly PasswordBox _password;

	private readonly Button _savePassword;

	private readonly TextBlock _passwordState = Ui.Caption("");

	private readonly TextBlock _connResult = Ui.Tiny("");

	private readonly TextBox _user;

	private readonly LinkLabel _lanAddress = new LinkLabel();

	private readonly TextBlock _pathLabel;

	private readonly TextBlock _accountHint = Ui.Tiny("");

	private readonly ComboBox _kernelBox;

	private readonly TextBlock _builtinState = Ui.Tiny("");

	private readonly TextBlock _kernelVersionState = Ui.Tiny("");

	private readonly TextBox _dataDir;

	private readonly CheckBox _autoStart;

	private readonly CheckBox _launchAtLogin;

	private readonly CheckBox _minimizeToTray = Ui.Check("点 ✕ 时缩到托盘（不退出程序）", isChecked: true);

	private readonly DispatcherTimer _timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(5L)
	};

	private StackPanel? _kernelValueHost;

	private StackPanel? _resourceValueHost;

	private StackPanel? _uptimeValueHost;

	private string _lastAutoPath = "";

	private DateTime _committingSince = DateTime.MinValue;

	private bool _refreshing;

	private bool _showPassword;

	private readonly TextBox _passwordReveal = new TextBox
	{
		Width = 200.0,
		MinHeight = 30.0,
		IsReadOnly = false,
		FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
		VerticalContentAlignment = VerticalAlignment.Center,
		Visibility = Visibility.Collapsed
	};

	private DateTime _manualStopAt = DateTime.MinValue;

	private static string _lanCache = "";

	private static DateTime _lanCachedAt = DateTime.MinValue;

	private bool IsCommitting => _committingSince != DateTime.MinValue && (DateTime.Now - _committingSince).TotalSeconds < 120.0;

	public PageMain()
	{
		_startStop = Ui.Btn("启动", () =>
		{
			ToggleServer();
		}, "BtnPrimary", "play");
		_restart = Ui.Btn("重启内核", () =>
		{
			AppServices.RestartServer();
		}, "Btn", "restart");
		_port = Ui.Box("", "端口", 120.0);
		_password = Ui.Password();
		_savePassword = Ui.Btn("保存密码", () =>
		{
			CommitConnection(force: true);
		}, "BtnPrimary", "check");
		_savePassword.ToolTip = "把这里输入的密码写进内核（AList + OpenList），并重启验证";
		_password.PasswordChanged += (object _, RoutedEventArgs _) =>
		{
			int length = _password.Password.Length;
			_passwordState.Text = ((length == 0) ? "" : $"已输入 {length} 位，点「保存密码」生效");
			_passwordState.Foreground = Ui.AppBrush("TextSecondary");
		};
		_passwordReveal.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (_showPassword)
			{
				if (!string.Equals(_password.Password, _passwordReveal.Text, StringComparison.Ordinal))
				{
					_password.Password = _passwordReveal.Text;
				}
				int length = _passwordReveal.Text.Length;
				_passwordState.Text = ((length == 0) ? "" : $"已输入 {length} 位，点「保存密码」生效");
			}
		};
		_password.MinWidth = 200.0;
		_password.IsEnabled = true;
		_password.ToolTip = "直接在这里输入新密码，点「保存密码」生效";
		_passwordReveal.ToolTip = "这里也能直接改密码（和左边是同一个）";
		_password.IsEnabledChanged += (object _, DependencyPropertyChangedEventArgs e) =>
		{
			if (!_password.IsEnabled)
			{
				_password.IsEnabled = true;
			}
		};
		_password.IsHitTestVisible = true;
		_password.Focusable = true;
		_user = Ui.Box("", "账号", 200.0);
		_user.IsReadOnly = true;
		_user.IsHitTestVisible = true;
		_user.ToolTip = "网页后台的登录账号（只显示，自动跟内核同步）；密码可以在右边直接改";
		_pathLabel = Ui.Mono("/dav");
		_kernelBox = Ui.Combo(new string[2] { "AList", "OpenList" }, null, 140.0);
		_dataDir = Ui.Box("", "数据目录（留空使用默认）");
		_autoStart = Ui.Check("打开软件后自动启动服务", isChecked: false);
		_autoStart.ToolTip = "勾上＝每次开软件内核自动跑；不勾＝你自己点「启动」。默认不勾。";
		_launchAtLogin = Ui.Check("开机自动启动 AListHelper", isChecked: false);
		_minimizeToTray.IsChecked = AppServices.Settings.MinimizeToTrayOnClose;
		_dot.Fill = Ui.AppBrush("DisabledBrush");
		_statusText.Foreground = Ui.AppBrush("TextBrush");
		Build();
		Bind();
		AppServices.ConnectionResultChanged += OnConnResult;
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			AppServices.ConnectionResultChanged -= OnConnResult;
		};
		OnConnResult(AppServices.LastConnectionResult);
		PreviewMouseLeftButtonUp += CommitOnBlankClick;
		_timer.Tick += (object? _, EventArgs _) =>
		{
			if (IsLoaded)
			{
				Window window = Window.GetWindow(this);
				if (window != null && window.IsVisible && window.WindowState != WindowState.Minimized && !_refreshing)
				{
					_refreshing = true;
					try
					{
						Refresh();
					}
					finally
					{
						_refreshing = false;
					}
				}
			}
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Load();
			Refresh();
			_timer.Start();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			_timer.Stop();
		};
	}

	private void OnConnResult(string text)
	{
		try
		{
			if (!Dispatcher.CheckAccess())
			{
				Dispatcher.BeginInvoke((Action)(() =>
				{
					OnConnResult(text);
				}));
				return;
			}
			_connResult.Text = text ?? "";
			TextBlock connResult = _connResult;
			Brush foreground;
			if (string.IsNullOrEmpty(text))
			{
				foreground = Ui.AppBrush("TextTertiary");
			}
			else if (text.Contains("OK") || text.StartsWith("OK"))
			{
				foreground = Ui.AppBrush("OkBrush");
			}
			else
			{
				foreground = ((text.Contains("失败") || text.Contains("没改成") || text.Contains("没通过")) ? Ui.AppBrush("DangerBrush") : Ui.AppBrush("TextSecondary"));
			}
			connResult.Foreground = foreground;
		}
		catch
		{
		}
	}

	private void Build()
	{
		TextBlock element = Ui.Title("AList Helper");
		StackPanel element2 = Ui.HStack(8.0, _dot, _statusText);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(new Border
		{
			Height = 10.0
		});
		stackPanel.Children.Add(element2);
		stackPanel.Children.Add(_statusDetail);
		WrapPanel wrapPanel = Ui.ButtonRow(_startStop, _restart);
		wrapPanel.HorizontalAlignment = HorizontalAlignment.Right;
		wrapPanel.VerticalAlignment = VerticalAlignment.Top;
		wrapPanel.Margin = new Thickness(16.0, 4.0, 0.0, 0.0);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(stackPanel);
		Grid.SetColumn(wrapPanel, 1);
		grid.Children.Add(wrapPanel);
		Border element3 = Ui.Card(grid);
		Border element4 = Ui.CardStack(6.0, Ui.SectionHead("link", "连接信息", "Infuse / 浏览器连接到这里，账号密码就是内核的管理员账号"), Ui.FormRow("端口", _port, 72.0, "默认 5244（OpenList / AList 官方默认）。改了端口会重启一次内核。"), Ui.FormRow("账号", _user, 72.0, "网页后台的登录账号，默认 admin（这里只显示）。"), Ui.FormRow("密码", Ui.HStack(8.0, _password, _passwordReveal, _savePassword), 72.0, "直接在这里改：输完点「保存密码」（或点一下空白处）就生效，会同时写进 AList 和 OpenList，并自动重启内核验证登录。"), _passwordState, _connResult, Ui.ButtonRow(Ui.Btn("打开网页后台（改账号 / 密码）", () =>
		{
			AppServices.OpenWebPage();
		}, "Btn", "globe"), Ui.Btn("显示 / 隐藏密码", TogglePasswordVisible, "Btn", "eye")), Ui.FormRow("路径", _pathLabel, 72.0), new Border
		{
			Height = 4.0
		}, Ui.Caption("局域网 IP（本机在路由器上的地址）"), Ui.HStack(8.0, _lanAddress, Ui.Btn("复制地址", () =>
		{
			CopyLan();
		}, "Btn", "copy")), _accountHint);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		_kernelValueHost = stackPanel2;
		_resourceValueHost = stackPanel3;
		_uptimeValueHost = stackPanel4;
		stackPanel2.Children.Add(_kernelName);
		stackPanel3.Children.Add(_resourceLine);
		stackPanel4.Children.Add(_uptimeLine);
		Grid grid2 = new Grid();
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(88.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(88.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid2.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		AddKV(grid2, 0, 0, "内核", stackPanel2);
		AddKV(grid2, 0, 2, "运行时间", stackPanel4);
		Grid grid3 = new Grid
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(88.0)
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		TextBlock textBlock = Ui.Caption("资源");
		textBlock.Foreground = Ui.AppBrush("TextTertiary");
		grid3.Children.Add(textBlock);
		stackPanel3.Margin = new Thickness(0.0, 2.0, 0.0, 2.0);
		Grid.SetColumn(stackPanel3, 1);
		grid3.Children.Add(stackPanel3);
		Grid.SetRow(grid3, 1);
		Grid.SetColumnSpan(grid3, 4);
		grid2.Children.Add(grid3);
		Border element5 = Ui.CardStack(6.0, Ui.SectionHead("eye", "运行状态"), grid2);
		Border element6 = Ui.CardStack(6.0, Ui.SectionHead("gear", "内核程序（内置）", "AList 和 OpenList 都内置在软件里，安装完就能直接用，不需要下载或手动放文件。"), Ui.FormRow("当前使用", _kernelBox, 72.0), _builtinState, _kernelVersionState, Ui.ButtonRow(Ui.Btn("检查内核更新", () =>
		{
			CheckKernelUpdateAsync();
		}, "BtnPrimary", "refresh"), Ui.Btn("用内置 AList", () =>
		{
			UseBuiltIn("alist");
		}, "Btn", "check"), Ui.Btn("用内置 OpenList", () =>
		{
			UseBuiltIn("openlist");
		}, "Btn", "check"), Ui.Btn("打开数据目录", () =>
		{
			AppServices.OpenFolder(AppServices.AList.DataDir);
		}, "Btn", "folder"), Ui.Btn("配置备份", () =>
		{
			ConfigBackup(backup: true);
		}, "Btn", "backup"), Ui.Btn("恢复配置", () =>
		{
			ConfigBackup(backup: false);
		}, "Btn", "restore")), Ui.Collapsible("高级：换成自己的内核程序", Ui.ButtonRow(Ui.Btn("选择程序…", ChooseKernel, "Btn", "folder"), Ui.Btn("恢复用内置内核", () =>
		{
			UseBuiltIn((AppServices.Settings.SelectedKernel == "alist") ? "alist" : "openlist");
		}, "Btn", "restore"))), Ui.FormRow("数据目录", _dataDir, 72.0), _autoStart, _launchAtLogin, _minimizeToTray);
		_root.Children.Add(element3);
		_root.Children.Add(element4);
		_root.Children.Add(element5);
		_root.Children.Add(element6);
		_root.Children.Add(new Border
		{
			Height = 8.0
		});
		Content = Ui.Page(_root);
	}

	private static StackPanel Wrap(object? existing, params UIElement[] extra)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		if (existing is UIElement element)
		{
			stackPanel.Children.Add(element);
		}
		foreach (UIElement element2 in extra)
		{
			stackPanel.Children.Add(element2);
		}
		return stackPanel;
	}

	private static void AddKV(Grid g, int row, int col, string key, UIElement value)
	{
		if (g.RowDefinitions.Count > row && g.RowDefinitions[row].Height.Value == 0.0)
		{
			g.RowDefinitions[row] = new RowDefinition
			{
				Height = GridLength.Auto
			};
		}
		TextBlock textBlock = Ui.Caption(key);
		textBlock.Foreground = Ui.AppBrush("TextTertiary");
		textBlock.Margin = new Thickness(0.0, 4.0, 8.0, 4.0);
		Grid.SetRow(textBlock, row);
		Grid.SetColumn(textBlock, col);
		g.Children.Add(textBlock);
		if (value is FrameworkElement frameworkElement)
		{
			frameworkElement.Margin = new Thickness(0.0, 2.0, 12.0, 2.0);
		}
		Grid.SetRow(value, row);
		Grid.SetColumn(value, col + 1);
		g.Children.Add(value);
	}

	private void Bind()
	{
		_port.LostFocus += (object _, RoutedEventArgs _) =>
		{
			CommitConnection();
		};
		_startStop.Click += (object _, RoutedEventArgs _) =>
		{
			ToggleServer();
		};
		_kernelBox.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			SaveKernelSettings();
		};
		_dataDir.LostFocus += (object _, RoutedEventArgs _) =>
		{
			SaveKernelSettings();
		};
		_autoStart.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.AutoStartServer = _autoStart.IsChecked == true;
			AppServices.Settings.Save();
		};
		_launchAtLogin.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.SetLaunchAtLogin(_launchAtLogin.IsChecked == true);
		};
		_minimizeToTray.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.MinimizeToTrayOnClose = _minimizeToTray.IsChecked == true;
			AppServices.Settings.Save();
			AppServices.ToastMessage((_minimizeToTray.IsChecked == true) ? "点 ✕ 会缩到托盘，程序不退出" : "点 ✕ 会完全退出程序（内核也会停）");
		};
		_lanAddress.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			CopyLan();
		};
	}

	private void Load()
	{
		AppSettings settings = AppServices.Settings;
		_port.Text = settings.EffectivePort.ToString();
		_user.Text = settings.EffectiveAdminUser;
		_password.Password = settings.LastKnownAdminPassword;
		_kernelBox.SelectedItem = (((settings.SelectedKernel ?? "").ToLowerInvariant() == "alist") ? "AList" : "OpenList");
		_lastAutoPath = AppServices.AList.SelectedExecutablePath;
		RefreshBuiltinState();
		_dataDir.Text = settings.DataDir ?? "";
		_autoStart.IsChecked = settings.AutoStartServer;
		_launchAtLogin.IsChecked = settings.LaunchAtLogin;
		_pathLabel.Text = settings.DavBaseUrl.Replace("http://127.0.0.1:" + settings.EffectivePort, "");
		RefreshAccountAsync();
	}

	private Task RefreshAccountAsync()
	{
		try
		{
			Task.Run(() =>
			{
				try
				{
					string text = AppServices.AList.SyncAdminAccountFromDb();
					if (!string.IsNullOrEmpty(text))
					{
						Log.Write(text);
					}
				}
				catch
				{
				}
				finally
				{
					Dispatcher.BeginInvoke((Action)(() =>
					{
						ApplyAccountToUi();
					}));
				}
			});
			ApplyAccountToUi();
		}
		catch
		{
		}
		return Task.CompletedTask;
	}

	private void ApplyAccountToUi()
	{
		try
		{
			AppSettings settings = AppServices.Settings;
			_user.Text = settings.EffectiveAdminUser;
			_password.Password = settings.LastKnownAdminPassword;
			_passwordReveal.Text = settings.LastKnownAdminPassword;
			_accountHint.Text = (string.IsNullOrEmpty(settings.LastKnownAdminPassword) ? "内核里的密码现在未知（可能在网页后台改过）。直接输入新密码，点「保存密码」就能重设。" : "账号会自动跟内核同步。输入新密码点「保存密码」，网页后台和 Infuse 立刻生效。");
			_accountHint.Foreground = Ui.AppBrush(string.IsNullOrEmpty(settings.LastKnownAdminPassword) ? "WarnBrush" : "TextSecondary");
		}
		catch
		{
		}
	}

	private void RefreshBuiltinState()
	{
		AppSettings settings = AppServices.Settings;
		string builtinAlistPath = settings.BuiltinAlistPath;
		string builtinOpenListPath = settings.BuiltinOpenListPath;
		_builtinState.Text = $"AList {AppServices.AlistVersionText}（{(ready(builtinAlistPath) ? "已就绪" : "未就绪")}）\u3000·\u3000OpenList {AppServices.OpenListVersionText}（{(ready(builtinOpenListPath) ? "已就绪" : "未就绪")}）";
		_builtinState.Foreground = ((ready((settings.SelectedKernel == "alist") ? builtinAlistPath : builtinOpenListPath) || (ready(builtinAlistPath) && ready(builtinOpenListPath))) ? Ui.AppBrush("TextSecondary") : Ui.AppBrush("WarnBrush"));
		_kernelVersionState.Text = AppServices.LastKernelCheckText;
		_kernelVersionState.Foreground = Ui.AppBrush("TextTertiary");
		static bool ready(string? p)
		{
			return !string.IsNullOrWhiteSpace(p) && File.Exists(p);
		}
	}

	private async Task CheckKernelUpdateAsync()
	{
		_kernelVersionState.Text = "正在检查 GitHub 上的新版本…";
		_kernelVersionState.Foreground = Ui.AppBrush("TextSecondary");
		try
		{
			string r = await KernelUpdater.CheckAndInstallAsync(new Progress<string>((string x) =>
			{
				_kernelVersionState.Text = x;
			}));
			_kernelVersionState.Text = r;
			_kernelVersionState.Foreground = Ui.AppBrush("OkBrush");
			RefreshBuiltinState();
			Refresh();
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			_kernelVersionState.Text = "检查更新失败：" + ex2.Message;
			_kernelVersionState.Foreground = Ui.AppBrush("DangerBrush");
		}
	}

	private void SaveKernelSettings()
	{
		AppSettings settings = AppServices.Settings;
		string text = (((string)_kernelBox.SelectedItem == "AList") ? "alist" : "openlist");
		bool flag = !string.Equals(settings.SelectedKernel, text, StringComparison.OrdinalIgnoreCase);
		settings.SelectedKernel = text;
		settings.DataDir = _dataDir.Text.Trim();
		settings.Save();
		AppServices.AList.RestoreKernelPathIfNeeded();
		_lastAutoPath = AppServices.AList.SelectedExecutablePath;
		RefreshBuiltinState();
		if (flag && AppServices.AList.IsRunning)
		{
			AppServices.AList.Stop();
			AppServices.AList.StartAsync();
		}
		Refresh();
	}

	private void CommitOnBlankClick(object sender, MouseButtonEventArgs e)
	{
		if (e.OriginalSource is DependencyObject d && IsInputElement(d))
		{
			return;
		}
		try
		{
			CommitConnection();
		}
		catch (Exception ex)
		{
			Log.Warn("提交连接设置失败：" + ex.Message);
		}
	}

	private static bool IsInputElement(DependencyObject d)
	{
		for (DependencyObject dependencyObject = d; dependencyObject != null; dependencyObject = VisualTreeHelper.GetParent(dependencyObject))
		{
			if (dependencyObject is TextBox || dependencyObject is PasswordBox || dependencyObject is Button || dependencyObject is CheckBox || dependencyObject is ComboBox || dependencyObject is Expander)
			{
				return true;
			}
		}
		return false;
	}

	private void CommitConnection(bool force = false)
	{
		if (IsCommitting)
		{
			AppServices.ToastMessage("上一次修改还在处理中，请稍等几秒再点");
			return;
		}
		AppSettings settings = AppServices.Settings;
		string s = _port.Text.Trim();
		string text = (_user.Text ?? "").Trim();
		if (text.Length == 0)
		{
			text = AppServices.Settings.EffectiveAdminUser;
		}
		string text2 = (_showPassword ? _passwordReveal.Text : _password.Password);
		int num = ((int.TryParse(s, out var result) && result > 0 && result < 65536) ? result : settings.EffectivePort);
		bool flag = num != settings.EffectivePort;
		bool flag2 = text2.Length > 0 && !string.Equals(text2, settings.LastKnownAdminPassword, StringComparison.Ordinal);
		bool flag3 = false;
		if (!force && !flag && !flag2 && !flag3)
		{
			if (!int.TryParse(s, out var _))
			{
				_port.Text = settings.EffectivePort.ToString();
			}
			return;
		}
		_committingSince = DateTime.Now;
		Log.Write($"开始改密码：账号 {text}，端口 {num}{(flag ? "（端口有改动）" : "")}，密码长度 {text2.Length}");
		AppServices.ApplyConnectionChangesAsync(num, text, text2, flag, flag3, flag2).ContinueWith((Task t) =>
		{
			if (t.IsFaulted)
			{
				Log.Error("[保存密码] 后台异常：" + t.Exception);
			}
			Dispatcher.BeginInvoke((Action)(() =>
			{
				_committingSince = DateTime.MinValue;
				Refresh();
			}));
		});
	}

	private void TogglePasswordVisible()
	{
		try
		{
			_showPassword = !_showPassword;
			if (_showPassword)
			{
				_passwordReveal.Text = _password.Password;
				_passwordReveal.Visibility = Visibility.Visible;
				_password.Visibility = Visibility.Collapsed;
				_passwordReveal.Focus();
				_passwordReveal.CaretIndex = _passwordReveal.Text.Length;
			}
			else
			{
				_passwordReveal.Visibility = Visibility.Collapsed;
				_password.Visibility = Visibility.Visible;
			}
		}
		catch
		{
		}
	}

	private void CopyLan()
	{
		try
		{
			string text = _lanAddress.Text.Trim();
			Clipboard.SetText(text);
			AppServices.ToastMessage($"局域网 IP 已复制：{text}（在 Infuse 里 WebDAV 地址填 http://{text}:{AppServices.Settings.EffectivePort}/dav）");
		}
		catch
		{
		}
	}

	private void ToggleServer()
	{
		try
		{
			if (AppServices.AList.IsRunning)
			{
				_manualStopAt = DateTime.Now;
				AppServices.MarkUserStoppedKernel();
				AppServices.AList.Stop();
				AppServices.ToastMessage("内核已停止（其它功能不受影响；点「启动」可再开）");
			}
			else
			{
				AppServices.AList.StartAsync();
			}
			Refresh();
		}
		catch (Exception ex)
		{
			AppServices.ToastMessage("操作失败：" + ex.Message);
		}
	}

	private void UseBuiltIn(string kind)
	{
		AppSettings settings = AppServices.Settings;
		settings.SelectedKernel = kind;
		settings.UserPickedKernel = false;
		settings.KernelPath = "";
		settings.Save();
		if (_kernelBox != null)
		{
			_kernelBox.SelectedItem = ((kind == "alist") ? "AList" : "OpenList");
		}
		AppServices.EnsureBundledKernels();
		AppServices.AList.RestoreKernelPathIfNeeded();
		Refresh();
		RefreshBuiltinState();
		string text = ((kind == "alist") ? "AList" : "OpenList");
		string text2 = AppServices.AList.SelectedExecutablePath;
		if (string.IsNullOrEmpty(text2) || !File.Exists(text2))
		{
			text2 = AppServices.ExtractKernel(kind) ?? "";
			RefreshBuiltinState();
		}
		if (string.IsNullOrEmpty(text2) || !File.Exists(text2))
		{
			Dialog.Warn(Window.GetWindow(this), "内置 " + text + " 还没准备好", "内置内核释放失败了：" + text2 + "\n\n点「检查内核更新」会从 GitHub 重新下载并在 app 内自动安装；\n也可以重启一次软件，通常会自己恢复。");
			return;
		}
		AppServices.ToastMessage($"已切换到内置 {text}（{text2}）");
		if (AppServices.AList.IsRunning)
		{
			AppServices.AList.Stop();
			AppServices.AList.StartAsync();
		}
	}

	private void ChooseKernel()
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = "选择 AList / OpenList 内核程序",
			Filter = "可执行程序 (*.exe)|*.exe|所有文件 (*.*)|*.*",
			CheckFileExists = true
		};
		if (openFileDialog.ShowDialog() == true)
		{
			AppSettings settings = AppServices.Settings;
			settings.UserPickedKernel = true;
			settings.KernelPath = openFileDialog.FileName;
			settings.SelectedKernel = (System.IO.Path.GetFileNameWithoutExtension(openFileDialog.FileName).ToLowerInvariant().Contains("alist") ? "alist" : "openlist");
			settings.Save();
			if (_kernelBox != null)
			{
				_kernelBox.SelectedItem = ((settings.SelectedKernel == "alist") ? "AList" : "OpenList");
			}
			AppServices.ToastMessage("已换用你自己的内核程序：" + openFileDialog.FileName);
			Refresh();
			RefreshBuiltinState();
		}
	}

	private void OpenRename()
	{
		AppServices.OpenRename();
	}

	private void ConfigBackup(bool backup)
	{
		string message;
		if (backup)
		{
			AppServices.AList.BackupConfig(out message);
		}
		else
		{
			AppServices.AList.RestoreConfig(out message);
		}
		Dialog.Info(Window.GetWindow(this), backup ? "配置备份" : "恢复配置", message);
	}

	public void Refresh()
	{
		KernelProcess aList = AppServices.AList;
		AppSettings settings = AppServices.Settings;
		bool isRunning = aList.IsRunning;
		_dot.Fill = (isRunning ? Ui.AppBrush("OkBrush") : Ui.AppBrush("DisabledBrush"));
		_statusText.Text = (isRunning ? "运行中" : "未运行");
		string text = (isRunning ? "停止" : "启动");
		if (!object.Equals(_startStop.Tag, text))
		{
			_startStop.Tag = text;
			_startStop.Content = Ui.Btn(text, () =>
			{
			}, "BtnPrimary", isRunning ? "stop" : "play").Content;
		}
		_startStop.Background = (isRunning ? Ui.AppBrush("DangerBrush") : Ui.AppBrush("AccentBrush"));
		_startStop.BorderBrush = _startStop.Background;
		if (_lanCache.Length == 0 || DateTime.Now - _lanCachedAt > TimeSpan.FromSeconds(30L))
		{
			_lanCache = LanIPv4Address();
			_lanCachedAt = DateTime.Now;
		}
		_lanAddress.Text = _lanCache;
		_kernelName.Text = aList.ExeDisplayName;
		_kernelName.Foreground = Ui.AppBrush("TextBrush");
		_resourceLine.Text = $"{aList.CpuText} · {aList.MemoryText} · PID {aList.PidText}";
		_uptimeLine.Text = aList.UptimeText;
		_statusDetail.Style = Ui.St("Caption");
		if (isRunning)
		{
			_statusDetail.Text = $"{aList.ExeDisplayName} · 端口 {settings.EffectivePort} · WebDAV 已就绪";
		}
		else if (!string.IsNullOrWhiteSpace(aList.LastError))
		{
			_statusDetail.Text = "内核没起来：" + aList.LastError + "\n完整输出在软件目录 logs\\kernel.log 和「日志」页；把这段发我就能定位。";
		}
		else
		{
			TextBlock statusDetail = _statusDetail;
			string text2;
			if (AppServices.UserStoppedKernel)
			{
				text2 = "内核已关闭（你手动停的）。点「启动」可以再开；本次运行期间不会自己起来。";
			}
			else
			{
				text2 = (settings.AutoStartServer ? "正在启动内核…（设置里勾了「打开软件后自动启动服务」；如果一直停在这里，点左侧「日志」看内核输出）" : "内核已关闭：点「启动」开始运行网盘内核（设置里可以勾「打开软件后自动启动服务」）。");
			}
			statusDetail.Text = text2;
		}
		_statusDetail.Foreground = (_statusDetail.Text.Contains("失败") ? Ui.AppBrush("DangerBrush") : Ui.AppBrush("TextSecondary"));
	}

	public static string LanIPv4Address()
	{
		try
		{
			List<(string, int)> list = new List<(string, int)>();
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
				{
					continue;
				}
				string text = (networkInterface.Name + " " + networkInterface.Description).ToLowerInvariant();
				bool flag = text.Contains("tun") || text.Contains("tap") || text.Contains("vpn") || text.Contains("clash") || text.Contains("wintun") || text.Contains("wireguard") || text.Contains("vethernet") || text.Contains("vmware") || text.Contains("virtualbox") || text.Contains("hyper-v") || text.Contains("vmnet") || text.Contains("docker") || text.Contains("loopback") || text.Contains("virtual");
				foreach (UnicastIPAddressInformation unicastAddress in networkInterface.GetIPProperties().UnicastAddresses)
				{
					if (unicastAddress.Address.AddressFamily != AddressFamily.InterNetwork)
					{
						continue;
					}
					string text2 = unicastAddress.Address.ToString();
					if (IPAddress.IsLoopback(unicastAddress.Address) || text2.StartsWith("169.254") || text2.StartsWith("198.18") || text2.StartsWith("198.19") || text2.StartsWith("0."))
					{
						continue;
					}
					int num = 0;
					if (text2.StartsWith("192.168."))
					{
						num = 100;
					}
					else if (text2.StartsWith("10."))
					{
						num = 90;
					}
					else
					{
						num = ((!IsPrivate172(text2)) ? 10 : 80);
					}
					if (flag)
					{
						num -= 60;
					}
					try
					{
						if (networkInterface.GetIPProperties().GatewayAddresses.Any((GatewayIPAddressInformation g) => g.Address != null && g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
						{
							num += 30;
						}
					}
					catch
					{
					}
					list.Add((text2, num));
				}
			}
			if (list.Count > 0)
			{
				return list.OrderByDescending(((string Ip, int Score) c) => c.Score).Select(((string Ip, int Score) c) => c.Ip).First();
			}
		}
		catch
		{
		}
		return "127.0.0.1";
	}

	private static bool IsPrivate172(string ip)
	{
		string[] array = ip.Split('.');
		int result;
		return array.Length == 4 && array[0] == "172" && int.TryParse(array[1], out result) && result >= 16 && result <= 31;
	}
}
