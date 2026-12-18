using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AListHelper.Views;

public sealed class TimePicker : Border
{
	private readonly TextBlock _hourText = new TextBlock
	{
		FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
		FontSize = 15.0,
		VerticalAlignment = VerticalAlignment.Center,
		Cursor = Cursors.Hand,
		Padding = new Thickness(4.0, 2.0, 2.0, 2.0),
		ToolTip = "点这里选「小时」，再用右边的 ▲▼ 加减小时"
	};

	private readonly TextBlock _minuteText = new TextBlock
	{
		FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
		FontSize = 15.0,
		VerticalAlignment = VerticalAlignment.Center,
		Cursor = Cursors.Hand,
		Padding = new Thickness(2.0, 2.0, 4.0, 2.0),
		ToolTip = "点这里选「分钟」，再用右边的 ▲▼ 加减分钟"
	};

	private readonly TextBlock _colon = new TextBlock
	{
		Text = ":",
		FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
		FontSize = 15.0,
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(0.0, 0.0, 0.0, 0.0)
	};

	private bool _hourSelected = true;

	private TimeSpan _value;

	private readonly int _step;

	public TimeSpan Value
	{
		get
		{
			return _value;
		}
		set
		{
			_value = Normalize(value);
			RefreshText();
		}
	}

	public int Hour => Value.Hours;

	public int Minute => Value.Minutes;

	public event Action<TimeSpan>? ValueChanged;

	public string Text()
	{
		return $"{_value.Hours:00}:{_value.Minutes:00}";
	}

	public TimePicker(TimeSpan? initial = null, int step = 5)
	{
		_value = Normalize(initial ?? DateTime.Now.TimeOfDay);
		SelectHour(hour: true);
		Background = Ui.AppBrush("CardAltBrush");
		CornerRadius = new CornerRadius(16.0);
		Padding = new Thickness(6.0, 3.0, 5.0, 3.0);
		HorizontalAlignment = HorizontalAlignment.Left;
		VerticalAlignment = VerticalAlignment.Center;
		Button element = ArrowButton("▲", "加（先点左边选小时或分钟）", () =>
		{
			Step(1, Keyboard.Modifiers);
		});
		Button element2 = ArrowButton("▼", "减（先点左边选小时或分钟）", () =>
		{
			Step(-1, Keyboard.Modifiers);
		});
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(element2);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		Border element3 = new Border
		{
			Background = Brushes.White,
			BorderBrush = Ui.AppBrush("BorderStrong"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(2.0, 0.0, 2.0, 0.0),
			Child = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center,
				Children = 
				{
					(UIElement)_hourText,
					(UIElement)_colon,
					(UIElement)_minuteText
				}
			}
		};
		_hourText.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			SelectHour(hour: true);
		};
		_minuteText.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			SelectHour(hour: false);
		};
		stackPanel2.Children.Add(element3);
		stackPanel2.Children.Add(stackPanel);
		Child = stackPanel2;
		_step = Math.Max(1, step);
		RefreshText();
	}

	private void SelectHour(bool hour)
	{
		_hourSelected = hour;
		Brush brush = Ui.AppBrush("AccentBrush");
		Brush brush2 = Ui.AppBrush("AccentSoft");
		Brush brush3 = Ui.AppBrush("TextBrush");
		_hourText.Foreground = (hour ? Brushes.White : brush3);
		_hourText.Background = (hour ? brush : Brushes.Transparent);
		_minuteText.Foreground = (hour ? brush3 : Brushes.White);
		_minuteText.Background = (hour ? Brushes.Transparent : brush);
	}

	private void RefreshText()
	{
		_hourText.Text = _value.Hours.ToString("00");
		_minuteText.Text = _value.Minutes.ToString("00");
	}

	private void Step(int dir, ModifierKeys mods)
	{
		int num;
		if ((mods & ModifierKeys.Shift) != 0)
		{
			num = dir * 60;
		}
		else
		{
			num = (_hourSelected ? (dir * 60) : (dir * _step));
		}
		Set(_value + TimeSpan.FromMinutes(num));
		RefreshText();
	}

	private void Set(TimeSpan v)
	{
		TimeSpan value = _value;
		_value = Normalize(v);
		if (_value != value)
		{
			ValueChanged?.Invoke(_value);
		}
	}

	private static TimeSpan Normalize(TimeSpan v)
	{
		double num = v.TotalMinutes;
		if (num < 0.0)
		{
			num += 1440.0;
		}
		if (num >= 1440.0)
		{
			num -= 1440.0 * Math.Floor(num / 1440.0);
		}
		int num2 = (int)Math.Round(num);
		return new TimeSpan(num2 / 60 % 24, num2 % 60, 0);
	}

	private static Button ArrowButton(string glyph, string tip, Action onClick)
	{
		Button button = new Button
		{
			Content = new TextBlock
			{
				Text = glyph,
				FontSize = 8.0,
				Foreground = Ui.AppBrush("TextSecondary"),
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			},
			Width = 22.0,
			Height = 14.0,
			MinWidth = 0.0,
			MinHeight = 0.0,
			Padding = new Thickness(0.0),
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0.0),
			Focusable = false,
			Cursor = Cursors.Hand,
			ToolTip = tip
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			onClick();
		};
		return button;
	}

	public static bool TryParseTime(string? text, out TimeSpan value)
	{
		return TimeText.TryParse(text, out value);
	}

	public override string ToString()
	{
		return Text();
	}
}
