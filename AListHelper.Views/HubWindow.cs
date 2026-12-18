using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AListHelper.Views;

public sealed class HubWindow : NavHost
{
	private readonly TextBlock _quarkState = new TextBlock
	{
		Style = Ui.St("Tiny"),
		TextWrapping = TextWrapping.Wrap
	};

	private readonly Ellipse _quarkDot = new Ellipse
	{
		Width = 8.0,
		Height = 8.0,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly DispatcherTimer _timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(3L)
	};

	public PageSettings? SettingsPage => PageContent("设置") as PageSettings;

	public HubWindow()
		: base("AList Helper — 资源中心", "资源中心")
	{
		AddSidebarHeadAction("返回 AListHelper", "back", () =>
		{
			AppServices.ShowMainWindow();
			Hide();
		});
		AddPage("搜索", "search", () => new PageSearch(), selected: true);
		AddPage("剧集链接", "tv", () => new PageManual(MediaFolder.Tv));
		AddPage("电影链接", "movie", () => new PageManual(MediaFolder.Movie));
		AddPage("已保存链接", "link", () => new PageLinks());
		AddPage("推荐", "flame", () => new PageHot());
		AddPage("设置", "gear", () => new PageSettings());
		AddPage("Infuse 改名", "rename", () => new RenameHostView());
		Border border = new Border
		{
			Padding = new Thickness(14.0, 8.0, 12.0, 12.0)
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		_quarkDot.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(_quarkDot);
		wrapPanel.Children.Add(_quarkState);
		border.Child = wrapPanel;
		SetBottom(border);
		RefreshQuarkState();
		_timer.Tick += (object? _, EventArgs _) =>
		{
			RefreshQuarkState();
		};
		_timer.Start();
		Closing += (object? _, CancelEventArgs e) =>
		{
			e.Cancel = true;
			Hide();
			try
			{
				AppServices.ShowMainWindow();
			}
			catch (Exception ex)
			{
				Log.Warn("关闭资源中心时打开主窗口失败：" + ex.Message);
			}
		};
		Closed += (object? _, EventArgs _) =>
		{
			_timer.Stop();
		};
	}

	private void RefreshQuarkState()
	{
		bool isQuarkConnected = AppServices.Store.IsQuarkConnected;
		_quarkDot.Fill = (isQuarkConnected ? Ui.AppBrush("OkBrush") : Ui.AppBrush("WarnBrush"));
		_quarkState.Text = (isQuarkConnected ? "夸克已连接" : "夸克未连接");
		_quarkState.Foreground = Ui.AppBrush("TextSecondary");
	}

	public void OpenPage(string page)
	{
		string text = page switch
		{
			"hot" => "推荐", 
			"settings" => "设置", 
			"rename" => "Infuse 改名", 
			"series" => "剧集链接", 
			"movies" => "电影链接", 
			"links" => "已保存链接", 
			_ => "搜索", 
		};
		Show();
		WindowState = ((WindowState != WindowState.Minimized) ? WindowState : WindowState.Normal);
		Activate();
		SelectPage(text);
	}

	public void OpenSearch(string keyword)
	{
		OpenPage("search");
		if (PageContent("搜索") is PageSearch pageSearch)
		{
			pageSearch.SearchAsync(keyword);
		}
		else
		{
			AppServices.RaiseSearchRequested(keyword);
		}
	}
}
