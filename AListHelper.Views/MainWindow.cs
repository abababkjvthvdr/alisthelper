using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AListHelper.Views;

public sealed class MainWindow : NavHost
{
	private readonly StackPanel _toastHost = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private DispatcherTimer? _toastTimer;

	private bool _exiting;

	private QuickSearchBar? _searchBar;

	public MainWindow()
		: base("AList Helper", "AList Helper", 1120.0, 760.0)
	{
		AddPage("仪表盘", "eye", () => new PageMain(), selected: true);
		AddPage("搜索", "search", () => new PageSearch());
		AddPage("剧集链接", "tv", () => new PageManual(MediaFolder.Tv));
		AddPage("电影链接", "movie", () => new PageManual(MediaFolder.Movie));
		AddPage("已保存链接", "link", () => new PageLinks());
		AddPage("推荐", "flame", () => new PageHot());
		AddPage("设置", "gear", () => new PageSettings());
		AddPage("Infuse 改名", "rename", () => new RenameHostView());
		AddPage("日志", "log", () => new PageLog());
		QuickSearchBar searchBar = new QuickSearchBar();
		SetTopBar(searchBar);
		_searchBar = searchBar;
		AppServices.MainSearchFocus = () =>
		{
			SelectPage("搜索");
			searchBar.FocusSearch();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			GlobalShortcuts.Install(this);
		};
		Border bottom = new Border
		{
			Padding = new Thickness(14.0, 10.0, 12.0, 12.0),
			Child = BuildStartupFooter()
		};
		SetBottom(bottom);
		AppServices.Toast += OnToast;
		HideToTrayAction = () =>
		{
			Hide();
			AppServices.ToastMessage("已缩到右下角托盘；右键托盘图标可以「显示主窗口 / 停止内核 / 打开网页后台 / 退出」");
		};
		ShowInTaskbarAction = () =>
		{
			Show();
			WindowState = WindowState.Normal;
			Activate();
		};
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (!_exiting)
			{
				e.Cancel = true;
				if (AppServices.Settings.MinimizeToTrayOnClose)
				{
					Hide();
					AppServices.ToastMessage("已缩到右下角托盘（内核继续运行）；想完全退出：右键托盘图标 → 退出，或在仪表盘取消「退出时缩到托盘」再点 ✕");
				}
				else
				{
					_exiting = true;
					AppServices.Shutdown();
					Application.Current.Shutdown();
				}
			}
		};
	}

	private UIElement BuildStartupFooter()
	{
		CheckBox ck = new CheckBox
		{
			Content = "开机自动启动",
			IsChecked = AppServices.Settings.LaunchAtLogin,
			Style = Ui.St("Ck"),
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		ck.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.SetLaunchAtLogin(ck.IsChecked == true);
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(ck);
		TextBlock textBlock = Ui.Tiny("版本 1.1.2 · Windows");
		textBlock.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		return stackPanel;
	}

	private void OnToast(string text)
	{
		Dispatcher.BeginInvoke((Action)(() =>
		{
			_toastHost.Children.Clear();
			Border element = new Border
			{
				Background = Ui.AppBrush("TextBrush"),
				CornerRadius = new CornerRadius(8.0),
				Padding = new Thickness(14.0, 8.0, 14.0, 8.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0),
				HorizontalAlignment = HorizontalAlignment.Right,
				Child = new TextBlock
				{
					Text = text,
					Foreground = Brushes.White,
					FontSize = 12.5,
					TextWrapping = TextWrapping.Wrap,
					MaxWidth = 420.0
				}
			};
			_toastHost.Children.Add(element);
			_toastTimer?.Stop();
			_toastTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromSeconds(2.5)
			};
			_toastTimer.Tick += (object? _, EventArgs _) =>
			{
				_toastTimer?.Stop();
				_toastHost.Children.Clear();
			};
			_toastTimer.Start();
		}));
	}
}
