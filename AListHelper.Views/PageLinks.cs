using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace AListHelper.Views;

public sealed class PageLinks : UserControl
{
	private readonly StackPanel _list = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly TextBox _search = Ui.Box("", "搜索剧名 / 片名 / 链接");

	private readonly TextBlock _count = Ui.Caption("");

	private readonly ComboBox _scope = Ui.Combo(new string[3] { "全部", "剧集", "电影" }, "全部", 96.0);

	public PageLinks()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(new IconGlyph
		{
			Kind = "link",
			Size = 20.0,
			Color = Ui.AppBrush("AccentBrush"),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		});
		stackPanel2.Children.Add(Ui.Title("已保存链接"));
		stackPanel2.Children.Add(_count);
		stackPanel.Children.Add(stackPanel2);
		stackPanel.Children.Add(Ui.Caption("手动保存的剧集 / 电影链接都在这里。点「详情」可以改保存方式、已观看，或单独转存。"));
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 12.0, 0.0, 8.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		_search.MinWidth = 260.0;
		_search.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			SafeRender();
		};
		_scope.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			SafeRender();
		};
		stackPanel3.Children.Add(_scope);
		_search.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		stackPanel3.Children.Add(_search);
		stackPanel.Children.Add(stackPanel3);
		ScrollViewer element = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			MaxHeight = 620.0,
			Content = _list
		};
		stackPanel.Children.Add(element);
		Content = Ui.Page(Ui.Card(stackPanel));
		AppServices.Store.Changed += OnStoreChanged;
		Loaded += (object _, RoutedEventArgs _) =>
		{
			SafeRender();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			AppServices.Store.Changed -= OnStoreChanged;
		};
	}

	private void OnStoreChanged()
	{
		Dispatcher.BeginInvoke(new Action(SafeRender));
	}

	private void SafeRender()
	{
		try
		{
			Render();
		}
		catch (Exception ex)
		{
			Log.Warn("已保存链接页渲染失败：" + ex.Message);
		}
	}

	private void Render()
	{
		_list.Children.Clear();
		List<ManualShare> list = AppServices.Store.ManualShares.ToList();
		_count.Text = $"（{list.Count}）";
		int scope = _scope.SelectedIndex;
		string keyword = _search.Text.Trim();
		List<ManualShare> list2 = (from m in list
			where scope == 0 || ((scope == 1) ? (m.Folder == MediaFolder.Tv) : (m.Folder == MediaFolder.Movie))
			where keyword.Length == 0 || m.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase) || m.Url.Contains(keyword, StringComparison.OrdinalIgnoreCase)
			select m).ToList();
		if (list2.Count == 0)
		{
			_list.Children.Add(Ui.EmptyState("link", (list.Count == 0) ? "还没有保存的链接" : "没有匹配的链接", (list.Count == 0) ? "到「剧集链接 / 电影链接」里填写作品名和分享链接" : "换个关键词试试"));
			return;
		}
		foreach (ManualShare item in list2)
		{
			_list.Children.Add(new LinkCard(item, SafeRender));
		}
		if (list2.Count < list.Count)
		{
			_list.Children.Add(Ui.Tiny($"已筛选：显示 {list2.Count} / {list.Count} 条"));
		}
	}
}
