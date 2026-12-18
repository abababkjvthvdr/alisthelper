using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace AListHelper.Views;

public static class Ui
{
	public static FontFamily Font => ((FontFamily)(Application.Current?.TryFindResource("AppFont"))) ?? new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI, SimSun");

	public static FontFamily MonoFont => ((FontFamily)(Application.Current?.TryFindResource("MonoFont"))) ?? new FontFamily("Consolas, Microsoft YaHei UI");

	public static Brush Res(string key)
	{
		return AppBrush(key);
	}

	public static Brush AppBrush(string key)
	{
		return (Application.Current?.TryFindResource(key) as Brush) ?? Brushes.Gray;
	}

	public static Style? St(string key)
	{
		return Application.Current?.TryFindResource(key) as Style;
	}

	public static TextBlock Text(string text, string style = "Body")
	{
		return new TextBlock
		{
			Text = text,
			Style = St(style)
		};
	}

	public static TextBlock Title(string text)
	{
		return Text(text, "T1");
	}

	public static TextBlock Header(string text)
	{
		return Text(text, "Header");
	}

	public static TextBlock Body(string text)
	{
		return Text(text);
	}

	public static TextBlock Strong(string text)
	{
		return Text(text, "Strong");
	}

	public static TextBlock Caption(string text)
	{
		return Text(text, "Caption");
	}

	public static TextBlock Tiny(string text)
	{
		return Text(text, "Tiny");
	}

	public static TextBlock OneLine(string text)
	{
		return Text(text, "OneLine");
	}

	public static TextBlock OneLineStrong(string text)
	{
		return Text(text, "OneLineStrong");
	}

	public static TextBlock Status(string text, bool ok)
	{
		return new TextBlock
		{
			Text = text,
			Style = St("Caption"),
			Foreground = (ok ? AppBrush("OkBrush") : AppBrush("DangerBrush")),
			TextWrapping = TextWrapping.Wrap
		};
	}

	public static TextBlock Mono(string text)
	{
		return new TextBlock
		{
			Text = text,
			FontFamily = (((FontFamily)(Application.Current?.TryFindResource("MonoFont"))) ?? new FontFamily("Consolas")),
			FontSize = 12.0,
			Foreground = AppBrush("TextSecondary"),
			TextWrapping = TextWrapping.Wrap
		};
	}

	public static StackPanel V(double gap = 8.0)
	{
		return new StackPanel
		{
			Orientation = Orientation.Vertical,
			Margin = new Thickness(0.0),
			Tag = gap
		};
	}

	public static StackPanel H(double gap = 8.0)
	{
		return new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
	}

	public static StackPanel VStack(double gap, params UIElement[] children)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		for (int i = 0; i < children.Length; i++)
		{
			UIElement uIElement = children[i];
			if (uIElement is FrameworkElement frameworkElement && i > 0)
			{
				frameworkElement.Margin = new Thickness(frameworkElement.Margin.Left, frameworkElement.Margin.Top + gap, frameworkElement.Margin.Right, frameworkElement.Margin.Bottom);
			}
			stackPanel.Children.Add(uIElement);
		}
		return stackPanel;
	}

	public static StackPanel HStack(double gap, params UIElement[] children)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		for (int i = 0; i < children.Length; i++)
		{
			UIElement uIElement = children[i];
			if (uIElement is FrameworkElement frameworkElement && i > 0)
			{
				frameworkElement.Margin = new Thickness(gap, frameworkElement.Margin.Top, frameworkElement.Margin.Right, frameworkElement.Margin.Bottom);
			}
			stackPanel.Children.Add(uIElement);
		}
		return stackPanel;
	}

	public static Grid SpaceBetween(UIElement left, UIElement right)
	{
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		if (left is FrameworkElement frameworkElement)
		{
			frameworkElement.VerticalAlignment = VerticalAlignment.Center;
			frameworkElement.Margin = new Thickness(0.0);
		}
		if (right is FrameworkElement frameworkElement2)
		{
			frameworkElement2.VerticalAlignment = VerticalAlignment.Center;
			frameworkElement2.Margin = new Thickness(12.0, 0.0, 0.0, 0.0);
		}
		grid.Children.Add(left);
		Grid.SetColumn(right, 1);
		grid.Children.Add(right);
		return grid;
	}

	public static WrapPanel Wrap(double hGap = 8.0, double vGap = 6.0)
	{
		return new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
	}

	public static Border Card(params UIElement[] children)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		foreach (UIElement element in children)
		{
			stackPanel.Children.Add(element);
		}
		return new Border
		{
			Style = St("Card"),
			Child = stackPanel
		};
	}

	public static Expander Collapsible(string header, UIElement content, bool expanded = false)
	{
		return new Expander
		{
			Header = new TextBlock
			{
				Text = header,
				FontSize = 12.0,
				Foreground = AppBrush("TextSecondary"),
				VerticalAlignment = VerticalAlignment.Center
			},
			Content = content,
			IsExpanded = expanded,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			HorizontalContentAlignment = HorizontalAlignment.Stretch
		};
	}

	public static WrapPanel ButtonRow(params UIElement[] children)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		foreach (UIElement uIElement in children)
		{
			if (uIElement is FrameworkElement frameworkElement)
			{
				frameworkElement.Margin = new Thickness(frameworkElement.Margin.Left, 0.0, 8.0, 6.0);
			}
			wrapPanel.Children.Add(uIElement);
		}
		return wrapPanel;
	}

	public static Border CardStack(double gap, params UIElement[] children)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		for (int i = 0; i < children.Length; i++)
		{
			UIElement uIElement = children[i];
			if (uIElement is FrameworkElement frameworkElement && i > 0)
			{
				frameworkElement.Margin = new Thickness(frameworkElement.Margin.Left, frameworkElement.Margin.Top + gap, frameworkElement.Margin.Right, frameworkElement.Margin.Bottom);
			}
			stackPanel.Children.Add(uIElement);
		}
		return new Border
		{
			Style = St("Card"),
			Child = stackPanel
		};
	}

	public static Border Line()
	{
		return new Border
		{
			Style = St("HLine")
		};
	}

	public static Border VLine()
	{
		return new Border
		{
			Style = St("VLine"),
			VerticalAlignment = VerticalAlignment.Stretch
		};
	}

	public static StackPanel SectionHead(string icon, string title, string? caption = null, Brush? color = null)
	{
		StackPanel stackPanel = HStack(8.0, new IconGlyph
		{
			Kind = icon,
			Size = 18.0,
			Color = (color ?? AppBrush("AccentBrush"))
		}, Header(title));
		if (string.IsNullOrEmpty(caption))
		{
			return stackPanel;
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel2.Children.Add(stackPanel);
		TextBlock textBlock = Caption(caption);
		textBlock.Margin = new Thickness(26.0, 4.0, 0.0, 0.0);
		stackPanel2.Children.Add(textBlock);
		return stackPanel2;
	}

	public static TextBlock VText(string text)
	{
		return Caption(text);
	}

	public static Button Btn(string text, Action onClick, string style = "Btn", string? icon = null)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (icon != null)
		{
			stackPanel.Children.Add(new IconGlyph
			{
				Kind = icon,
				Size = 14.0,
				Color = ((style == "BtnPrimary") ? Brushes.White : AppBrush("TextSecondary")),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			});
		}
		stackPanel.Children.Add(new TextBlock
		{
			Text = text,
			FontFamily = (((FontFamily)(Application.Current?.TryFindResource("AppFont"))) ?? Font),
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.NoWrap
		});
		Button button = new Button
		{
			Content = stackPanel,
			Style = St(style),
			ToolTip = ((text.Length > 10) ? text : null)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			try
			{
				onClick();
			}
			catch (Exception ex)
			{
				Dialog.Error(NavHost.CurrentWindow, "操作失败", ex.Message);
			}
		};
		return button;
	}

	public static Button Link(string text, Action onClick)
	{
		return Btn(text, onClick, "BtnLink");
	}

	public static TextBox Box(string text = "", string placeholder = "", double width = double.NaN)
	{
		TextBox textBox = new TextBox
		{
			Text = text,
			Style = St("Tb"),
			Tag = placeholder
		};
		if (!double.IsNaN(width))
		{
			textBox.Width = width;
		}
		else
		{
			textBox.MinWidth = 160.0;
		}
		return textBox;
	}

	public static TextBox Multiline(string text = "", double height = 90.0, string placeholder = "")
	{
		return new TextBox
		{
			Text = text,
			Style = St("TbMultiline"),
			Height = height,
			Tag = placeholder
		};
	}

	public static PasswordBox Password(string text = "")
	{
		PasswordBox passwordBox = new PasswordBox
		{
			Style = St("Pw"),
			MinWidth = 160.0
		};
		passwordBox.Password = text;
		return passwordBox;
	}

	public static ComboBox Combo(IEnumerable<string> items, string? selected = null, double width = double.NaN)
	{
		ComboBox comboBox = new ComboBox
		{
			Style = St("Cb"),
			MinWidth = 120.0
		};
		foreach (string item in items)
		{
			comboBox.Items.Add(item);
		}
		if (selected != null && comboBox.Items.Contains(selected))
		{
			comboBox.SelectedItem = selected;
		}
		else if (comboBox.Items.Count > 0)
		{
			comboBox.SelectedIndex = 0;
		}
		if (!double.IsNaN(width))
		{
			comboBox.Width = width;
		}
		return comboBox;
	}

	public static CheckBox Check(string text, bool isChecked)
	{
		return new CheckBox
		{
			Content = text,
			IsChecked = isChecked,
			Style = St("Ck"),
			VerticalAlignment = VerticalAlignment.Center
		};
	}

	public static ToggleButton Switch(bool isOn)
	{
		return new ToggleButton
		{
			IsChecked = isOn,
			Style = St("Sw")
		};
	}

	public static Grid FormRow(string label, UIElement control, double labelWidth = 96.0, string? hint = null)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 3.0, 0.0, 3.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(labelWidth)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		TextBlock textBlock = Text(label);
		textBlock.Foreground = AppBrush("TextSecondary");
		textBlock.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		grid.Children.Add(textBlock);
		FrameworkElement frameworkElement = (FrameworkElement)control;
		frameworkElement.HorizontalAlignment = HorizontalAlignment.Left;
		frameworkElement.VerticalAlignment = VerticalAlignment.Center;
		Grid.SetColumn(frameworkElement, 1);
		grid.Children.Add(frameworkElement);
		if (!string.IsNullOrEmpty(hint))
		{
			TextBlock textBlock2 = Tiny(hint);
			textBlock2.Margin = new Thickness(labelWidth, 4.0, 0.0, 0.0);
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Vertical
			};
			stackPanel.Children.Add(grid);
			stackPanel.Children.Add(textBlock2);
			Grid grid2 = new Grid();
			grid2.Children.Add(stackPanel);
			return grid2;
		}
		return grid;
	}

	public static Border Badge(string text, Brush? fg = null, Brush? bg = null)
	{
		return new Border
		{
			Style = St("Badge"),
			Background = (bg ?? AppBrush("CardAltBrush")),
			Child = new TextBlock
			{
				Text = text,
				FontSize = 11.0,
				Foreground = (fg ?? AppBrush("TextSecondary")),
				TextWrapping = TextWrapping.NoWrap,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
	}

	public static Border InfoBox(string text, string kind = "info")
	{
		(Brush, Brush, string) tuple = kind switch
		{
			"error" => (AppBrush("DangerBrush"), AppBrush("DangerSoft"), "warn"), 
			"ok" => (AppBrush("OkBrush"), AppBrush("OkSoft"), "check"), 
			"warn" => (AppBrush("WarnBrush"), AppBrush("WarnSoft"), "warn"), 
			_ => (AppBrush("TextSecondary"), AppBrush("CardAltBrush"), "info"), 
		};
		Brush item = tuple.Item1;
		Brush item2 = tuple.Item2;
		string item3 = tuple.Item3;
		TextBlock element = new TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			Foreground = item,
			VerticalAlignment = VerticalAlignment.Top,
			LineHeight = 19.0
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		IconGlyph element2 = new IconGlyph
		{
			Kind = item3,
			Size = 15.0,
			Color = item,
			Margin = new Thickness(0.0, 2.0, 8.0, 0.0),
			VerticalAlignment = VerticalAlignment.Top
		};
		grid.Children.Add(element2);
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		return new Border
		{
			Background = item2,
			CornerRadius = new CornerRadius(7.0),
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
			Child = grid
		};
	}

	public static ScrollViewer Page(UIElement content, double padding = 20.0, double maxWidth = 1040.0)
	{
		Border border = new Border
		{
			Margin = new Thickness(padding),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Top
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		stackPanel.Children.Add(content);
		Border child = new Border
		{
			Child = stackPanel,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			MaxWidth = maxWidth
		};
		border.Child = child;
		return new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			VerticalAlignment = VerticalAlignment.Stretch,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Content = border,
			Background = AppBrush("BgBrush"),
			PanningMode = PanningMode.VerticalOnly
		};
	}

	public static StackPanel EmptyState(string icon, string text, string? hint = null)
	{
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(20.0)
		};
		IconGlyph element = new IconGlyph
		{
			Kind = icon,
			Size = 34.0,
			Color = AppBrush("BorderStrong"),
			HorizontalAlignment = HorizontalAlignment.Center
		};
		stackPanel.Children.Add(element);
		TextBlock textBlock = Text(text, "Caption");
		textBlock.HorizontalAlignment = HorizontalAlignment.Center;
		textBlock.TextAlignment = TextAlignment.Center;
		textBlock.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		if (!string.IsNullOrEmpty(hint))
		{
			TextBlock textBlock2 = Tiny(hint);
			textBlock2.HorizontalAlignment = HorizontalAlignment.Center;
			textBlock2.TextAlignment = TextAlignment.Center;
			stackPanel.Children.Add(textBlock2);
		}
		return stackPanel;
	}

	public static double ToDouble(string? s, double fallback)
	{
		double result;
		return double.TryParse(s, out result) ? result : fallback;
	}

	public static TextBlock Paragraph(string text, string style = "Body")
	{
		TextBlock textBlock = new TextBlock
		{
			Style = St(style),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
		};
		AppendRich(textBlock, text);
		return textBlock;
	}

	public static void AppendRich(TextBlock tb, string text)
	{
		FontFamily font = Font;
		int num = 0;
		FontWeight fontWeight = tb.FontWeight;
		while (num < text.Length)
		{
			int num2 = text.IndexOf("**", num, StringComparison.Ordinal);
			if (num2 < 0)
			{
				tb.Inlines.Add(new Run(text.Substring(num))
				{
					FontFamily = font
				});
				break;
			}
			int num3 = text.IndexOf("**", num2 + 2, StringComparison.Ordinal);
			if (num3 < 0)
			{
				tb.Inlines.Add(new Run(text.Substring(num))
				{
					FontFamily = font
				});
				break;
			}
			int num4;
			if (num2 > num)
			{
				InlineCollection inlines = tb.Inlines;
				num4 = num;
				inlines.Add(new Run(text.Substring(num4, num2 - num4))
				{
					FontFamily = font
				});
			}
			InlineCollection inlines2 = tb.Inlines;
			num4 = num2 + 2;
			inlines2.Add(new Run(text.Substring(num4, num3 - num4))
			{
				FontFamily = font,
				FontWeight = FontWeights.SemiBold
			});
			num = num3 + 2;
		}
		tb.FontWeight = fontWeight;
	}

	public static Grid KV(string key, string value, double keyWidth = 88.0)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 2.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(keyWidth)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		TextBlock textBlock = Caption(key);
		textBlock.Foreground = AppBrush("TextTertiary");
		textBlock.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		textBlock.VerticalAlignment = VerticalAlignment.Top;
		grid.Children.Add(textBlock);
		TextBlock textBlock2 = Body(string.IsNullOrEmpty(value) ? "—" : value);
		textBlock2.VerticalAlignment = VerticalAlignment.Top;
		Grid.SetColumn(textBlock2, 1);
		grid.Children.Add(textBlock2);
		return grid;
	}

	public static void Fill(FrameworkElement el, int row, int col, int columnSpan = 1)
	{
		Grid.SetRow(el, row);
		Grid.SetColumn(el, col);
		Grid.SetColumnSpan(el, columnSpan);
	}
}
