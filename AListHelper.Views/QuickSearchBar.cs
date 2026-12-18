using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AListHelper.Views;

public sealed class QuickSearchBar : Border
{
	private readonly TextBox _input;

	private readonly TextBlock _status;

	public QuickSearchBar()
	{
		Background = Ui.AppBrush("CardBrush");
		BorderBrush = Ui.AppBrush("BorderBrush0");
		BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0);
		Padding = new Thickness(12.0, 8.0, 12.0, 6.0);
		_input = new TextBox
		{
			Style = Ui.St("Tb"),
			Tag = "搜剧 / 搜电影，回车搜索",
			MinHeight = 30.0,
			VerticalContentAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		Button el = Ui.Btn("搜索", Submit, "BtnPrimary", "search");
		Button button = Ui.Btn("资源中心", () =>
		{
			AppServices.OpenHub("hot");
		}, "Btn", "hub");
		button.ToolTip = "打开资源中心：搜索、追更、推荐、设置";
		Button button2 = Ui.Btn("Infuse 改名", () =>
		{
			AppServices.OpenRename();
		}, "Btn", "rename");
		button2.ToolTip = "按 Infuse 规则改名（原来的改名工具）";
		Button button3 = new Button
		{
			Style = Ui.St("BtnLink"),
			ToolTip = "设置：夸克登录、资源站、追更巡检",
			Content = new IconGlyph
			{
				Kind = "gear",
				Size = 16.0,
				Color = Ui.AppBrush("TextSecondary")
			},
			Width = 34.0,
			Height = 30.0,
			Padding = new Thickness(0.0)
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.OpenHub("settings");
		};
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			},
			Children = { (UIElement)_input }
		};
		FrameworkElement element = Wrap(el, 8.0, 0.0);
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		FrameworkElement element2 = Wrap(button, 8.0, 0.0);
		Grid.SetColumn(element2, 2);
		grid.Children.Add(element2);
		FrameworkElement element3 = Wrap(button2, 8.0, 0.0);
		Grid.SetColumn(element3, 3);
		grid.Children.Add(element3);
		FrameworkElement element4 = Wrap(button3, 4.0, 0.0);
		Grid.SetColumn(element4, 4);
		grid.Children.Add(element4);
		_status = new TextBlock
		{
			Style = Ui.St("Tiny"),
			Margin = new Thickness(2.0, 6.0, 0.0, 0.0),
			Text = "Ctrl+Shift+F 搜索 · Ctrl+Shift+R 资源中心设置 · Ctrl+Shift+K 打开 / 收起资源中心",
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(_status);
		Child = stackPanel;
		_input.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				Submit();
				e.Handled = true;
			}
		};
	}

	private static FrameworkElement Wrap(UIElement el, double left, double top)
	{
		if (el is FrameworkElement frameworkElement)
		{
			frameworkElement.VerticalAlignment = VerticalAlignment.Center;
			frameworkElement.Margin = new Thickness(left, top, 0.0, 0.0);
		}
		return new Border
		{
			Child = el,
			VerticalAlignment = VerticalAlignment.Center
		};
	}

	public void SetStatus(string text)
	{
		_status.Text = text;
	}

	public void Fill(string keyword)
	{
		_input.Text = keyword ?? "";
		FocusInput();
	}

	public void FocusSearch()
	{
		FocusInput();
	}

	public void FocusInput()
	{
		_input.Focus();
		_input.SelectAll();
	}

	private void Submit()
	{
		string text = _input.Text.Trim();
		if (text.Length == 0)
		{
			SetStatus("Ctrl+Shift+F 搜索 · Ctrl+Shift+R 资源中心设置 · Ctrl+Shift+K 打开 / 收起资源中心");
			FocusInput();
		}
		else if (!AppServices.AList.IsRunning)
		{
			SetStatus("内核还没启动：先到「仪表盘」点「启动」，再搜索");
			AppServices.ShowMainWindow();
		}
		else
		{
			SetStatus("正在搜索《" + text + "》…");
			AppServices.OpenHubAndSearch(text);
		}
	}
}
