using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace AListHelper.Views;

public class ChromeWindow : Window
{
	private const int DwmwaUseImmersiveDarkMode = 20;

	private const int DwmwaWindowCornerPreference = 33;

	public static readonly DependencyProperty TitleTextProperty = DependencyProperty.Register("TitleText", typeof(string), typeof(ChromeWindow), new PropertyMetadata(""));

	private FrameworkElement? _titleBar;

	private Border? _rootBorder;

	public string TitleText
	{
		get
		{
			return (string)GetValue(TitleTextProperty);
		}
		set
		{
			SetValue(TitleTextProperty, value);
		}
	}

	protected StackPanel TitleExtras { get; } = new StackPanel
	{
		Orientation = Orientation.Horizontal,
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
	};

	public Action? HideToTrayAction { get; set; }

	public Action? ShowInTaskbarAction { get; set; }

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

	public ChromeWindow()
	{
		WindowStyle = WindowStyle.None;
		AllowsTransparency = false;
		Background = (Brush)FindResourceSafe("BgBrush", Brushes.White);
		UseLayoutRounding = true;
		SnapsToDevicePixels = true;
		FontFamily = (FontFamily)FindResourceSafe("AppFont", new FontFamily("Microsoft YaHei UI"));
		TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
		TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
		WindowChrome.SetWindowChrome(this, new WindowChrome
		{
			CaptionHeight = 0.0,
			ResizeBorderThickness = new Thickness(4.0),
			GlassFrameThickness = new Thickness(0.0),
			CornerRadius = new CornerRadius(0.0),
			UseAeroCaptionButtons = false
		});
		ApplyTemplate();
	}

	private object FindResourceSafe(string key, object fallback)
	{
		return Application.Current?.TryFindResource(key) ?? fallback;
	}

	public void BuildShellPublic(string title, UIElement content, bool showMinimize = true, bool showMaximize = true, bool showClose = true)
	{
		BuildShell(title, content, showMinimize, showMaximize, showClose);
	}

	protected void BuildShell(string title, UIElement content, bool showMinimize = true, bool showMaximize = true, bool showClose = true)
	{
		TitleText = title;
		Title = title;
		TextBlock textBlock = new TextBlock();
		textBlock.Text = title;
		textBlock.Style = (Style)FindResourceSafe("Header", new Style(typeof(TextBlock)));
		textBlock.FontSize = 13.5;
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
		textBlock.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		TextBlock element = textBlock;
		IconGlyph element2 = new IconGlyph
		{
			Kind = "star",
			Size = 15.0,
			Color = (Brush)FindResourceSafe("AccentBrush", Brushes.SteelBlue),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(12.0, 0.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(element2);
		stackPanel.Children.Add(element);
		Grid grid = new Grid
		{
			Height = 38.0,
			Background = (Brush)FindResourceSafe("CardBrush", Brushes.White)
		};
		WindowChrome.SetIsHitTestVisibleInChrome(grid, hitTestVisible: true);
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(stackPanel);
		Grid.SetColumn(TitleExtras, 1);
		grid.Children.Add(TitleExtras);
		UIElement element3 = BuildCaptionButtons(showMinimize, showMaximize, showClose);
		Grid.SetColumn(element3, 2);
		grid.Children.Add(element3);
		grid.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
		{
			if ((e.ClickCount == 2) & showMaximize)
			{
				ToggleMaximize();
			}
			else if (e.ButtonState == MouseButtonState.Pressed)
			{
				DragMoveSafe();
			}
		};
		_titleBar = grid;
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(grid, Dock.Top);
		dockPanel.Children.Add(grid);
		Border element4 = new Border
		{
			Height = 1.0,
			Background = (Brush)FindResourceSafe("BorderBrush0", Brushes.LightGray)
		};
		DockPanel.SetDock(element4, Dock.Top);
		dockPanel.Children.Add(element4);
		dockPanel.Children.Add(content);
		_rootBorder = new Border
		{
			Background = Background,
			BorderBrush = (Brush)FindResourceSafe("BorderStrong", Brushes.Gray),
			BorderThickness = new Thickness(1.0),
			Child = dockPanel
		};
		Content = _rootBorder;
		StateChanged += (object? _, EventArgs _) =>
		{
			if (_rootBorder != null)
			{
				bool flag = WindowState == WindowState.Maximized;
				_rootBorder.BorderThickness = (flag ? new Thickness(0.0) : new Thickness(1.0));
				_rootBorder.Margin = (flag ? new Thickness(8.0, 8.0, 8.0, 8.0) : new Thickness(0.0));
			}
		};
	}

	private void DragMoveSafe()
	{
		try
		{
			if (WindowState != WindowState.Maximized)
			{
				DragMove();
			}
		}
		catch (InvalidOperationException)
		{
		}
	}

	private void ToggleMaximize()
	{
		WindowState = ((WindowState != WindowState.Maximized) ? WindowState.Maximized : WindowState.Normal);
	}

	private UIElement BuildCaptionButtons(bool min, bool max, bool close)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Background = Brushes.Transparent
		};
		if (min)
		{
			stackPanel.Children.Add(CaptionButton("min", () =>
			{
				WindowState = WindowState.Minimized;
			}, isClose: false));
		}
		if (HideToTrayAction != null)
		{
			stackPanel.Children.Add(CaptionButton("tray", HideToTrayAction, isClose: false));
		}
		if (ShowInTaskbarAction != null)
		{
			stackPanel.Children.Add(CaptionButton("show", ShowInTaskbarAction, isClose: false));
		}
		if (max)
		{
			stackPanel.Children.Add(CaptionButton("max", ToggleMaximize, isClose: false));
		}
		if (close)
		{
			stackPanel.Children.Add(CaptionButton("close", Close, isClose: true));
		}
		return stackPanel;
	}

	private Button CaptionButton(string kind, Action action, bool isClose)
	{
		string text = kind switch
		{
			"min" => "−", 
			"max" => "□", 
			"tray" => "▼", 
			"show" => "▲", 
			_ => "✕", 
		};
		TextBlock text2 = new TextBlock
		{
			Text = text,
			FontFamily = new FontFamily("Segoe UI Symbol, Segoe UI, Microsoft YaHei UI"),
			FontSize = ((kind == "min") ? 14 : 12),
			Foreground = (Brush)FindResourceSafe("TextBrush", Brushes.Black),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Button b = new Button
		{
			Width = 46.0,
			Height = 38.0,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Cursor = Cursors.Hand,
			Focusable = false,
			Content = text2,
			ToolTip = kind switch
			{
				"show" => (object)"在任务栏显示（从托盘回到桌面）", 
				"tray" => "缩到右下角托盘（右键图标：显示主窗口 / 停止内核 / 打开网页后台 / 退出）", 
				"max" => "最大化 / 还原", 
				"min" => "最小化到任务栏（点任务栏图标恢复）", 
				_ => "关闭（退出程序）", 
			}
		};
		WindowChrome.SetIsHitTestVisibleInChrome(b, hitTestVisible: true);
		b.Click += (object _, RoutedEventArgs _) =>
		{
			action();
		};
		if (isClose)
		{
			b.MouseEnter += (object _, MouseEventArgs _) =>
			{
				b.Background = new SolidColorBrush(Color.FromRgb(232, 17, 35));
				text2.Foreground = Brushes.White;
			};
			b.MouseLeave += (object _, MouseEventArgs _) =>
			{
				b.Background = Brushes.Transparent;
				text2.Foreground = (Brush)FindResourceSafe("TextBrush", Brushes.Black);
			};
		}
		else
		{
			b.MouseEnter += (object _, MouseEventArgs _) =>
			{
				b.Background = (Brush)FindResourceSafe("HoverBrush", Brushes.Gainsboro);
			};
			b.MouseLeave += (object _, MouseEventArgs _) =>
			{
				b.Background = Brushes.Transparent;
			};
		}
		if (kind == "max")
		{
			b.MouseDoubleClick += (object _, MouseButtonEventArgs _) =>
			{
				ToggleMaximize();
			};
		}
		return b;
	}

	private static ControlTemplate CreateFlatButtonTemplate()
	{
		ControlTemplate controlTemplate = new ControlTemplate(typeof(Button));
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border));
		frameworkElementFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
		frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
		frameworkElementFactory2.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		controlTemplate.VisualTree = frameworkElementFactory;
		return controlTemplate;
	}

	protected override void OnSourceInitialized(EventArgs e)
	{
		base.OnSourceInitialized(e);
		nint handle = new WindowInteropHelper(this).Handle;
		int attrValue = 2;
		try
		{
			DwmSetWindowAttribute(handle, 33, ref attrValue, 4);
		}
		catch
		{
		}
		int attrValue2 = 0;
		try
		{
			DwmSetWindowAttribute(handle, 20, ref attrValue2, 4);
		}
		catch
		{
		}
	}
}
