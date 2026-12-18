using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AListHelper.Views;

public sealed class PageWatch : UserControl
{
	private readonly TextBox _newTitle = Ui.Box("", "添加要追的剧名（会自动去资源站找）");

	private readonly ComboBox _newFolder = Ui.Combo(new string[2] { "剧集", "电影" }, "剧集", 100.0);

	private readonly StackPanel _list = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly StackPanel _body = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly TextBlock _status = Ui.Caption("");

	private readonly TextBlock _nextRun = Ui.Caption("");

	private readonly CheckBox _patrolOn;

	private readonly StackPanel _timeline = new StackPanel
	{
		Orientation = Orientation.Vertical,
		Visibility = Visibility.Visible
	};

	private readonly StackPanel _times = new StackPanel
	{
		Orientation = Orientation.Horizontal
	};

	private readonly TextBlock _timelineEmpty = Ui.Tiny("");

	private bool _running;

	private string _busyId = "";

	private bool _historyOpen;

	private TimePicker? _newTimePicker;

	public PageWatch()
	{
		_patrolOn = Ui.Check("定时巡检", AppServices.Settings.PatrolEnabled);
		_patrolOn.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.PatrolEnabled = _patrolOn.IsChecked == true;
			AppServices.Settings.Save();
			AppServices.Watch.Restart();
			RefreshFooter();
		};
		Build();
		AppServices.Store.Changed += OnChanged;
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Render();
			RefreshFooter();
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			AppServices.Store.Changed -= OnChanged;
		};
	}

	private void OnChanged()
	{
		Dispatcher.BeginInvoke((Action)(() =>
		{
			Render();
			RefreshFooter();
		}));
	}

	private void Build()
	{
		StackPanel body = _body;
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		Grid grid = new Grid();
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
		grid.Children.Add(_newTitle);
		_newFolder.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		Grid.SetColumn(_newFolder, 1);
		grid.Children.Add(_newFolder);
		Button button = Ui.Btn("添加", () =>
		{
			AddAsync();
		}, "BtnPrimary", "plus");
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		Grid.SetColumn(button, 2);
		grid.Children.Add(button);
		_newTitle.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				_ = AddAsync();
				e.Handled = true;
			}
		};
		stackPanel.Children.Add(grid);
		TextBlock textBlock = Ui.Tiny("只写作品名就行；添加后会按名字去 TMDB 取海报，巡检时自动去资源站找新集。");
		textBlock.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel2.Children.Add(Ui.Title("追更"));
		TextBlock textBlock2 = Ui.Caption("定时去资源站找新集 → 自动转存到网盘 → 按 Infuse 规则改名 → 推送 Bark");
		textBlock2.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		stackPanel2.Children.Add(textBlock2);
		stackPanel2.Children.Add(stackPanel);
		body.Children.Add(Ui.Card(stackPanel2));
		body.Children.Add(_list);
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		_patrolOn.Margin = new Thickness(0.0, 0.0, 12.0, 6.0);
		wrapPanel.Children.Add(_patrolOn);
		_nextRun.Margin = new Thickness(0.0, 0.0, 12.0, 6.0);
		wrapPanel.Children.Add(_nextRun);
		wrapPanel.Children.Add(MkBtn("显示 / 隐藏时间点", () =>
		{
			_timeline.Visibility = ((_timeline.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
			RenderTimes();
		}));
		wrapPanel.Children.Add(MkBtn("记录", () =>
		{
			_historyOpen = !_historyOpen;
			Render();
		}));
		wrapPanel.Children.Add(MkBtn("立即巡检", () =>
		{
			CheckAllAsync();
		}, "BtnPrimary"));
		body.Children.Add(Ui.Card(wrapPanel));
		_times.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		_timeline.Children.Add(Ui.Strong("每天巡检的时间点"));
		TextBlock textBlock3 = Ui.Tiny("到点自动去资源站找新集并转存，找到就推送 Bark。时间点可以随便加，不限个数（比如 08:00 / 12:30 / 18:00 / 21:00 各一次）。");
		textBlock3.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		_timeline.Children.Add(textBlock3);
		_timeline.Children.Add(_times);
		_timelineEmpty.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		_timeline.Children.Add(_timelineEmpty);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		_newTimePicker = new TimePicker(DateTime.Now.AddMinutes(30.0).TimeOfDay)
		{
			Margin = new Thickness(0.0, 0.0, 8.0, 6.0)
		};
		stackPanel3.Children.Add(_newTimePicker);
		stackPanel3.Children.Add(Ui.Btn("添加时间点", AddTime, "Btn", "plus"));
		Button button2 = Ui.Btn("恢复默认（10:00 / 20:00）", () =>
		{
			AppServices.Settings.PatrolTimes = new string[2] { "10:00", "20:00" };
			AppServices.Settings.Save();
			AppServices.Watch.Restart();
			RenderTimes();
			RefreshFooter();
		});
		button2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		stackPanel3.Children.Add(button2);
		_timeline.Children.Add(stackPanel3);
		body.Children.Add(new Border
		{
			Child = _timeline,
			Style = Ui.St("Card")
		});
		body.Children.Add(_status);
		Content = Ui.Page(body);
	}

	private Button MkBtn(string text, Action a, string style = "Btn")
	{
		Button button = Ui.Btn(text, a, style);
		button.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
		return button;
	}

	public void RefreshFooter()
	{
		AppSettings settings = AppServices.Settings;
		_patrolOn.IsChecked = settings.PatrolEnabled;
		string[] array = settings.PatrolTimes ?? Array.Empty<string>();
		TextBlock nextRun = _nextRun;
		string text;
		if (settings.PatrolEnabled)
		{
			text = ((array.Length == 0) ? "还没有时间点：先加一个，不然开了开关也不会巡检" : AppServices.Watch.NextRunText);
		}
		else
		{
			text = "定时巡检已关闭";
		}
		nextRun.Text = text;
		_nextRun.Foreground = ((settings.PatrolEnabled && array.Length == 0) ? Ui.AppBrush("WarnBrush") : Ui.AppBrush("TextTertiary"));
		_nextRun.FontSize = 12.0;
	}

	private void RenderTimes()
	{
		if (_timeline.Visibility != Visibility.Visible)
		{
			return;
		}
		_times.Children.Clear();
		List<string> times = (AppServices.Settings.PatrolTimes ?? Array.Empty<string>()).OrderBy((string result) => result).ToList();
		_timelineEmpty.Text = ((times.Count == 0) ? "还没有时间点。" : "");
		foreach (string t in times)
		{
			Border border = new Border
			{
				Background = Ui.AppBrush("CardAltBrush"),
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(10.0, 4.0, 4.0, 4.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 6.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			stackPanel.Children.Add(new TextBlock
			{
				Text = t,
				FontFamily = (((FontFamily)(Application.Current?.TryFindResource("MonoFont"))) ?? new FontFamily("Consolas")),
				FontSize = 13.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			});
			Button button = Ui.Btn("×", () =>
			{
				AppServices.Settings.PatrolTimes = times.Where((string y) => y != t).ToArray();
				AppServices.Settings.Save();
				AppServices.Watch.Restart();
				RenderTimes();
				RefreshFooter();
			}, "BtnLink");
			button.MinHeight = 20.0;
			button.Padding = new Thickness(4.0, 0.0, 4.0, 0.0);
			stackPanel.Children.Add(button);
			border.Child = stackPanel;
			_times.Children.Add(border);
		}
	}

	private void AddTime()
	{
		TimeSpan value = ((_newTimePicker != null) ? _newTimePicker.Value : DateTime.Now.AddMinutes(30.0).TimeOfDay);
		TimePicker picker = new TimePicker(value);
		if (!Dialog.PromptCustom(Window.GetWindow(this), "添加巡检时间点", "每天几点巡检？", picker, () => picker.Text(), out string result))
		{
			return;
		}
		if (!TimePicker.TryParseTime(result, out var value2))
		{
			Dialog.Warn(Window.GetWindow(this), "时间不对", "时间要在 00:00 到 23:59 之间。");
			return;
		}
		string item = $"{value2.Hours:00}:{value2.Minutes:00}";
		List<string> list = (AppServices.Settings.PatrolTimes ?? Array.Empty<string>()).ToList();
		if (!list.Contains(item))
		{
			list.Add(item);
		}
		AppServices.Settings.PatrolTimes = list.ToArray();
		AppServices.Settings.Save();
		AppServices.Watch.Restart();
		RenderTimes();
		RefreshFooter();
	}

	private void Render()
	{
		_list.Children.Clear();
		List<WatchItem> list = AppServices.Store.Watches.ToList();
		if (_historyOpen)
		{
			_list.Children.Add(HistoryCard());
		}
		if (list.Count == 0)
		{
			_list.Children.Add(new Border
			{
				Style = Ui.St("Card"),
				Child = Ui.EmptyState("refresh", "还没有在追的剧", "在「搜索」里搜到剧 → 选海报 → 点「获取到我的网盘」，之后有新集会自动补齐")
			});
			return;
		}
		foreach (WatchItem item in list)
		{
			_list.Children.Add(Row(item));
		}
	}

	private Border HistoryCard()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(Ui.SpaceBetween(Ui.Strong("最近转存"), Ui.Caption("最多保留 500 条")));
		List<TransferRecord> list = AppServices.Store.History.Take(40).ToList();
		if (list.Count == 0)
		{
			TextBlock textBlock = Ui.Caption("还没有转存记录");
			textBlock.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
			stackPanel.Children.Add(textBlock);
		}
		foreach (TransferRecord item in list)
		{
			WrapPanel wrapPanel = new WrapPanel
			{
				Orientation = Orientation.Horizontal,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			wrapPanel.Children.Add(WithMargin(Ui.OneLineStrong(item.Title), 0.0, 0.0, 8.0, 0.0, 220.0, wrap: false));
			if (!string.IsNullOrEmpty(item.Episode))
			{
				wrapPanel.Children.Add(WithMargin(Ui.Caption("第 " + item.Episode + " 集"), 0.0, 0.0, 8.0, 0.0, 0.0, wrap: false));
			}
			if (!string.IsNullOrEmpty(item.Quality))
			{
				wrapPanel.Children.Add(WithMargin(Ui.Badge(item.Quality, Ui.AppBrush("AccentBrush"), Ui.AppBrush("AccentSoft")), 0.0, 0.0, 8.0, 0.0, 0.0, wrap: false));
			}
			wrapPanel.Children.Add(WithMargin(Ui.Badge(item.Automatic ? "自动" : "手动"), 0.0, 0.0, 8.0, 0.0, 0.0, wrap: false));
			wrapPanel.Children.Add(Ui.Tiny((item.At == default(DateTime)) ? "" : item.At.ToString("MM-dd HH:mm")));
			stackPanel.Children.Add(wrapPanel);
		}
		return new Border
		{
			Style = Ui.St("Card"),
			Child = stackPanel
		};
	}

	private static FrameworkElement WithMargin(FrameworkElement el, double l, double t, double r, double b, double maxWidth, bool wrap)
	{
		el.Margin = new Thickness(l, t, r, b);
		el.VerticalAlignment = VerticalAlignment.Center;
		if (maxWidth > 0.0)
		{
			el.MaxWidth = maxWidth;
		}
		return el;
	}

	private Border Row(WatchItem w)
	{
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		PosterBox element = new PosterBox(48.0, 68.0, w.Poster, w.IsMovieEffective ? "movie" : "tv")
		{
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		grid.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		wrapPanel.Children.Add(WithMargin(Ui.OneLineStrong(w.Title), 0.0, 0.0, 6.0, 4.0, 320.0, wrap: false));
		wrapPanel.Children.Add(WithMargin(Ui.Badge(w.MediaFolder.RawValue, Ui.AppBrush("AccentBrush"), Ui.AppBrush("AccentSoft")), 0.0, 0.0, 6.0, 4.0, 0.0, wrap: false));
		if (!string.IsNullOrEmpty(w.LastEpisode))
		{
			wrapPanel.Children.Add(WithMargin(Ui.Caption(w.LastEpisodeText), 0.0, 0.0, 6.0, 4.0, 0.0, wrap: false));
		}
		if (!string.IsNullOrEmpty(w.LastError))
		{
			wrapPanel.Children.Add(WithMargin(Ui.Status(w.LastError, ok: false), 0.0, 0.0, 6.0, 4.0, 600.0, wrap: true));
		}
		stackPanel.Children.Add(wrapPanel);
		TextBlock textBlock = new TextBlock
		{
			Style = Ui.St("Tiny"),
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		textBlock.Text = ((w.CheckedAt == DateTime.MinValue || w.CheckedAt == default(DateTime)) ? "还没检查过" : ("上次检查 " + Relative(w.CheckedAt)));
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(WatchedControls(w));
		stackPanel.Children.Add(PickControls(w));
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		bool flag = _busyId == w.Id;
		Button button = Ui.Btn(flag ? "检查中…" : "获取新集", () =>
		{
			CheckOneAsync(w);
		});
		button.IsEnabled = !_running && !flag;
		stackPanel2.Children.Add(button);
		Button button2 = Ui.Btn("删除", () =>
		{
			if (Dialog.Confirm(Window.GetWindow(this), "取消追更", "不再追《" + w.Title + "》？\n\n已经转存的文件不会被删除。", "删除"))
			{
				AppServices.Store.RemoveWatch(w.Id);
			}
		}, "BtnDanger", "trash");
		button2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		button2.IsEnabled = !flag;
		stackPanel2.Children.Add(button2);
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(stackPanel2);
		return new Border
		{
			Style = Ui.St("Card"),
			Padding = new Thickness(12.0),
			Child = grid
		};
	}

	private UIElement PickControls(WatchItem w)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		TextBlock textBlock = Ui.Tiny("保存");
		textBlock.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(textBlock);
		ComboBox combo = Ui.Combo(new string[4] { "全都存（缺哪集补哪集）", "只存这几集", "从第几集起", "某个区间" }, SelectedTitle(w.PickMode), 170.0);
		TextBox text = Ui.Box(w.PickText ?? "", "集号，例如 200 或 200-289", 200.0);
		text.Visibility = ((string.IsNullOrWhiteSpace(w.PickMode) || w.PickMode == "All") ? Visibility.Collapsed : Visibility.Visible);
		TextBlock hint = Ui.Tiny("");
		hint.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		combo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			text.Visibility = ((combo.SelectedIndex == 0) ? Visibility.Collapsed : Visibility.Visible);
			Save();
		};
		text.LostFocus += (object _, RoutedEventArgs _) =>
		{
			Save();
		};
		Save();
		combo.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(combo);
		wrapPanel.Children.Add(text);
		wrapPanel.Children.Add(hint);
		return wrapPanel;
		void Save()
		{
			EpisodePick.Mode mode = combo.SelectedIndex switch
			{
				1 => EpisodePick.Mode.Only, 
				2 => EpisodePick.Mode.From, 
				3 => EpisodePick.Mode.Range, 
				_ => EpisodePick.Mode.All, 
			};
			AppServices.Store.UpdateWatch(w.Id, (WatchItem x) =>
			{
				x.PickMode = ((mode == EpisodePick.Mode.All) ? null : mode.ToString());
				x.PickText = ((mode == EpisodePick.Mode.All) ? null : text.Text.Trim());
			});
			TextBlock textBlock2 = hint;
			object text2;
			if (mode != EpisodePick.Mode.All)
			{
				EpisodePick episodePick = EpisodePick.Parse(mode, text.Text);
				text2 = ((episodePick != null) ? ("将保存：" + episodePick.Summary) : "没写对：例如 200 或 200-289");
			}
			else
			{
				text2 = "缺哪集补哪集";
			}
			textBlock2.Text = (string)text2;
			hint.Foreground = ((EpisodePick.Parse(mode, text.Text) != null || mode == EpisodePick.Mode.All) ? Ui.AppBrush("TextTertiary") : Ui.AppBrush("WarnBrush"));
		}
	}

	private static string SelectedTitle(string? mode)
	{
		return mode switch
		{
			"Only" => "只存这几集", 
			"From" => "从第几集起", 
			"Range" => "某个区间", 
			_ => "全都存（缺哪集补哪集）", 
		};
	}

	private UIElement WatchedControls(WatchItem w)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		TextBox from = Ui.Box(w.WatchedFrom?.ToString() ?? "", "起", 58.0);
		TextBox to = Ui.Box(w.WatchedTo?.ToString() ?? "", "止", 58.0);
		from.MinWidth = 58.0;
		to.MinWidth = 58.0;
		CheckBox ck = Ui.Check("已观看", w.WatchedEnabled);
		from.LostFocus += (object _, RoutedEventArgs _) =>
		{
			Apply();
		};
		to.LostFocus += (object _, RoutedEventArgs _) =>
		{
			Apply();
		};
		ck.Click += (object _, RoutedEventArgs _) =>
		{
			Apply();
		};
		from.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		TextBlock textBlock = Ui.Tiny("到");
		textBlock.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		to.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		ck.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		wrapPanel.Children.Add(from);
		wrapPanel.Children.Add(textBlock);
		wrapPanel.Children.Add(to);
		wrapPanel.Children.Add(ck);
		(int, int)? watchedRange = w.WatchedRange;
		if (w.WatchedEnabled && watchedRange.HasValue)
		{
			string text = ((watchedRange.Value.Item1 == 1 && watchedRange.Value.Item2 == int.MaxValue) ? "勾了空的 = 全都看过，一集都不补；以后有新的照常转存" : (w.WatchedText + "不用补，之后的照常转存"));
			wrapPanel.Children.Add(Ui.Tiny(text));
		}
		return wrapPanel;
		void Apply()
		{
			int? f = (int.TryParse(from.Text.Trim(), out var result) ? new int?(result) : ((int?)null));
			int? t = (int.TryParse(to.Text.Trim(), out var result2) ? new int?(result2) : ((int?)null));
			AppServices.Store.UpdateWatch(w.Id, (WatchItem x) =>
			{
				x.WatchedFrom = f;
				x.WatchedTo = t;
				x.WatchedEnabled = ck.IsChecked == true;
			});
		}
	}

	private Task AddAsync()
	{
		string title = _newTitle.Text.Trim();
		if (title.Length == 0)
		{
			_status.Text = "先写要追的作品名";
			return Task.CompletedTask;
		}
		MediaFolder mediaFolder = MediaFolder.FromStored((string)_newFolder.SelectedItem);
		WatchItem watchItem = AppServices.Store.Watches.FirstOrDefault((WatchItem x) => x.Title == title || x.Keyword == title);
		WatchItem item = watchItem ?? AppServices.Store.AddWatch(new WatchItem
		{
			Title = title,
			Keyword = title,
			Folder = mediaFolder.RawValue
		});
		_newTitle.Text = "";
		_status.Text = ((item == null) ? ("《" + title + "》已经在追更里了") : ("已加入追更：" + title));
		_status.Foreground = Ui.AppBrush("OkBrush");
		Task.Run(async () =>
		{
			try
			{
				if (item != null)
				{
					await AppServices.Store.RefreshManualPosterAsync(item.Id);
				}
			}
			catch
			{
			}
			Dispatcher.BeginInvoke((Action)(() =>
			{
				try
				{
					Render();
				}
				catch
				{
				}
			}));
		});
		return Task.CompletedTask;
	}

	private async Task CheckOneAsync(WatchItem w)
	{
		if (_running)
		{
			return;
		}
		if (!AppServices.Store.IsQuarkConnected)
		{
			Dialog.Warn(Window.GetWindow(this), "还没连接夸克", "先在设置里登录夸克。");
			return;
		}
		_busyId = w.Id;
		_running = true;
		_status.Text = "正在检查《" + w.Title + "》…";
		Render();
		try
		{
			TransferOutcome outcome = await Task.Run(() => AppServices.Watch.CheckOneAsync(w.Id)).ConfigureAwait(continueOnCapturedContext: true);
			_status.Text = outcome.Message;
			_status.Foreground = (outcome.Ok ? Ui.AppBrush("OkBrush") : Ui.AppBrush("TextSecondary"));
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			_status.Text = "检查失败：" + ex2.Message;
			_status.Foreground = Ui.AppBrush("DangerBrush");
		}
		finally
		{
			_busyId = "";
			_running = false;
			Render();
		}
	}

	private async Task CheckAllAsync()
	{
		if (_running)
		{
			return;
		}
		if (!AppServices.Store.IsQuarkConnected)
		{
			Dialog.Warn(Window.GetWindow(this), "还没连接夸克", "先在设置里登录夸克。");
			return;
		}
		_running = true;
		Render();
		List<string> lines = new List<string>();
		try
		{
			Progress<string> progress = new Progress<string>((string s) =>
			{
				_status.Text = s;
				lines.Add(s);
			});
			PatrolResult result = await AppServices.Watch.RunPatrolAsync(progress, CancellationToken.None);
			_status.Text = result.Summary;
			_status.Foreground = Ui.AppBrush("TextSecondary");
			Dialog.Info(Window.GetWindow(this), "巡检完成", result.Detail);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			_status.Text = "巡检失败：" + ex2.Message;
			_status.Foreground = Ui.AppBrush("DangerBrush");
		}
		finally
		{
			_running = false;
			Render();
			RefreshFooter();
		}
	}

	public void TriggerPatrol()
	{
		CheckAllAsync();
	}

	public static string Relative(DateTime t)
	{
		double totalSeconds = (DateTime.Now - t).TotalSeconds;
		if (totalSeconds < 0.0)
		{
			return "刚刚";
		}
		if (totalSeconds < 60.0)
		{
			return "刚刚";
		}
		if (totalSeconds < 3600.0)
		{
			return (int)(totalSeconds / 60.0) + " 分钟前";
		}
		if (totalSeconds < 86400.0)
		{
			return (int)(totalSeconds / 3600.0) + " 小时前";
		}
		return (int)(totalSeconds / 86400.0) + " 天前";
	}
}
