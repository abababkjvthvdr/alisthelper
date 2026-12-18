using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AListHelper.Views;

public sealed class FolderPickerDialog
{
	public sealed class TimedPick
	{
		public string Root { get; set; } = "";

		public bool MovieMode { get; set; }

		public string Time { get; set; } = "03:30";
	}

	private sealed class FolderPicker
	{
		private readonly Window? _owner;

		private readonly string _title;

		private readonly bool _allowRoot;

		private readonly bool _timedMode;

		private readonly RenameBrowser _browser = new RenameBrowser();

		private readonly TextBlock _path = new TextBlock
		{
			Style = Ui.St("OneLineStrong"),
			FontFamily = Ui.MonoFont,
			FontSize = 12.5,
			VerticalAlignment = VerticalAlignment.Center
		};

		private readonly TextBlock _status = Ui.Caption("正在读取…");

		private readonly ListBox _list = new ListBox
		{
			Style = Ui.St("Lb"),
			Height = 330.0
		};

		private readonly Button _up = Ui.Btn("← 上一级", () =>
		{
		});

		private readonly Button _root = Ui.Btn("根目录", () =>
		{
		}, "Btn", "folder");

		private readonly Button _pickTv = Ui.Btn("＋ 剧集模式", () =>
		{
		}, "Btn", "tv");

		private readonly Button _pickMovie = Ui.Btn("＋ 电影模式", () =>
		{
		}, "Btn", "movie");

		private TimedPick? _result;

		private string? _single;

		private bool _closed;

		private Window? _dlg;

		public string DefaultTime { get; set; } = "03:30";

		public FolderPicker(Window? owner, string title, string? startPath, bool allowRoot, bool timedMode)
		{
			_owner = owner;
			_title = title;
			_allowRoot = allowRoot;
			_timedMode = timedMode;
		}

		private string NormStart()
		{
			return "/";
		}

		public string? ShowForPath()
		{
			Window window = Build();
			window.ShowDialog();
			return _closed ? _single : null;
		}

		public TimedPick? ShowForTimed()
		{
			Window window = Build();
			window.ShowDialog();
			return _result;
		}

		private Window Build()
		{
			_up.Click += (object _, RoutedEventArgs _) =>
			{
				NavigateAsync(RenameBrowser.Parent(_browser.Current));
			};
			_root.Click += (object _, RoutedEventArgs _) =>
			{
				NavigateAsync("/");
			};
			_list.MouseDoubleClick += (object _, MouseButtonEventArgs _) =>
			{
				BrowseEntry browseEntry = Selected();
				if (browseEntry != null)
				{
					NavigateAsync(browseEntry.Path);
				}
			};
			_list.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				UpdateSelectionText();
			};
			if (_timedMode)
			{
				ContextMenu contextMenu = new ContextMenu();
				MenuItem menuItem = new MenuItem
				{
					Header = "按「剧集模式」定时改名（点后选时间）"
				};
				menuItem.Click += (object _, RoutedEventArgs _) =>
				{
					ChooseModeAsync(movie: false);
				};
				MenuItem menuItem2 = new MenuItem
				{
					Header = "按「电影模式」定时改名（点后选时间）"
				};
				menuItem2.Click += (object _, RoutedEventArgs _) =>
				{
					ChooseModeAsync(movie: true);
				};
				contextMenu.Items.Add(menuItem);
				contextMenu.Items.Add(menuItem2);
				_list.ContextMenu = contextMenu;
				_list.PreviewMouseRightButtonDown += (object _, MouseButtonEventArgs e) =>
				{
					ListBoxItem listBoxItem = FindItem(e.OriginalSource as DependencyObject);
					if (listBoxItem != null)
					{
						_list.SelectedItem = listBoxItem;
					}
				};
				_pickTv.Click += (object _, RoutedEventArgs _) =>
				{
					ChooseModeAsync(movie: false);
				};
				_pickMovie.Click += (object _, RoutedEventArgs _) =>
				{
					ChooseModeAsync(movie: true);
				};
			}
			WrapPanel wrapPanel = new WrapPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
			};
			_up.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
			_root.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
			wrapPanel.Children.Add(_up);
			wrapPanel.Children.Add(_root);
			if (_timedMode)
			{
				_pickTv.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
				_pickMovie.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
				wrapPanel.Children.Add(_pickTv);
				wrapPanel.Children.Add(_pickMovie);
			}
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Vertical
			};
			stackPanel.Children.Add(wrapPanel);
			stackPanel.Children.Add(new Border
			{
				Background = Ui.AppBrush("CardAltBrush"),
				CornerRadius = new CornerRadius(6.0),
				Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
				Child = _path,
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			});
			stackPanel.Children.Add(_list);
			stackPanel.Children.Add(_status);
			stackPanel.Children.Add(Ui.Caption(_timedMode ? "双击进文件夹；选好文件夹后点「＋ 剧集模式 / ＋ 电影模式」或直接右键它，再选时间，就加进定时改名。" : "双击进文件夹；选中后点「用这个文件夹」。"));
			Window dlg = Dialog.BuildWindow(_owner, _title, stackPanel, _timedMode ? "关闭" : "用这个文件夹", "取消", out Button okBtn, out Button _);
			_dlg = dlg;
			dlg.Width = 760.0;
			if (_timedMode)
			{
				okBtn.Content = "关闭";
				okBtn.Click += (object _, RoutedEventArgs _) =>
				{
					dlg.DialogResult = false;
				};
			}
			else
			{
				okBtn.Click += (object _, RoutedEventArgs _) =>
				{
					BrowseEntry browseEntry = Selected();
					if (browseEntry != null)
					{
						_single = browseEntry.Path;
						_closed = true;
						dlg.DialogResult = true;
					}
					else if (_allowRoot && _browser.Current.Length > 0)
					{
						_single = _browser.Current;
						_closed = true;
						dlg.DialogResult = true;
					}
					else
					{
						_status.Text = "先选中一个文件夹";
						_status.Foreground = Ui.AppBrush("DangerBrush");
					}
				};
			}
			dlg.Loaded += (object _, RoutedEventArgs _) =>
			{
				NavigateAsync(NormStart());
			};
			return dlg;
		}

		private void UpdateSelectionText()
		{
			BrowseEntry browseEntry = Selected();
			if (browseEntry != null)
			{
				_status.Text = "已选：" + browseEntry.Path;
				_status.Foreground = Ui.AppBrush("TextSecondary");
			}
		}

		private BrowseEntry? Selected()
		{
			return (_list.SelectedItem as ListBoxItem)?.Tag as BrowseEntry;
		}

		private static ListBoxItem? FindItem(DependencyObject? d)
		{
			while (d != null)
			{
				if (d is ListBoxItem result)
				{
					return result;
				}
				d = VisualTreeHelper.GetParent(d);
			}
			return null;
		}

		private async Task NavigateAsync(string target)
		{
			_status.Text = "正在读取：" + target;
			_status.Foreground = Ui.AppBrush("TextSecondary");
			BrowseResult r = await _browser.ListAsync(target).ConfigureAwait(continueOnCapturedContext: true);
			if (!r.Ok)
			{
				_status.Text = "读取失败：" + r.Message;
				_status.Foreground = Ui.AppBrush("DangerBrush");
				return;
			}
			_path.Text = ((_browser.Current == "/") ? "/（根目录）" : _browser.Current);
			_list.Items.Clear();
			foreach (BrowseEntry e in r.Entries.Where((BrowseEntry x) => x.IsDirectory))
			{
				DockPanel row = new DockPanel
				{
					LastChildFill = true
				};
				IconGlyph icon = new IconGlyph
				{
					Kind = "folder",
					Size = 15.0,
					Color = Ui.AppBrush("AccentBrush"),
					Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
				};
				DockPanel.SetDock(icon, Dock.Left);
				row.Children.Add(icon);
				row.Children.Add(new TextBlock
				{
					Text = e.Name,
					FontSize = 13.0,
					VerticalAlignment = VerticalAlignment.Center
				});
				_list.Items.Add(new ListBoxItem
				{
					Content = row,
					Tag = e
				});
			}
			if (_list.Items.Count == 0)
			{
				_list.Items.Add(new ListBoxItem
				{
					Content = Ui.Caption("（这个目录下面没有子文件夹）"),
					IsEnabled = false
				});
			}
			_up.IsEnabled = _browser.Current != "/";
			_status.Text = r.Message + (_timedMode ? " · 双击进入，右键选模式" : " · 双击文件夹进入");
		}

		private Task ChooseModeAsync(bool movie)
		{
			BrowseEntry browseEntry = Selected();
			if (browseEntry == null)
			{
				_status.Text = "先点一个文件夹（或右键文件夹）再选模式";
				_status.Foreground = Ui.AppBrush("DangerBrush");
				return Task.CompletedTask;
			}
			TimeSpan value = TimeSpan.FromHours(3.5);
			if (TimePicker.TryParseTime(DefaultTime, out var value2))
			{
				value = value2;
			}
			TimePicker picker = new TimePicker(value);
			TextBlock element = Ui.Caption("文件夹：" + browseEntry.Path + "\n模式：" + (movie ? "电影模式（片名 + 年份）" : "剧集模式（剧名 s01e01）"));
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Vertical
			};
			stackPanel.Children.Add(element);
			stackPanel.Children.Add(Ui.Caption("每天几点跑？"));
			picker.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
			stackPanel.Children.Add(picker);
			if (!Dialog.PromptCustom(_owner, "定时改名：选时间", "", stackPanel, () => picker.Text(), out string result))
			{
				return Task.CompletedTask;
			}
			if (!TimePicker.TryParseTime(result, out var _))
			{
				result = "03:30";
			}
			_result = new TimedPick
			{
				Root = browseEntry.Path,
				MovieMode = movie,
				Time = result
			};
			_closed = true;
			try
			{
				if (_dlg != null)
				{
					_dlg.DialogResult = true;
				}
			}
			catch
			{
				try
				{
					_dlg?.Close();
				}
				catch
				{
				}
			}
			return Task.CompletedTask;
		}
	}

	public static string? Pick(Window? owner, string title, string? startPath = null, bool allowRoot = true)
	{
		FolderPicker folderPicker = new FolderPicker(owner, title, startPath, allowRoot, timedMode: false);
		return folderPicker.ShowForPath();
	}

	public static TimedPick? PickTimed(Window? owner, string title, string? startPath = null, string defaultTime = "03:30")
	{
		FolderPicker folderPicker = new FolderPicker(owner, title, startPath, allowRoot: true, timedMode: true)
		{
			DefaultTime = defaultTime
		};
		return folderPicker.ShowForTimed();
	}
}
