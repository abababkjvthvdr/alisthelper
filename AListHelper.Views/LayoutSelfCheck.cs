using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AListHelper.Views;

public static class LayoutSelfCheck
{
	private static readonly StringBuilder Report = new StringBuilder();

	private static Visual? _windowVisual;

	public static string LogPath => Path.Combine(AppSettings.Dir, "ui-check.log");

	public static int Run(params (double w, double h)[] sizes)
	{
		if (sizes.Length == 0)
		{
			sizes = new (double, double)[3]
			{
				(1600.0, 1000.0),
				(1180.0, 780.0),
				(900.0, 600.0)
			};
		}
		Directory.CreateDirectory(AppSettings.Dir);
		int num = 0;
		(double, double)[] array = sizes;
		for (int i = 0; i < array.Length; i++)
		{
			(double, double) tuple = array[i];
			double item = tuple.Item1;
			double item2 = tuple.Item2;
			num += CheckWindow($"主窗口 {item}x{item2}", () => new MainWindow(), item, item2, new string[9] { "仪表盘", "搜索", "剧集链接", "电影链接", "已保存链接", "推荐", "设置", "Infuse 改名", "日志" });
			num += CheckWindow($"资源中心 {item}x{item2}", () => new HubWindow(), item, item2, new string[7] { "搜索", "剧集链接", "电影链接", "已保存链接", "推荐", "设置", "Infuse 改名" });
		}
		num += CheckWindow("Infuse 改名窗口 1100x780", () => new RenameWindow(), 1100.0, 780.0, Array.Empty<string>());
		Report.AppendLine();
		Report.AppendLine((num == 0) ? "结论：全部通过（没有重叠 / 截断 / 空白）" : $"结论：发现 {num} 处问题，见上");
		try
		{
			File.WriteAllText(LogPath, Report.ToString());
		}
		catch
		{
		}
		return (num != 0) ? 2 : 0;
	}

	private static int CheckWindow(string name, Func<ChromeWindow> factory, double w, double h, string[] pages)
	{
		int num = 0;
		ChromeWindow chromeWindow = null;
		try
		{
			chromeWindow = factory();
			chromeWindow.Width = w;
			chromeWindow.Height = h;
			chromeWindow.WindowStartupLocation = WindowStartupLocation.Manual;
			chromeWindow.Left = -20000.0;
			chromeWindow.Top = -20000.0;
			chromeWindow.ShowInTaskbar = false;
			chromeWindow.Show();
			Pump();
			num += InspectPage(name ?? "", chromeWindow);
			if (pages.Length != 0 && chromeWindow is NavHost navHost)
			{
				foreach (string text in pages)
				{
					navHost.SelectPage(text);
					Pump(150);
					num += InspectPage(name + " / " + text, chromeWindow);
				}
			}
		}
		catch (Exception ex)
		{
			StringBuilder report = Report;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(10, 3, report);
			handler.AppendLiteral("[");
			handler.AppendFormatted(name);
			handler.AppendLiteral("] 打开失败：");
			handler.AppendFormatted(ex.GetType().Name);
			handler.AppendLiteral(": ");
			handler.AppendFormatted(ex.Message);
			report.AppendLine(ref handler);
			num++;
		}
		finally
		{
			try
			{
				chromeWindow?.Close();
			}
			catch
			{
			}
			Pump();
		}
		return num;
	}

	private static void Pump(int ms = 80)
	{
		DispatcherFrame frame = new DispatcherFrame();
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(ms)
		};
		timer.Tick += (object? _, EventArgs _) =>
		{
			timer.Stop();
			frame.Continue = false;
		};
		timer.Start();
		Dispatcher.PushFrame(frame);
	}

	private static int InspectPage(string where, ChromeWindow win)
	{
		int num = 0;
		_windowVisual = win.Content as Visual;
		if (!(win.Content is DependencyObject node))
		{
			return 0;
		}
		List<(FrameworkElement, string, Rect)> list = new List<(FrameworkElement, string, Rect)>();
		List<(FrameworkElement, Rect)> list2 = new List<(FrameworkElement, Rect)>();
		Walk(node, list, list2);
		StringBuilder report;
		StringBuilder.AppendInterpolatedStringHandler handler;
		foreach (var (frameworkElement, s, rect) in list)
		{
			if (rect.Width < 1.0 || rect.Height < 1.0 || !(frameworkElement is TextBlock textBlock))
			{
				continue;
			}
			if (textBlock.TextWrapping == TextWrapping.NoWrap && textBlock.ActualWidth > 0.0)
			{
				double num2 = textBlock.ActualWidth + (double)((textBlock.TextTrimming != TextTrimming.None) ? 6 : 0);
				FormattedText formattedText = new FormattedText(textBlock.Text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(textBlock.FontFamily, textBlock.FontStyle, textBlock.FontWeight, textBlock.FontStretch), textBlock.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(textBlock).PixelsPerDip);
				if (formattedText.WidthIncludingTrailingWhitespace > num2 + 2.0 && textBlock.TextTrimming == TextTrimming.None)
				{
					report = Report;
					StringBuilder stringBuilder = report;
					handler = new StringBuilder.AppendInterpolatedStringHandler(23, 4, report);
					handler.AppendLiteral("[");
					handler.AppendFormatted(where);
					handler.AppendLiteral("] 文字被裁切：\"");
					handler.AppendFormatted(Short(s));
					handler.AppendLiteral("\" 需要 ");
					handler.AppendFormatted(formattedText.WidthIncludingTrailingWhitespace, "0");
					handler.AppendLiteral("px，只有 ");
					handler.AppendFormatted(num2, "0");
					handler.AppendLiteral("px");
					stringBuilder.AppendLine(ref handler);
					num++;
				}
			}
			if (!double.IsNaN(textBlock.Height) && textBlock.ActualHeight + 1.0 < MeasureTextHeight(textBlock))
			{
				report = Report;
				StringBuilder stringBuilder2 = report;
				handler = new StringBuilder.AppendInterpolatedStringHandler(17, 2, report);
				handler.AppendLiteral("[");
				handler.AppendFormatted(where);
				handler.AppendLiteral("] 文字被截断（高度不够）：\"");
				handler.AppendFormatted(Short(s));
				handler.AppendLiteral("\"");
				stringBuilder2.AppendLine(ref handler);
				num++;
			}
		}
		for (int i = 0; i < list.Count; i++)
		{
			for (int j = i + 1; j < list.Count; j++)
			{
				(FrameworkElement, string, Rect) tuple2 = list[i];
				(FrameworkElement, string, Rect) tuple3 = list[j];
				if (!IsAncestor(tuple2.Item1, tuple3.Item1) && !IsAncestor(tuple3.Item1, tuple2.Item1) && !HasCommonAncestorThatContainsBoth(tuple2.Item1, tuple3.Item1))
				{
					Rect rect2 = Rect.Intersect(tuple2.Item3, tuple3.Item3);
					if (!rect2.IsEmpty && !(rect2.Width < 2.0) && !(rect2.Height < 2.0) && tuple2.Item2.Trim().Length != 0 && tuple3.Item2.Trim().Length != 0)
					{
						report = Report;
						StringBuilder stringBuilder3 = report;
						handler = new StringBuilder.AppendInterpolatedStringHandler(22, 5, report);
						handler.AppendLiteral("[");
						handler.AppendFormatted(where);
						handler.AppendLiteral("] 文字重叠：\"");
						handler.AppendFormatted(Short(tuple2.Item2));
						handler.AppendLiteral("\" 与 \"");
						handler.AppendFormatted(Short(tuple3.Item2));
						handler.AppendLiteral("\" 交叠 ");
						handler.AppendFormatted(rect2.Width, "0");
						handler.AppendLiteral("x");
						handler.AppendFormatted(rect2.Height, "0");
						handler.AppendLiteral("px");
						stringBuilder3.AppendLine(ref handler);
						num++;
					}
				}
			}
		}
		Rect rect3 = new Rect(0.0, 0.0, win.ActualWidth, win.ActualHeight);
		foreach (var (frameworkElement2, rect4) in list2)
		{
			if (!(frameworkElement2 is ScrollViewer) && !HasScrollableAncestor(frameworkElement2) && (rect4.Right > rect3.Right + 1.0 || rect4.Bottom > rect3.Bottom + 1.0))
			{
				report = Report;
				StringBuilder stringBuilder4 = report;
				handler = new StringBuilder.AppendInterpolatedStringHandler(23, 8, report);
				handler.AppendLiteral("[");
				handler.AppendFormatted(where);
				handler.AppendLiteral("] 控件超出窗口：");
				handler.AppendFormatted(frameworkElement2.GetType().Name);
				handler.AppendLiteral(" 在 (");
				handler.AppendFormatted(rect4.X, "0");
				handler.AppendLiteral(",");
				handler.AppendFormatted(rect4.Y, "0");
				handler.AppendLiteral(",");
				handler.AppendFormatted(rect4.Width, "0");
				handler.AppendLiteral("x");
				handler.AppendFormatted(rect4.Height, "0");
				handler.AppendLiteral(")，窗口 ");
				handler.AppendFormatted(rect3.Width, "0");
				handler.AppendLiteral("x");
				handler.AppendFormatted(rect3.Height, "0");
				stringBuilder4.AppendLine(ref handler);
				num++;
			}
		}
		Rect? rect5 = FindContentArea(win);
		if (rect5.HasValue && rect5.Value.Width > 400.0 && rect5.Value.Height > 300.0 && list2.Count > 0)
		{
			Rect? rect6 = FindBlank(rect5.Value, list2, 260.0, 220.0);
			if (rect6.HasValue)
			{
				report = Report;
				StringBuilder stringBuilder5 = report;
				handler = new StringBuilder.AppendInterpolatedStringHandler(26, 5, report);
				handler.AppendLiteral("[");
				handler.AppendFormatted(where);
				handler.AppendLiteral("] 出现大片空白：");
				handler.AppendFormatted(rect6.Value.Width, "0");
				handler.AppendLiteral("x");
				handler.AppendFormatted(rect6.Value.Height, "0");
				handler.AppendLiteral(" 区域没有任何控件（位置 ");
				handler.AppendFormatted(rect6.Value.X, "0");
				handler.AppendLiteral(",");
				handler.AppendFormatted(rect6.Value.Y, "0");
				handler.AppendLiteral("）");
				stringBuilder5.AppendLine(ref handler);
				num++;
			}
		}
		report = Report;
		StringBuilder stringBuilder6 = report;
		handler = new StringBuilder.AppendInterpolatedStringHandler(24, 4, report);
		handler.AppendLiteral("[");
		handler.AppendFormatted(where);
		handler.AppendLiteral("] 检查了 ");
		handler.AppendFormatted(list.Count);
		handler.AppendLiteral(" 个文字元素、");
		handler.AppendFormatted(list2.Count);
		handler.AppendLiteral(" 个控件，问题 ");
		handler.AppendFormatted(num);
		handler.AppendLiteral(" 处");
		stringBuilder6.AppendLine(ref handler);
		return num;
	}

	private static double MeasureTextHeight(TextBlock tb)
	{
		TextBlock textBlock = new TextBlock
		{
			Text = tb.Text,
			FontFamily = tb.FontFamily,
			FontSize = tb.FontSize,
			FontWeight = tb.FontWeight,
			TextWrapping = tb.TextWrapping,
			Padding = tb.Padding,
			Width = ((tb.ActualWidth > 0.0) ? tb.ActualWidth : 400.0)
		};
		textBlock.Measure(new Size(textBlock.Width, double.PositiveInfinity));
		return textBlock.DesiredSize.Height;
	}

	private static string Short(string s)
	{
		return (s.Length <= 40) ? s.Replace("\n", " ") : (s.Substring(0, 40).Replace("\n", " ") + "…");
	}

	private static bool HasCommonAncestorThatContainsBoth(DependencyObject a, DependencyObject b)
	{
		HashSet<DependencyObject> hashSet = new HashSet<DependencyObject>();
		for (DependencyObject parent = VisualTreeHelper.GetParent(a); parent != null; parent = VisualTreeHelper.GetParent(parent))
		{
			hashSet.Add(parent);
		}
		for (DependencyObject parent2 = VisualTreeHelper.GetParent(b); parent2 != null; parent2 = VisualTreeHelper.GetParent(parent2))
		{
			if (hashSet.Contains(parent2))
			{
				return parent2 is Panel || parent2 is Border || parent2 is ContentControl || parent2 is Decorator;
			}
		}
		return false;
	}

	private static bool IsAncestor(DependencyObject a, DependencyObject b)
	{
		for (DependencyObject dependencyObject = b; dependencyObject != null; dependencyObject = VisualTreeHelper.GetParent(dependencyObject))
		{
			if (dependencyObject == a)
			{
				return true;
			}
		}
		return false;
	}

	private static bool HasScrollableAncestor(DependencyObject el)
	{
		for (DependencyObject dependencyObject = el; dependencyObject != null; dependencyObject = VisualTreeHelper.GetParent(dependencyObject))
		{
			if (dependencyObject is ScrollViewer { VerticalScrollBarVisibility: >ScrollBarVisibility.Disabled })
			{
				return true;
			}
		}
		return false;
	}

	private static Rect? FindContentArea(Window win)
	{
		if (win.Content is FrameworkElement { ActualWidth: >0.0 } frameworkElement)
		{
			return new Rect(0.0, 0.0, frameworkElement.ActualWidth, frameworkElement.ActualHeight);
		}
		return null;
	}

	private static Rect? FindBlank(Rect area, List<(FrameworkElement el, Rect rect)> all, double minW, double minH)
	{
		for (double num = area.Top; num + minH <= area.Bottom; num += 40.0)
		{
			for (double num2 = area.Left; num2 + minW <= area.Right; num2 += 40.0)
			{
				Rect probe = new Rect(num2, num, minW, minH);
				if (!all.Any(((FrameworkElement el, Rect rect) a) => a.rect.IntersectsWith(probe) && a.rect.Width > 0.0 && a.rect.Height > 0.0))
				{
					return probe;
				}
			}
		}
		return null;
	}

	private static void Walk(DependencyObject node, List<(FrameworkElement el, string text, Rect rect)> texts, List<(FrameworkElement el, Rect rect)> all)
	{
		int childrenCount = VisualTreeHelper.GetChildrenCount(node);
		for (int i = 0; i < childrenCount; i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(node, i);
			if (child is FrameworkElement { IsVisible: not false, ActualWidth: >0.0, ActualHeight: >0.0 } frameworkElement)
			{
				Rect rect = new Rect(0.0, 0.0, frameworkElement.ActualWidth, frameworkElement.ActualHeight);
				try
				{
					if (_windowVisual != null && frameworkElement.IsDescendantOf(_windowVisual))
					{
						Point location = frameworkElement.TransformToAncestor(_windowVisual).Transform(new Point(0.0, 0.0));
						rect = new Rect(location, new Size(frameworkElement.ActualWidth, frameworkElement.ActualHeight));
					}
				}
				catch
				{
				}
				all.Add((frameworkElement, rect));
				FrameworkElement frameworkElement2 = frameworkElement;
				string text;
				if (frameworkElement2 is TextBlock textBlock)
				{
					text = textBlock.Text;
				}
				else if (frameworkElement2 is TextBox textBox)
				{
					text = textBox.Text;
				}
				else
				{
					text = ((!(frameworkElement2 is ContentControl { Content: string content })) ? null : content);
				}
				string text2 = text;
				if (!string.IsNullOrWhiteSpace(text2))
				{
					texts.Add((frameworkElement, text2, rect));
				}
			}
			Walk(child, texts, all);
		}
	}
}
