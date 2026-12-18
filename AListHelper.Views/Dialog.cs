using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace AListHelper.Views;

public static class Dialog
{
	private sealed class MessageWindow : ChromeWindow
	{
		public void BuildShellForMessage(string title, UIElement content)
		{
			BuildShellPublic(title, content, showMinimize: false, showMaximize: false);
		}
	}

	public static void Info(Window? owner, string title, string message)
	{
		Show(owner, title, WrapMessage(message), "info", "确定", null);
	}

	public static void Warn(Window? owner, string title, string message)
	{
		Show(owner, title, WrapMessage(message), "warn", "知道了", null);
	}

	public static void Error(Window? owner, string title, string message)
	{
		Show(owner, title, WrapMessage(message), "error", "知道了", null);
	}

	public static void Success(Window? owner, string title, string message)
	{
		Show(owner, title, WrapMessage(message), "ok", "好的", null);
	}

	public static bool Confirm(Window? owner, string title, string message, string okText = "确定", string cancelText = "取消")
	{
		return Show(owner, title, WrapMessage(message), "info", okText, cancelText) == true;
	}

	public static string? Prompt(Window? owner, string title, string label, string initial = "", string placeholder = "", bool multiline = false)
	{
		TextBox tb = null;
		TextBox area = null;
		UIElement uIElement;
		if (multiline)
		{
			area = Ui.Multiline(initial, 110.0, placeholder);
			uIElement = area;
		}
		else
		{
			tb = Ui.Box(initial, placeholder);
			tb.MinWidth = 400.0;
			uIElement = tb;
		}
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		TextBlock element = Ui.Caption(label);
		stackPanel.Children.Add(element);
		((FrameworkElement)uIElement).Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel.Children.Add(uIElement);
		TextBlock err = Ui.Status("", ok: false);
		err.Visibility = Visibility.Collapsed;
		err.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel.Children.Add(err);
		string result = null;
		MessageWindow dlg = Build(owner, title, stackPanel, "info", "确定", "取消", out Button okBtn, out Button _);
		okBtn.Click += (object _, RoutedEventArgs _) =>
		{
			string text = Read();
			if (text.Length == 0)
			{
				err.Text = "内容不能为空";
				err.Visibility = Visibility.Visible;
			}
			else
			{
				if (multiline)
				{
					string[] array = text.Split('\n');
					for (int i = 0; i < array.Length; i++)
					{
						array[i] = array[i].Trim();
					}
					text = string.Join("\n", array).Trim();
				}
				result = text;
				dlg.DialogResult = true;
			}
		};
		if (tb != null)
		{
			tb.KeyDown += (object _, KeyEventArgs e) =>
			{
				if (e.Key == Key.Return)
				{
					okBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
					e.Handled = true;
				}
			};
			tb.Loaded += (object _, RoutedEventArgs _) =>
			{
				tb.Focus();
				tb.SelectAll();
			};
		}
		else
		{
			area.Loaded += (object _, RoutedEventArgs _) =>
			{
				area.Focus();
			};
		}
		return (dlg.ShowDialog() == true) ? result : null;
		string Read()
		{
			return multiline ? area.Text.Trim() : tb.Text.Trim();
		}
	}

	public static Task TrackProgress(Window? owner, string title, Func<IProgress<string>, Task<string>> work)
	{
		TaskCompletionSource tcs = new TaskCompletionSource();
		TextBlock status = Ui.Caption("正在准备…");
		ProgressBar bar = new ProgressBar
		{
			IsIndeterminate = true,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(status);
		stackPanel.Children.Add(bar);
		MessageWindow dlg = Build(owner, title, stackPanel, "info", "关闭", null, out Button okBtn, out Button _);
		okBtn.IsEnabled = false;
		okBtn.Click += (object _, RoutedEventArgs _) =>
		{
			dlg.DialogResult = true;
		};
		Progress<string> progress = new Progress<string>((string x) =>
		{
			status.Text = x;
		});
		dlg.Loaded += async (object _, RoutedEventArgs _) =>
		{
			try
			{
				string result = await work(progress);
				status.Text = result;
				status.Foreground = Ui.AppBrush("TextBrush");
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				status.Text = "失败了：" + ex2.Message;
				status.Foreground = Ui.AppBrush("DangerBrush");
			}
			finally
			{
				bar.Visibility = Visibility.Collapsed;
				okBtn.IsEnabled = true;
				dlg.Title = title + "（已完成）";
			}
		};
		dlg.Closed += (object? _, EventArgs _) =>
		{
			tcs.TrySetResult();
		};
		dlg.ShowDialog();
		return tcs.Task;
	}

	public static string? Choose(Window? owner, string title, string message, (string Text, string Value)[] buttons, string? cancelText = "取消")
	{
		MessageWindow dlg = Build(owner, title, WrapMessage(message), "info", (buttons.Length != 0) ? buttons[0].Text : "确定", cancelText, out Button okBtn, out Button _);
		string result = null;
		StackPanel stackPanel = (StackPanel)((Border)((DockPanel)((Border)dlg.Content).Child).Children[0]).Child;
		if (okBtn.Parent is StackPanel stackPanel2)
		{
			foreach (Button item3 in stackPanel2.Children.OfType<Button>().ToList())
			{
				stackPanel2.Children.Remove(item3);
			}
			for (int i = 0; i < buttons.Length; i++)
			{
				(string Text, string Value) tuple = buttons[i];
				string item = tuple.Text;
				string item2 = tuple.Value;
				string v = item2;
				Button button = Ui.Btn(item, () =>
				{
					result = v;
					dlg.DialogResult = true;
				}, (v == "quit") ? "BtnDanger" : "BtnPrimary");
				button.MinWidth = 88.0;
				button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
				stackPanel2.Children.Add(button);
			}
			if (!string.IsNullOrEmpty(cancelText))
			{
				Button button2 = Ui.Btn(cancelText, () =>
				{
					dlg.DialogResult = false;
				});
				button2.MinWidth = 88.0;
				button2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
				stackPanel2.Children.Add(button2);
			}
		}
		dlg.ShowDialog();
		return result;
	}

	public static bool PromptCustom(Window? owner, string title, string label, UIElement control, Func<string> read, out string result)
	{
		result = "";
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(Ui.Caption(label));
		FrameworkElement frameworkElement = (FrameworkElement)control;
		frameworkElement.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		stackPanel.Children.Add(frameworkElement);
		stackPanel.Children.Add(Ui.Tiny("点右边的 ▲ / ▼ 调时间（Shift 调小时）；也可以直接在框里打 0530 按回车。"));
		MessageWindow dlg = Build(owner, title, stackPanel, "info", "确定", "取消", out Button okBtn, out Button _);
		string picked = null;
		okBtn.Click += (object _, RoutedEventArgs _) =>
		{
			picked = read();
			dlg.DialogResult = true;
		};
		bool result2 = dlg.ShowDialog() == true && picked != null;
		result = picked ?? "";
		return result2;
	}

	public static bool Custom(Window? owner, string title, UIElement content, string okText = "确定", string? cancelText = "取消", Action<Window>? onOk = null, double width = 560.0)
	{
		MessageWindow dlg = Build(owner, title, content, "info", okText, cancelText, out Button okBtn, out Button _);
		dlg.Width = width;
		okBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (onOk != null)
			{
				try
				{
					onOk(dlg);
				}
				catch (Exception ex)
				{
					MessageBox.Show(dlg, ex.Message, "出错了");
					return;
				}
			}
			dlg.DialogResult = true;
		};
		return dlg.ShowDialog() == true;
	}

	private static TextBlock WrapMessage(string message)
	{
		return new TextBlock
		{
			Text = message,
			TextWrapping = TextWrapping.Wrap,
			FontFamily = Ui.Font,
			FontSize = 13.0,
			LineHeight = 21.0,
			Foreground = (((Brush)(Application.Current?.TryFindResource("TextBrush"))) ?? Brushes.Black)
		};
	}

	private static bool? Show(Window? owner, string title, UIElement content, string kind, string okText, string? cancelText)
	{
		MessageWindow dlg = Build(owner, title, content, kind, okText, cancelText, out Button okBtn, out Button _);
		okBtn.Click += (object _, RoutedEventArgs _) =>
		{
			dlg.DialogResult = true;
		};
		return dlg.ShowDialog();
	}

	public static Window BuildWindow(Window? owner, string title, UIElement content, string okText, string? cancelText, out Button okBtn, out Button? cancelBtn)
	{
		return Build(owner, title, content, "info", okText, cancelText, out okBtn, out cancelBtn);
	}

	private static MessageWindow Build(Window? owner, string title, UIElement content, string kind, string okText, string? cancelText, out Button okBtn, out Button? cancelBtn)
	{
		MessageWindow dlg = new MessageWindow
		{
			Title = title,
			Width = 540.0,
			SizeToContent = SizeToContent.Height,
			MaxHeight = 820.0,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false,
			WindowStartupLocation = ((owner == null || !owner.IsVisible) ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner),
			Owner = ((owner != null && owner.IsVisible) ? owner : null)
		};
		okBtn = Ui.Btn(okText, () =>
		{
		}, "BtnPrimary");
		okBtn.MinWidth = 84.0;
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		stackPanel.Children.Add(okBtn);
		cancelBtn = null;
		if (!string.IsNullOrEmpty(cancelText))
		{
			cancelBtn = Ui.Btn(cancelText, () =>
			{
			});
			cancelBtn.MinWidth = 84.0;
			cancelBtn.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
			cancelBtn.Click += (object _, RoutedEventArgs _) =>
			{
				dlg.DialogResult = false;
			};
			stackPanel.Children.Add(cancelBtn);
		}
		ScrollViewer element = new ScrollViewer
		{
			Content = content,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			MaxHeight = 560.0,
			Margin = new Thickness(20.0, 16.0, 20.0, 8.0)
		};
		Border element2 = new Border
		{
			Padding = new Thickness(20.0, 10.0, 20.0, 16.0),
			Background = (((Brush)(Application.Current?.TryFindResource("CardBrush"))) ?? Brushes.White),
			Child = stackPanel
		};
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};
		DockPanel.SetDock(element2, Dock.Bottom);
		dockPanel.Children.Add(element2);
		dockPanel.Children.Add(element);
		dlg.BuildShellForMessage(title, dockPanel);
		return dlg;
	}
}
