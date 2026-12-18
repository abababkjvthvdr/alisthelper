using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AListHelper.Views;

public sealed class RenameContent : Grid
{
	private readonly RenameBrowser _browser = new RenameBrowser();

	private readonly TextBlock _path = new TextBlock
	{
		Style = Ui.St("OneLineStrong"),
		FontFamily = Ui.MonoFont,
		FontSize = 12.5,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock _status = Ui.Caption("");

	private readonly ListBox _files = new ListBox
	{
		Style = Ui.St("Lb"),
		Height = 300.0
	};

	private readonly Button _up;

	private readonly Button _forward;

	private Stack<string> _back = new Stack<string>();

	private Stack<string> _forwardStack = new Stack<string>();

	private bool _loading;

	private readonly TextBox _showName = Ui.Box("", "剧名 / 片名（进到剧文件夹后点「将当前文件夹设为剧名」自动填）");

	private readonly TextBox _season = Ui.Box("", "手动季数（留空自动）", 160.0);

	private readonly CheckBox _folderToo = Ui.Check("同时把剧名文件夹改成剧名", isChecked: true);

	private readonly ComboBox _sortMode;

	private readonly StackPanel _rows = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly TextBlock _summary = Ui.Caption("");

	private readonly ProgressBar _bar = new ProgressBar
	{
		IsIndeterminate = true,
		Visibility = Visibility.Collapsed
	};

	private readonly Button _run;

	private readonly Button _cancel;

	private readonly ObservableCollection<RenameRow> _plan = new ObservableCollection<RenameRow>();

	private CancellationTokenSource? _cts;

	private bool _busy;

	private bool _movieMode;

	private readonly RadioButton _modeTv = new RadioButton
	{
		Content = "剧集模式",
		GroupName = "renameMode",
		IsChecked = true,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly RadioButton _modeMovie = new RadioButton
	{
		Content = "电影模式",
		GroupName = "renameMode",
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock _modeHint = Ui.Tiny("");

	private readonly TextBlock _titleLabel = new TextBlock
	{
		Style = Ui.St("Header"),
		VerticalAlignment = VerticalAlignment.Center
	};

	private string _lastAutoName = "";

	public RenameContent(string root, bool movieMode)
		: this()
	{
		_movieMode = movieMode;
		_titleLabel.Text = (movieMode ? "电影模式：片名（按年份 + 部号去重）" : "剧集模式：剧名 s01e01");
		if (!string.IsNullOrWhiteSpace(root))
		{
			NavigateAsync(RenameBrowser.Normalize(root), pushBack: false);
		}
	}

	public RenameContent()
	{
		Background = Ui.AppBrush("BgBrush");
		_up = Ui.Btn("← 上一级", () =>
		{
			GoUpAsync();
		});
		_forward = Ui.Btn("下一步 →", () =>
		{
			GoForwardAsync();
		});
		_sortMode = Ui.Combo(new string[3] { "剧集顺序", "名字 A-Z", "修改时间（新→旧）" }, "剧集顺序", 190.0);
		_sortMode.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			RebuildPlan();
		};
		_run = Ui.Btn("直接改名已选视频", () =>
		{
			RunAsync();
		}, "BtnPrimary", "rename");
		_cancel = Ui.Btn("取消", () =>
		{
			_cts?.Cancel();
		}, "Btn", "close");
		_cancel.IsEnabled = false;
		_showName.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			RefreshNames();
		};
		_season.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			RefreshNames();
		};
		_files.MouseDoubleClick += (object _, MouseButtonEventArgs _) =>
		{
			OpenSelectedAsync();
		};
		Build();
		Loaded += (object _, RoutedEventArgs _) =>
		{
			if (_files.Items.Count == 0 && !_loading)
			{
				NavigateAsync("/", pushBack: false);
			}
		};
	}

	private void Build()
	{
		DockPanel dockPanel = new DockPanel
		{
			LastChildFill = true
		};

		// ===== 顶部标题 + 导航按钮（跨整行）=====
		StackPanel header = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Margin = new Thickness(18.0, 12.0, 18.0, 0.0)
		};
		header.Children.Add(Ui.SpaceBetween(Ui.HStack(8.0, new IconGlyph
		{
			Kind = "rename",
			Size = 20.0,
			Color = Ui.AppBrush("AccentBrush")
		}, Ui.Title("Infuse 改名"), _titleLabel), Ui.Caption("按 Mac 版：从根目录一级一级点进去，到剧/电影文件夹再改名")));
		WrapPanel navBar = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		_up.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		_forward.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		navBar.Children.Add(_up);
		navBar.Children.Add(_forward);
		Button rootBtn = Ui.Btn("根目录", () =>
		{
			NavigateAsync("/", pushBack: false);
		}, "Btn", "folder");
		rootBtn.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		navBar.Children.Add(rootBtn);
		Button enterBtn = Ui.Btn("进入选中的文件夹", () =>
		{
			OpenSelectedAsync();
		}, "Btn", "folder");
		enterBtn.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
		navBar.Children.Add(enterBtn);
		header.Children.Add(navBar);
		Grid pathGrid = new Grid
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		pathGrid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		Border pathBorder = new Border
		{
			Background = Ui.AppBrush("CardAltBrush"),
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			Child = _path
		};
		pathGrid.Children.Add(pathBorder);
		header.Children.Add(pathGrid);
		DockPanel.SetDock(header, Dock.Top);
		dockPanel.Children.Add(header);

		// ===== 底部：取消 / 执行按钮 =====
		StackPanel buttonBar = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(18.0, 8.0, 18.0, 14.0)
		};
		buttonBar.Children.Add(_cancel);
		StackPanel runWrap = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		runWrap.Children.Add(_run);
		buttonBar.Children.Add(runWrap);
		DockPanel.SetDock(buttonBar, Dock.Bottom);
		dockPanel.Children.Add(buttonBar);
		Border summaryBorder = new Border
		{
			Child = _summary,
			Padding = new Thickness(18.0, 0.0, 18.0, 4.0)
		};
		DockPanel.SetDock(summaryBorder, Dock.Bottom);
		dockPanel.Children.Add(summaryBorder);

		// ===== 主体：左右两栏 =====
		Grid main = new Grid
		{
			Margin = new Thickness(18.0, 8.0, 18.0, 0.0)
		};
		main.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		main.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.25, GridUnitType.Star)
		});

		// ---- 左栏：目录浏览 ----
		Grid leftCol = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		leftCol.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		leftCol.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		leftCol.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		TextBlock dirTitle = Ui.Caption("目录（双击文件夹进入）");
		dirTitle.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		Grid.SetRow(dirTitle, 0);
		leftCol.Children.Add(dirTitle);
		Grid.SetRow(_status, 1);
		leftCol.Children.Add(_status);
		_files.Height = double.NaN;
		_files.VerticalAlignment = VerticalAlignment.Stretch;
		_files.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		_files.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
		};
		Grid.SetRow(_files, 2);
		leftCol.Children.Add(_files);
		Grid.SetColumn(leftCol, 0);
		main.Children.Add(leftCol);

		// ---- 右栏：剧名 + 改名表格 ----
		ScrollViewer scrollViewer = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		TextBlock textBlock = Ui.Caption("模式");
		textBlock.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
		wrapPanel2.Children.Add(textBlock);
		_modeTv.Margin = new Thickness(0.0, 0.0, 12.0, 6.0);
		_modeMovie.Margin = new Thickness(0.0, 0.0, 12.0, 6.0);
		wrapPanel2.Children.Add(_modeTv);
		wrapPanel2.Children.Add(_modeMovie);
		_modeTv.Checked += (object _, RoutedEventArgs _) =>
		{
			if (_movieMode)
			{
				_movieMode = false;
				OnModeChanged();
			}
		};
		_modeMovie.Checked += (object _, RoutedEventArgs _) =>
		{
			if (!_movieMode)
			{
				_movieMode = true;
				OnModeChanged();
			}
		};
		Button setShowBtn = Ui.Btn("将当前文件夹设为剧名", SetCurrentAsShow, "BtnPrimary", "check");
		setShowBtn.Margin = new Thickness(0.0, 0.0, 10.0, 6.0);
		wrapPanel2.Children.Add(setShowBtn);
		wrapPanel2.Children.Add(_folderToo);
		_modeHint.Margin = new Thickness(0.0, 0.0, 0.0, 4.0);
		_season.Margin = new Thickness(0.0, 0.0, 10.0, 6.0);
		wrapPanel2.Children.Add(_season);
		TextBlock sortLabel = Ui.Caption("排序");
		sortLabel.Margin = new Thickness(0.0, 0.0, 6.0, 6.0);
		wrapPanel2.Children.Add(sortLabel);
		_sortMode.Margin = new Thickness(0.0, 0.0, 10.0, 6.0);
		wrapPanel2.Children.Add(_sortMode);
		wrapPanel2.Children.Add(Ui.Btn("全选", () =>
		{
			foreach (RenameRow item in _plan)
			{
				item.Selected = item.NeedsRename;
			}
			RenderRows();
		}, "BtnLink"));
		wrapPanel2.Children.Add(Ui.Btn("全不选", () =>
		{
			foreach (RenameRow item2 in _plan)
			{
				item2.Selected = false;
			}
			RenderRows();
		}, "BtnLink"));
		stackPanel4.Children.Add(wrapPanel2);
		stackPanel4.Children.Add(_modeHint);
		stackPanel4.Children.Add(Ui.FormRow("剧名 / 片名", _showName, 88.0, "改名规则：文件 = 「剧名 s01e01.ext」；电影 = 「片名 (年份).ext」。文件夹名怎么写，里面就按它改。"));
		_bar.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel4.Children.Add(_bar);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 4.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(34.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(110.0)
		});
		AddHeader(grid2, "原文件名", 1);
		AddHeader(grid2, "改成", 2);
		AddHeader(grid2, "状态", 3);
		stackPanel4.Children.Add(grid2);
		Border rowsBorder = new Border
		{
			Background = Brushes.White,
			BorderBrush = Ui.AppBrush("BorderBrush0"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Child = _rows,
			Padding = new Thickness(6.0)
		};
		stackPanel4.Children.Add(rowsBorder);
		scrollViewer.Content = stackPanel4;
		Grid.SetColumn(scrollViewer, 1);
		main.Children.Add(scrollViewer);

		dockPanel.Children.Add(main);
		Children.Add(dockPanel);
		_rows.Children.Add(Ui.EmptyState("rename", "先在左边进入剧文件夹", "进到一部剧 / 一部电影的文件夹，点「将当前文件夹设为剧名」，这里会列出每个文件会改成什么名字"));
	}

	private static void AddHeader(Grid g, string text, int col)
	{
		TextBlock element = new TextBlock
		{
			Text = text,
			FontSize = 12.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = Ui.AppBrush("TextSecondary"),
			Margin = new Thickness(6.0, 0.0, 6.0, 0.0)
		};
		Grid.SetColumn(element, col);
		g.Children.Add(element);
	}

	private async Task GoUpAsync()
	{
		string cur = _browser.Current;
		if (!(cur == "/"))
		{
			string parent = RenameBrowser.Parent(cur);
			_forwardStack.Push(cur);
			await NavigateAsync(parent, pushBack: false);
		}
	}

	private async Task GoForwardAsync()
	{
		if (_forwardStack.Count != 0)
		{
			string next = _forwardStack.Pop();
			_back.Push(_browser.Current);
			await NavigateAsync(next, pushBack: false);
		}
	}

	private async Task OpenSelectedAsync()
	{
		object selectedItem = _files.SelectedItem;
		BrowseEntry entry = default;
		int num;
		if (selectedItem is ListBoxItem { Tag: var tag })
		{
			entry = tag as BrowseEntry;
			num = ((entry != null) ? 1 : 0);
		}
		else
		{
			num = 0;
		}
		if (num != 0)
		{
			if (!entry.IsDirectory)
			{
				_status.Text = "这是文件，不能进入；双击文件夹才能进去";
				return;
			}
			_back.Push(_browser.Current);
			_forwardStack.Clear();
			await NavigateAsync(entry.Path, pushBack: false);
		}
		else if (_files.Items.Count > 0 && _files.SelectedItem == null)
		{
			_status.Text = "先在列表里点一个文件夹";
		}
	}

	private async Task NavigateAsync(string path, bool pushBack)
	{
		if (_loading)
		{
			return;
		}
		_loading = true;
		_up.IsEnabled = false;
		_forward.IsEnabled = false;
		_status.Text = "正在读取：" + path;
		try
		{
			for (int i = 0; i < 8; i++)
			{
				if (AppServices.AList.IsRunning)
				{
					break;
				}
				_status.Text = "正在等待内核启动…";
				await Task.Delay(1000);
			}
			BrowseResult r = await _browser.ListAsync(path, CancellationToken.None);
			if (!r.Ok)
			{
				_status.Text = "读取失败：" + r.Message;
				_status.Foreground = Ui.AppBrush("DangerBrush");
				return;
			}
			RenderFiles(r.Entries);
			_path.Text = ((_browser.Current == "/") ? "/（根目录）" : _browser.Current);
			_status.Text = r.Message + " · 双击文件夹进入";
			_status.Foreground = Ui.AppBrush("TextSecondary");
			AutoFillShowName(_browser.Current, r.Entries);
		}
		finally
		{
			_loading = false;
			_up.IsEnabled = _browser.Current != "/";
			_forward.IsEnabled = _forwardStack.Count > 0;
		}
	}

	private void RenderFiles(List<BrowseEntry> entries)
	{
		_files.Items.Clear();
		foreach (BrowseEntry entry in entries)
		{
			IconGlyph element = new IconGlyph
			{
				Kind = (entry.IsDirectory ? "folder" : (entry.IsVideo ? "movie" : "file")),
				Size = 15.0,
				Color = Ui.AppBrush(entry.IsDirectory ? "AccentBrush" : "TextSecondary"),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
			};
			TextBlock element2 = new TextBlock
			{
				Text = entry.Name,
				FontSize = 13.0,
				TextTrimming = TextTrimming.CharacterEllipsis,
				TextWrapping = TextWrapping.NoWrap,
				VerticalAlignment = VerticalAlignment.Center,
				ToolTip = entry.Name
			};
			TextBlock element3 = new TextBlock
			{
				Text = (entry.IsDirectory ? "文件夹" : (entry.IsVideo ? ("视频 · " + RenameBrowser.FormatSize(entry.Size)) : (entry.IsArchive ? ("压缩包 · " + RenameBrowser.FormatSize(entry.Size)) : RenameBrowser.FormatSize(entry.Size)))),
				Style = Ui.St("Tiny"),
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			DockPanel dockPanel = new DockPanel
			{
				LastChildFill = true
			};
			DockPanel.SetDock(element, Dock.Left);
			dockPanel.Children.Add(element);
			DockPanel.SetDock(element3, Dock.Right);
			dockPanel.Children.Add(element3);
			dockPanel.Children.Add(element2);
			ListBoxItem newItem = new ListBoxItem
			{
				Content = dockPanel,
				Tag = entry
			};
			_files.Items.Add(newItem);
		}
		if (entries.Count == 0)
		{
			_files.Items.Add(new ListBoxItem
			{
				Content = Ui.Caption("（这个文件夹是空的）"),
				IsEnabled = false
			});
		}
	}

	private static (string Show, int Season) ResolveShowSeason(string path)
	{
		string text = RenameBrowser.Normalize(path);
		string text2 = NamingRules.ShowFolderOf(text);
		if (text2 == null)
		{
			return (Show: "", Season: 1);
		}
		string raw = text2.Substring(text2.LastIndexOf('/') + 1);
		string item = NamingRules.CleanShowForManual(raw);
		int item2 = 1;
		string text3 = ((text.Length > text2.Length) ? text.Substring(text2.Length) : "");
		string[] array = text3.Split('/', StringSplitOptions.RemoveEmptyEntries);
		foreach (string raw2 in array)
		{
			int? num = NamingRules.SeasonNumberInFolder(raw2);
			if (num.HasValue)
			{
				int valueOrDefault = num.GetValueOrDefault();
				if (true)
				{
					item2 = valueOrDefault;
					break;
				}
			}
		}
		return (Show: item, Season: item2);
	}

	private void AutoFillShowName(string path, List<BrowseEntry> entries)
	{
		var (text, num) = ResolveShowSeason(path);
		if (string.IsNullOrWhiteSpace(_showName.Text) || _showName.Text == _lastAutoName)
		{
			if (entries.Any((BrowseEntry e) => e.IsVideo) && text.Length > 0)
			{
				_lastAutoName = text;
				_showName.Text = _lastAutoName;
				_showName.Tag = _lastAutoName;
				_season.Text = num.ToString();
			}
		}
		else
		{
			_lastAutoName = _showName.Text;
		}
		RebuildPlan(entries);
	}

	private void SetCurrentAsShow()
	{
		string current = _browser.Current;
		if (current == "/")
		{
			_status.Text = "根目录不能当剧名：先进到一部剧的文件夹";
			return;
		}
		var (text, value) = ResolveShowSeason(current);
		if (text.Length == 0)
		{
			_status.Text = "认不出剧名：要进到 kuake 下面的那一层（剧名文件夹）再点";
			return;
		}
		_lastAutoName = text;
		_showName.Text = _lastAutoName;
		_season.Text = value.ToString();
		_status.Text = $"剧名 = {text}（挂载根下面那一层），第 {value} 季";
		RebuildPlan();
	}

	private void RebuildPlan(List<BrowseEntry>? entries = null)
	{
		if (entries == null)
		{
			entries = (from ListBoxItem i in _files.Items
				select i.Tag).OfType<BrowseEntry>().ToList();
		}
		List<BrowseEntry> list = entries.Where((BrowseEntry e) => e.IsVideo).ToList();
		_plan.Clear();
		string text = (_showName.Text ?? "").Trim();
		if (list.Count == 0)
		{
			RenderRows();
			_summary.Text = "";
			return;
		}
		if (text.Length == 0)
		{
			RenderRows();
			_summary.Text = "先填剧名（或点「将当前文件夹设为剧名」）";
			return;
		}
		int num = Enumerable.Count(list, (BrowseEntry v) =>
		{
			int? num4 = ShareRules.Episode(v.Name);
			int result2;
			if (num4.HasValue)
			{
				int valueOrDefault = num4.GetValueOrDefault();
				result2 = ((valueOrDefault > 0) ? 1 : 0);
			}
			else
			{
				result2 = 0;
			}
			return (byte)result2 != 0;
		});
		bool flag = (list.Count < 2 || num * 2 < list.Count) && (_movieMode || (ResourceCenterHelpers.LooksLikeMovieName(_showName.Tag?.ToString() ?? text) && !ShareRules.IsGenericFolderName(text)));
		int num2 = 1;
		// 默认季 = 手动季数框 > 目录/子文件夹季号。
		// 注意：若文件名自身带季号(如 s5e2)，下面逐个文件会优先用文件名的季号覆盖它。
		num2 = ((!int.TryParse((_season.Text ?? "").Trim(), out var result) || result <= 0) ? ResolveShowSeason(_browser.Current).Season : result);
		IEnumerable<BrowseEntry> enumerable = _sortMode.SelectedIndex switch
		{
			1 => (IEnumerable<BrowseEntry>)list.OrderBy((BrowseEntry v) => v.Name, StringComparer.CurrentCultureIgnoreCase), 
			2 => from v in list
				orderby v.Modified ?? DateTime.MinValue descending, v.Name
				select v, 
			_ => from v in list
				orderby ShareRules.Episode(v.Name) ?? int.MaxValue, v.Name
				select v, 
		};
		HashSet<string> hashSet = new HashSet<string>(from e in entries
			where !e.IsVideo
			select e.Name, StringComparer.Ordinal);
		List<IGrouping<int, BrowseEntry>> list2 = (from v in list
			group v by ShareRules.Episode(v.Name) ?? (-1) into g
			where g.Key > 0
			orderby g.Count() descending
			select g).ToList();
		bool flag2 = list.Count >= 4 && list2.Count > 0 && list2[0].Count() * 2 > list.Count;
		int num3 = 0;
		foreach (BrowseEntry item in enumerable)
		{
			num3++;
			string baseName;
			if (flag)
			{
				string part = ShareRules.CleanPartTag(item.Name);
				baseName = ShareRules.MovieFileName(text, part, Path.GetExtension(item.Name).TrimStart('.'));
			}
			else
			{
				int episode = (flag2 ? num3 : (ShareRules.Episode(item.Name) ?? num3));
				// 季号优先级：文件名自带的季号(s5e2 / Season 3 / 第2季) > 手动框 > 目录。
				// ShareRules.Season 认不出时返回 1，这里仅当它 >1 才覆盖，避免把无季号文件误判。
				int fileSeason = ShareRules.Season(item.Name);
				int effectiveSeason = (fileSeason > 1) ? fileSeason : num2;
				baseName = ShareRules.SeriesFileName(text, effectiveSeason, episode, Path.GetExtension(item.Name).TrimStart('.'));
			}
			baseName = ShareRules.UniqueName(baseName, hashSet);
			hashSet.Add(baseName);
			_plan.Add(new RenameRow
			{
				Selected = (item.Name != baseName),
				OldName = item.Name,
				NewName = baseName,
				Folder = _browser.Current,
				Episode = ((ShareRules.Episode(item.Name).GetValueOrDefault() > 0) ? ShareRules.Episode(item.Name).Value.ToString() : ""),
				Kind = (flag ? "movie" : "tv"),
				Path = item.Path,
				Size = item.Size,
				State = ((item.Name == baseName) ? "已符合格式" : "待改名"),
				Note = (flag2 ? "集号识别异常，已按顺序编号" : "")
			});
		}
		RenderRows();
		_summary.Text = $"共 {_plan.Count} 个视频：待改名 {Enumerable.Count(_plan, (RenameRow r) => r.NeedsRename)} 个，已符合格式 {Enumerable.Count(_plan, (RenameRow r) => !r.NeedsRename)} 个" + (flag2 ? "（集号识别异常，已按顺序编号，不删除任何文件）" : "");
		_summary.Foreground = Ui.AppBrush("TextSecondary");
	}

	private void RefreshNames()
	{
		RebuildPlan();
	}

	private void OnModeChanged()
	{
		_titleLabel.Text = (_movieMode ? "电影模式：片名（改完顺带把文件夹也改成片名）" : "剧集模式：剧名 s01e01（对齐 Mac 规则）");
		_modeHint.Text = (_movieMode ? "电影模式：里面的视频改成片名，外层文件夹也改成片名；不做自动去重、不删任何文件。" : "剧集模式：按 Mac 规则算季/集（s01e01），多季就地改名不搬不删。");
		_folderToo.Content = (_movieMode ? "同时把电影文件夹改成片名" : "同时把剧名文件夹改成剧名");
		RebuildPlan();
	}

	private void RenderRows()
	{
		_rows.Children.Clear();
		if (_plan.Count == 0)
		{
			_rows.Children.Add(Ui.EmptyState("rename", "这个文件夹里没有视频", "进到有视频的剧 / 电影文件夹，填好剧名后这里会列出改名计划"));
			UpdateRunState();
			return;
		}
		foreach (RenameRow item in _plan)
		{
			_rows.Children.Add(RowView(item));
		}
		UpdateRunState();
	}

	private void UpdateRunState()
	{
		_run.IsEnabled = !_busy && _plan.Any((RenameRow x) => x.NeedsRename && x.Selected);
	}

	private FrameworkElement RowView(RenameRow r)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(2.0, 3.0, 2.0, 3.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(34.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(110.0)
		});
		CheckBox ck = Ui.Check("", r.Selected);
		ck.IsEnabled = r.NeedsRename && r.State != "完成";
		ck.Click += (object _, RoutedEventArgs _) =>
		{
			r.Selected = ck.IsChecked == true;
			UpdateRunState();
		};
		grid.Children.Add(ck);
		TextBlock element = new TextBlock
		{
			Text = r.OldName,
			FontSize = 12.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			TextWrapping = TextWrapping.NoWrap,
			ToolTip = r.OldName,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(6.0, 0.0, 6.0, 0.0)
		};
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		TextBox box = new TextBox
		{
			Text = r.NewName,
			Style = Ui.St("Tb"),
			FontSize = 12.0,
			Padding = new Thickness(6.0, 3.0, 6.0, 3.0),
			MinHeight = 26.0,
			ToolTip = "可以直接改这一行的新文件名"
		};
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (box.IsKeyboardFocused)
			{
				r.NewName = box.Text.Trim();
			}
		};
		Grid.SetColumn(box, 2);
		grid.Children.Add(box);
		Border border = Ui.Badge(r.State, StateBrush(r.State), StateBg(r.State));
		border.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		Grid.SetColumn(border, 3);
		grid.Children.Add(border);
		string text = ((r.Result.Length > 0) ? r.Result : r.Note);
		if (text.Length > 0)
		{
			TextBlock element2 = new TextBlock
			{
				Text = text,
				Style = Ui.St("Tiny"),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(34.0, 0.0, 0.0, 0.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Vertical
			};
			stackPanel.Children.Add(grid);
			stackPanel.Children.Add(element2);
			return new Border
			{
				Child = stackPanel,
				BorderBrush = Ui.AppBrush("BorderBrush0"),
				BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
				Padding = new Thickness(0.0, 2.0, 0.0, 2.0)
			};
		}
		return new Border
		{
			Child = grid,
			BorderBrush = Ui.AppBrush("BorderBrush0"),
			BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
			Padding = new Thickness(0.0, 2.0, 0.0, 2.0)
		};
	}

	private static Brush StateBrush(string s)
	{
		return s switch
		{
			"完成" => Brushes.White, 
			"失败" => Ui.AppBrush("DangerBrush"), 
			"已符合格式" => Ui.AppBrush("OkBrush"), 
			_ => Ui.AppBrush("AccentBrush"), 
		};
	}

	private static Brush StateBg(string s)
	{
		return s switch
		{
			"完成" => Ui.AppBrush("OkBrush"), 
			"失败" => Ui.AppBrush("DangerSoft"), 
			"已符合格式" => Ui.AppBrush("OkSoft"), 
			_ => Ui.AppBrush("AccentSoft"), 
		};
	}

	private async Task<(string Note, string? GoUpTo)> RenameFoldersAsync(CancellationToken ct)
	{
		List<string> notes = new List<string>();
		string goUpTo = null;
		OpenListClient ops = OpenListClient.FromSettings();
		string cur = RenameBrowser.Normalize(_browser.Current);
		string curName = cur.Substring(cur.LastIndexOf('/') + 1);
		int? num = NamingRules.ManualSeasonNumberInFolder(curName);
		int season = default;
		int num2;
		if (num.HasValue)
		{
			season = num.GetValueOrDefault();
			num2 = 1;
		}
		else
		{
			num2 = 0;
		}
		if (num2 != 0)
		{
			string target = NamingRules.SeasonFolderName(season);
			bool flag = !string.Equals(target, curName, StringComparison.Ordinal);
			bool flag2 = flag;
			if (flag2)
			{
				flag2 = await ops.TryRenameAsync(cur, target, ct).ConfigureAwait(continueOnCapturedContext: true);
			}
			if (flag2)
			{
				notes.Add("季文件夹：" + curName + " → " + target);
				string parent = cur.Substring(0, cur.LastIndexOf('/'));
				goUpTo = ((parent.Length == 0) ? "/" : parent);
			}
		}
		string showPath = NamingRules.ShowFolderOf(cur);
		string show = (_showName.Text ?? "").Trim();
		if (_folderToo.IsChecked == true && showPath != null && show.Length > 0)
		{
			string showName = showPath.Substring(showPath.LastIndexOf('/') + 1);
			bool flag3 = !string.Equals(showName, show, StringComparison.Ordinal);
			bool flag4 = flag3;
			if (flag4)
			{
				flag4 = await ops.TryRenameAsync(showPath, show, ct).ConfigureAwait(continueOnCapturedContext: true);
			}
			if (flag4)
			{
				notes.Add($"剧名文件夹：{showName} → {show}（已退回上一级，点进去查看）");
				string parent2 = showPath.Substring(0, showPath.LastIndexOf('/'));
				goUpTo = ((parent2.Length == 0) ? "/" : parent2);
			}
		}
		return (Note: (notes.Count == 0) ? "" : string.Join("\n", notes), GoUpTo: goUpTo);
	}

	private async Task RunAsync()
	{
		List<RenameRow> selected = _plan.Where((RenameRow x) => x.NeedsRename && x.Selected).ToList();
		if (selected.Count == 0 || !Dialog.Confirm(Window.GetWindow(this), "开始改名", $"将要改名 {selected.Count} 个文件。\n\n剧集 →「剧名 s01e01.ext」；电影 →「片名 (年份).ext」。\n改名不会删除文件。", "开始改名"))
		{
			return;
		}
		_cts = new CancellationTokenSource();
		_busy = true;
		_run.IsEnabled = false;
		_cancel.IsEnabled = true;
		_bar.Visibility = Visibility.Visible;
		try
		{
			Progress<RenameProgress> progress = new Progress<RenameProgress>((RenameProgress p) =>
			{
				foreach (RenameRowUpdate u in p.Updated)
				{
					RenameRow renameRow = _plan.FirstOrDefault((RenameRow x) => x.Path == u.Path);
					if (renameRow != null)
					{
						renameRow.State = u.State;
						renameRow.Result = u.Result;
					}
				}
				_status.Text = p.Text;
				_bar.IsIndeterminate = false;
				_bar.Maximum = Math.Max(1, p.Total);
				_bar.Value = p.Done;
				RenderRows();
			});
			PatrolResult result = await AppServices.Rename.ExecuteAsync(selected, progress, _cts.Token).ConfigureAwait(continueOnCapturedContext: true);
			_status.Text = result.Summary;
			var (folderNote, goUpTo) = await RenameFoldersAsync(_cts.Token).ConfigureAwait(continueOnCapturedContext: true);
			Dialog.Info(Window.GetWindow(this), "改名完成", result.Detail + ((folderNote.Length > 0) ? ("\n\n" + folderNote) : ""));
			await NavigateAsync(goUpTo ?? _browser.Current, pushBack: false);
		}
		catch (OperationCanceledException)
		{
			_status.Text = "已取消";
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			_status.Text = "改名失败：" + ex3.Message;
			Dialog.Error(Window.GetWindow(this), "改名失败", ex3.Message);
		}
		finally
		{
			_busy = false;
			_bar.IsIndeterminate = true;
			_bar.Visibility = Visibility.Collapsed;
			_cancel.IsEnabled = false;
			UpdateRunState();
		}
	}
}
