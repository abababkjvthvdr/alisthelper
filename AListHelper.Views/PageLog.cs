using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AListHelper.Views;

public sealed class PageLog : UserControl
{
	private readonly TextBox _view = new TextBox
	{
		IsReadOnly = true,
		FontFamily = Ui.MonoFont,
		FontSize = 12.0,
		TextWrapping = TextWrapping.NoWrap,
		HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
		VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
		BorderThickness = new Thickness(0.0),
		Background = Brushes.White,
		Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
		AcceptsReturn = true,
		AcceptsTab = false,
		IsUndoEnabled = false,
		VerticalAlignment = VerticalAlignment.Stretch,
		HorizontalAlignment = HorizontalAlignment.Stretch
	};

	private readonly CheckBox _auto = Ui.Check("自动滚动到最新", isChecked: true);

	private long _kernelCursor;

	private long _cursor;

	private readonly DispatcherTimer _timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(1L)
	};

	public PageLog()
	{
		VerticalAlignment = VerticalAlignment.Stretch;
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		Button button = Ui.Btn("复制全部日志", CopyAll, "BtnPrimary", "copy");
		button.MinWidth = 150.0;
		button.MinHeight = 38.0;
		button.ToolTip = "内核输出 + App 日志一次复制到剪贴板，直接粘贴发送即可";
		wrapPanel.Children.Add(button);
		Button button2 = Ui.Btn("导出 TXT 文件", ExportTxt, "Btn", "download");
		button2.MinWidth = 150.0;
		button2.MinHeight = 38.0;
		button2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		button2.ToolTip = "保存到桌面（可另选位置），文件名带日期时间";
		wrapPanel.Children.Add(button2);
		Button button3 = Ui.Btn("打开日志目录", () =>
		{
			AppServices.OpenFolder(Log.Dir);
		}, "Btn", "folder");
		button3.MinHeight = 38.0;
		button3.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(button3);
		Button button4 = Ui.Btn("刷新", () =>
		{
			Pump();
			_view.ScrollToEnd();
		}, "Btn", "refresh");
		button4.MinHeight = 38.0;
		button4.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(button4);
		Grid element = Ui.SpaceBetween(Ui.HStack(8.0, new IconGlyph
		{
			Kind = "log",
			Size = 20.0,
			Color = Ui.AppBrush("AccentBrush")
		}, Ui.Title("日志"), Ui.Caption("App 日志 + 内核输出合并显示（按时间）")), Ui.ButtonRow(_auto, Ui.Btn("清空视图", () =>
		{
			_view.Clear();
		}), Ui.Btn("打开数据目录", () =>
		{
			AppServices.OpenFolder(AppServices.AList.DataDir);
		}, "Btn", "folder"), Ui.Btn("清空日志文件", () =>
		{
			if (!Dialog.Confirm(Window.GetWindow(this), "清空日志", "把 app.log 清空？滚动的备份 app.log.1 也会一起删除。"))
			{
				return;
			}
			try
			{
				string[] array = new string[2]
				{
					Log.LogPath,
					Log.LogPath + ".1"
				};
				foreach (string path in array)
				{
					if (File.Exists(path))
					{
						File.Delete(path);
					}
				}
				_cursor = 0L;
				_view.Clear();
			}
			catch (Exception ex)
			{
				Dialog.Error(Window.GetWindow(this), "清空失败", ex.Message);
			}
		}, "BtnDanger")));
		Border element2 = new Border
		{
			Background = Brushes.White,
			BorderBrush = Ui.AppBrush("BorderBrush0"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Child = _view,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			VerticalAlignment = VerticalAlignment.Stretch,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			ClipToBounds = true
		};
		Grid grid = new Grid
		{
			Margin = new Thickness(20.0)
		};
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		grid.Children.Add(wrapPanel);
		Grid.SetRow(wrapPanel, 0);
		grid.Children.Add(element);
		Grid.SetRow(element, 1);
		Grid.SetRow(element2, 2);
		grid.Children.Add(element2);
		Content = grid;
		_timer.Tick += (object? _, EventArgs _) =>
		{
			Pump();
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			if (_view.Text.Length == 0)
			{
				_view.Text = ReadCombinedTail(800);
				_cursor = CurrentLength(Log.LogPath);
				_kernelCursor = CurrentLength(AppServices.AList.KernelLogPath);
			}
			_timer.Start();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			_timer.Stop();
		};
	}

	private static long CurrentLength(string path)
	{
		try
		{
			return File.Exists(path) ? new FileInfo(path).Length : 0;
		}
		catch
		{
			return 0L;
		}
	}

	private static string ReadCombinedTail(int lines)
	{
		List<string> source = SafeReadLines(Log.LogPath, lines);
		List<string> source2 = SafeReadLines(AppServices.AList.KernelLogPath, lines);
		return MergeByTime(source.Select((string l) => "#" + l).Concat(source2.Select((string l) => "K" + l)));
	}

	private static List<string> SafeReadLines(string path, int maxLines)
	{
		try
		{
			if (!File.Exists(path))
			{
				return new List<string>();
			}
			string[] array = File.ReadAllLines(path);
			return array.Skip(Math.Max(0, array.Length - maxLines)).ToList();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static List<string> Split(string? text, string tag)
	{
		return string.IsNullOrEmpty(text) ? new List<string>() : (from l in text.Split('\n')
			where l.Length > 0
			select tag + l.TrimEnd('\r')).ToList();
	}

	private static string MergeByTime(IEnumerable<string> tagged)
	{
		List<(DateTime, int, string)> list = new List<(DateTime, int, string)>();
		DateTime dateTime = DateTime.MinValue;
		foreach (string item in tagged)
		{
			char c = ((item.Length > 0) ? item[0] : ' ');
			string text = ((item.Length > 0) ? item.Substring(1) : "");
			if (text.Trim().Length != 0)
			{
				DateTime dateTime2 = ParseTime(text, out var has);
				if (!has)
				{
					dateTime2 = dateTime;
				}
				else
				{
					dateTime = dateTime2;
				}
				list.Add((dateTime2, (c != '#') ? 1 : 0, text));
			}
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (var item2 in list.OrderBy(((DateTime T, int Tag, string Text) x) => x.T).ThenBy(((DateTime T, int Tag, string Text) x) => x.Tag))
		{
			stringBuilder.AppendLine((item2.Item2 == 1 && !item2.Item3.StartsWith("K", StringComparison.Ordinal)) ? ("[内核] " + KernelClean(item2.Item3)) : KernelClean(item2.Item3));
		}
		return stringBuilder.ToString().TrimEnd();
	}

	private static string KernelClean(string line)
	{
		return Regex.Replace(line, "\\x1b?\\[[0-9;]*m", "").Replace("\u001b", "");
	}

	private static DateTime ParseTime(string line, out bool has)
	{
		has = false;
		string text = line.TrimStart();
		if (text.Length >= 19 && DateTime.TryParse(text.Substring(0, 19), out var result))
		{
			has = true;
			return result;
		}
		if (text.Length >= 8 && TimeSpan.TryParse(text.Substring(0, 8), out var result2))
		{
			has = true;
			return DateTime.Today + result2;
		}
		return DateTime.MinValue;
	}

	private void CopyAll()
	{
		try
		{
			string text = Compose();
			if (string.IsNullOrWhiteSpace(text))
			{
				AppServices.ToastMessage("现在还没有日志");
				return;
			}
			Clipboard.SetText(text);
			AppServices.ToastMessage($"已复制全部日志（{text.Length / 1024} KB），直接粘到聊天里就行");
		}
		catch (Exception ex)
		{
			Dialog.Error(Window.GetWindow(this), "复制失败", ex.Message);
		}
	}

	private void ExportTxt()
	{
		try
		{
			string text = Compose();
			if (string.IsNullOrWhiteSpace(text))
			{
				AppServices.ToastMessage("现在还没有日志");
				return;
			}
			string text2 = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
			if (string.IsNullOrEmpty(text2) || !Directory.Exists(text2))
			{
				text2 = Log.Dir;
			}
			SaveFileDialog saveFileDialog = new SaveFileDialog
			{
				Title = "导出日志",
				Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",
				FileName = $"AListHelper-日志-{DateTime.Now:yyyyMMdd-HHmm}.txt",
				InitialDirectory = text2
			};
			if (saveFileDialog.ShowDialog() != true)
			{
				return;
			}
			File.WriteAllText(saveFileDialog.FileName, text, Encoding.UTF8);
			AppServices.ToastMessage("日志已导出：" + saveFileDialog.FileName);
			try
			{
				Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + saveFileDialog.FileName + "\"")
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			Dialog.Error(Window.GetWindow(this), "导出失败", ex.Message);
		}
	}

	private string Compose()
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("========== AListHelper 日志导出 " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ==========");
		stringBuilder.AppendLine("程序目录：" + AppContext.BaseDirectory);
		stringBuilder.AppendLine("配置目录：" + Log.Dir);
		stringBuilder.AppendLine("数据目录：" + AppServices.AList.DataDir);
		stringBuilder.AppendLine("内核程序：" + AppServices.AList.SelectedExecutablePath);
		stringBuilder.AppendLine("内核状态：" + (AppServices.AList.IsRunning ? "运行中" : "未运行") + (string.IsNullOrEmpty(AppServices.AList.LastError) ? "" : ("，" + AppServices.AList.LastError)));
		stringBuilder.AppendLine("内核版本：" + AppServices.KernelVersionsText);
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("说明：[内核] 开头的是 OpenList / AList 自己的输出，其余是 App 日志，按时间合并。");
		stringBuilder.AppendLine();
		stringBuilder.AppendLine((_view.Text.Length > 0) ? _view.Text : ReadCombinedTail(800));
		return stringBuilder.ToString();
	}

	private static string SafeRead(string path, int maxLines)
	{
		try
		{
			if (!File.Exists(path))
			{
				return "（没有内核日志文件）";
			}
			string[] array = File.ReadAllLines(path);
			return string.Join(Environment.NewLine, array.Skip(Math.Max(0, array.Length - maxLines)));
		}
		catch (Exception ex)
		{
			return "读取失败：" + ex.Message;
		}
	}

	private void Pump()
	{
		try
		{
			if (!IsVisible)
			{
				return;
			}
			string text = Log.ReadFrom(Log.LogPath, ref _cursor);
			string text2 = Log.ReadFrom(AppServices.AList.KernelLogPath, ref _kernelCursor);
			if (!string.IsNullOrEmpty(text) || !string.IsNullOrEmpty(text2))
			{
				string text3 = MergeByTime(Split(text, "#").Concat(Split(text2, "K")));
				if (text3.Length > 0)
				{
					_view.AppendText(text3 + Environment.NewLine);
				}
				if (_view.Text.Length > 400000)
				{
					TextBox view = _view;
					string text4 = _view.Text;
					view.Text = text4.Substring(text4.Length - 250000);
				}
				if (_auto.IsChecked == true)
				{
					_view.ScrollToEnd();
				}
			}
		}
		catch
		{
		}
	}
}
