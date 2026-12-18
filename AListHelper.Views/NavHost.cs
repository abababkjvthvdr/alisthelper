using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AListHelper.Views;

public class NavHost : ChromeWindow
{
	private readonly StackPanel _navItems = new StackPanel
	{
		Orientation = Orientation.Vertical,
		Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
	};

	private readonly Border _contentHost = new Border
	{
		Background = Ui.AppBrush("BgBrush")
	};

	private readonly StackPanel _sidebarHead = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly StackPanel _bottom = new StackPanel
	{
		Orientation = Orientation.Vertical,
		VerticalAlignment = VerticalAlignment.Bottom
	};

	private readonly Border _side = new Border
	{
		Width = 196.0,
		Background = Ui.AppBrush("SidebarBrush"),
		BorderBrush = Ui.AppBrush("BorderBrush0"),
		BorderThickness = new Thickness(0.0, 0.0, 1.0, 0.0)
	};

	private readonly List<(RadioButton button, Func<UIElement> factory, UIElement? created)> _pages = new List<(RadioButton, Func<UIElement>, UIElement)>();

	private int _current = -1;

	private static ControlTemplate? _linkTemplate;

	private UIElement? _topBar;

	public static NavHost? CurrentWindow { get; private set; }

	public event Action<string>? PageChanged;

	public NavHost(string windowTitle, string sidebarTitle, double width = 1180.0, double height = 780.0)
	{
		Width = width;
		Height = height;
		MinWidth = 880.0;
		MinHeight = 580.0;
		WindowStartupLocation = WindowStartupLocation.CenterScreen;
		Background = Ui.AppBrush("BgBrush");
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		DockPanel dockPanel2 = new DockPanel
		{
			LastChildFill = true
		};
		DockPanel.SetDock(_bottom, Dock.Bottom);
		dockPanel2.Children.Add(_bottom);
		TextBlock element = new TextBlock
		{
			Text = sidebarTitle,
			Style = Ui.St("OneLineStrong"),
			FontSize = 14.5,
			Margin = new Thickness(16.0, 16.0, 10.0, 6.0)
		};
		_sidebarHead.Children.Add(element);
		ScrollViewer element2 = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Content = _navItems
		};
		dockPanel2.Children.Add(element2);
		_side.Child = dockPanel2;
		DockPanel.SetDock(_side, Dock.Left);
		dockPanel.Children.Add(_side);
		_contentHost.HorizontalAlignment = HorizontalAlignment.Stretch;
		_contentHost.VerticalAlignment = VerticalAlignment.Stretch;
		dockPanel.Children.Add(_contentHost);
		BuildShell(windowTitle, dockPanel);
		_navItems.Children.Add(_sidebarHead);
		Loaded += (object _, RoutedEventArgs _) =>
		{
			CurrentWindow = this;
		};
		Closed += (object? _, EventArgs _) =>
		{
			if (CurrentWindow == this)
			{
				CurrentWindow = null;
			}
		};
	}

	public void AddSidebarHeadAction(string text, string icon, Action onClick)
	{
		Button button = new Button
		{
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Margin = new Thickness(8.0, 0.0, 8.0, 8.0),
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			Template = LinkTemplate(),
			Content = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Children = 
				{
					(UIElement)new IconGlyph
					{
						Kind = icon,
						Size = 14.0,
						Color = Ui.AppBrush("TextSecondary"),
						Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
					},
					(UIElement)new TextBlock
					{
						Text = text,
						FontSize = 12.5,
						VerticalAlignment = VerticalAlignment.Center,
						Foreground = Ui.AppBrush("TextSecondary")
					}
				}
			},
			ToolTip = text
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Safe(onClick);
		};
		_sidebarHead.Children.Add(button);
	}

	private static ControlTemplate LinkTemplate()
	{
		if (_linkTemplate != null)
		{
			return _linkTemplate;
		}
		ControlTemplate controlTemplate = new ControlTemplate(typeof(Button));
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border));
		frameworkElementFactory.Name = "bd";
		frameworkElementFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
		frameworkElementFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6.0));
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
		frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		controlTemplate.VisualTree = frameworkElementFactory;
		Trigger trigger = new Trigger
		{
			Property = UIElement.IsMouseOverProperty,
			Value = true
		};
		trigger.Setters.Add(new Setter(Border.BackgroundProperty, Ui.AppBrush("HoverBrush"), "bd"));
		controlTemplate.Triggers.Add(trigger);
		_linkTemplate = controlTemplate;
		return controlTemplate;
	}

	public RadioButton AddPage(string text, string icon, Func<UIElement> factory, bool selected = false)
	{
		IconGlyph iconGlyph = new IconGlyph
		{
			Kind = icon,
			Size = 15.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock element = new TextBlock
		{
			Text = text,
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		Border element2 = new Border
		{
			Width = 22.0,
			Child = iconGlyph,
			VerticalAlignment = VerticalAlignment.Center
		};
		DockPanel.SetDock(element2, Dock.Left);
		dockPanel.Children.Add(element2);
		dockPanel.Children.Add(element);
		RadioButton btn = new RadioButton
		{
			GroupName = "nav-" + Guid.NewGuid().ToString("N"),
			Style = Ui.St("NavBtn"),
			Content = dockPanel,
			Tag = text
		};
		try
		{
			iconGlyph.SetBinding(IconGlyph.ColorProperty, new Binding("Foreground")
			{
				Source = btn
			});
		}
		catch
		{
		}
		int myIndex = _pages.Count;
		_pages.Add((btn, factory, null));
		btn.Checked += (object _, RoutedEventArgs _) =>
		{
			foreach (var page in _pages)
			{
				if (page.button != btn && page.button.IsChecked == true)
				{
					page.button.IsChecked = false;
				}
			}
			ShowPage(myIndex);
		};
		btn.PreviewMouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			try
			{
				if (btn.IsChecked != true)
				{
					btn.IsChecked = true;
				}
				ShowPage(myIndex);
			}
			catch (Exception ex)
			{
				Log.Warn("导航点击失败：" + ex.Message);
			}
		};
		_navItems.Children.Add(btn);
		if (selected)
		{
			btn.IsChecked = true;
		}
		return btn;
	}

	public bool SelectPage(string text)
	{
		foreach (var page in _pages)
		{
			if ((string)page.button.Tag == text)
			{
				page.button.IsChecked = true;
				return true;
			}
		}
		return false;
	}

	public UIElement? PageContent(string text)
	{
		foreach (var page in _pages)
		{
			if ((string)page.button.Tag == text)
			{
				return page.created;
			}
		}
		return null;
	}

	private void ShowPage(int index)
	{
		if (index < 0 || index >= _pages.Count || (_current == index && _contentHost.Child != null))
		{
			return;
		}
		try
		{
			(RadioButton, Func<UIElement>, UIElement) tuple = _pages[index];
			if (tuple.Item3 == null)
			{
				tuple.Item3 = SafeCreate(tuple.Item2);
				_pages[index] = (tuple.Item1, tuple.Item2, tuple.Item3);
			}
			_current = index;
			_contentHost.Child = tuple.Item3;
			if (tuple.Item3 is FrameworkElement frameworkElement)
			{
				try
				{
					frameworkElement.Opacity = 0.0;
					frameworkElement.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(110L)));
				}
				catch
				{
					frameworkElement.Opacity = 1.0;
				}
			}
			PageChanged?.Invoke((string)tuple.Item1.Tag);
		}
		catch (Exception ex)
		{
			Log.Error($"切换页面失败（{index}）：" + ex);
			_current = index;
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(24.0)
			};
			dockPanel.Children.Add(Ui.InfoBox("这个页面打不开：" + ex.Message + "\n\n其它页面可以正常用；把日志里的这段发给我就能定位。", "error"));
			_contentHost.Child = dockPanel;
		}
	}

	private static UIElement SafeCreate(Func<UIElement> factory)
	{
		try
		{
			return factory();
		}
		catch (Exception ex)
		{
			DockPanel dockPanel = new DockPanel
			{
				Margin = new Thickness(24.0)
			};
			dockPanel.Children.Add(Ui.InfoBox("页面加载失败：" + ex.Message, "error"));
			return dockPanel;
		}
	}

	private static void Safe(Action a)
	{
		try
		{
			a();
		}
		catch (Exception ex)
		{
			Dialog.Error(CurrentWindow, "出错了", ex.Message);
		}
	}

	public void SetBottom(UIElement? el)
	{
		_bottom.Children.Clear();
		if (el != null)
		{
			_bottom.Children.Add(el);
		}
	}

	public void SetSidebarTitle(string text)
	{
		if (_sidebarHead.Children.Count > 0 && _sidebarHead.Children[0] is TextBlock textBlock)
		{
			textBlock.Text = text;
		}
	}

	public void SetTopBar(UIElement? bar)
	{
		DockPanel dockPanel = ((Content is Border { Child: DockPanel child }) ? child : null);
		if (dockPanel == null)
		{
			return;
		}
		if (_topBar != null)
		{
			dockPanel.Children.Remove(_topBar);
			_topBar = null;
		}
		if (bar == null)
		{
			return;
		}
		_topBar = bar;
		if (dockPanel.Children[dockPanel.Children.Count - 1] is Border border2)
		{
			DockPanel dockPanel2 = new DockPanel
			{
				LastChildFill = true
			};
			DockPanel.SetDock(bar, Dock.Top);
			dockPanel2.Children.Add(bar);
			UIElement child2 = border2.Child;
			if (child2 != null)
			{
				dockPanel2.Children.Add(child2);
			}
			border2.Child = dockPanel2;
		}
	}

	public void SetSidebarVisible(bool visible)
	{
		_side.Visibility = ((!visible) ? Visibility.Collapsed : Visibility.Visible);
	}

	public static void Show(NavHost w)
	{
		if (w.IsVisible)
		{
			w.Activate();
		}
		else
		{
			w.Show();
		}
	}
}
