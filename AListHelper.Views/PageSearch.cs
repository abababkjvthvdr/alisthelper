using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AListHelper.Views;

public sealed class PageSearch : UserControl
{
	private readonly TextBox _kw = Ui.Box("", "搜剧 / 搜电影，回车搜索");

	private readonly Button _go;

	private readonly ComboBox _folder;

	private readonly CheckBox _quarkOnly;

	private readonly StackPanel _pickRow = new StackPanel
	{
		Orientation = Orientation.Horizontal
	};

	private readonly TextBox _pickText = Ui.Box("", "比如 200 或 200-289", 220.0);

	private readonly TextBlock _pickSummary = Ui.Tiny("");

	private readonly TextBlock _status = Ui.Caption("");

	private readonly ProgressBar _bar = new ProgressBar
	{
		IsIndeterminate = true,
		Visibility = Visibility.Collapsed,
		Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
	};

	private readonly StackPanel _list = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly TextBlock _summary = Ui.Caption("");

	private readonly Button _fetch;

	private readonly StackPanel _actions = new StackPanel
	{
		Orientation = Orientation.Horizontal
	};

	private readonly StackPanel _matchHost = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private List<SearchResult> _results = new List<SearchResult>();

	private SearchResult? _selected;

	private TmdbItem? _matched;

	private List<int> _seasons = new List<int>();

	private int _aired;

	private int _expected;

	private string _nextAir = "";

	private string _lastKeyword = "";

	private EpisodePick.Mode _mode = EpisodePick.Mode.All;

	private readonly string _pickGroup = Guid.NewGuid().ToString("N").Substring(0, 8);

	private CancellationTokenSource? _cts;

	private bool _busy;

	private readonly WrapPanel _chipHost = new WrapPanel();

	private StackPanel? _chipPanel;

	public PageSearch()
	{
		_go = Ui.Btn("搜索", () =>
		{
			SearchAsync(_kw.Text);
		}, "BtnPrimary", "search");
		_folder = Ui.Combo(new string[2] { "剧集", "电影" }, "剧集", 110.0);
		_quarkOnly = Ui.Check("只看夸克（可直接转存）", isChecked: true);
		_quarkOnly.Click += (object _, RoutedEventArgs _) =>
		{
			Render();
		};
		_fetch = Ui.Btn("获取到我的网盘", () =>
		{
			FetchAsync();
		}, "BtnPrimary", "download");
		_fetch.IsEnabled = false;
		_kw.KeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				_ = SearchAsync(_kw.Text);
				e.Handled = true;
			}
		};
		_pickText.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			UpdatePickSummary();
		};
		_actions.Children.Add(_fetch);
		_actions.Children.Add(Ui.Btn("复制选中链接", () =>
		{
			CopyUrl(_selected);
		}, "Btn", "copy"));
		_actions.Children.Add(Ui.Btn("加入追更", () =>
		{
			AddToWatch();
		}, "Btn", "plus"));
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(Ui.Title("搜索"));
		TextBlock textBlock = Ui.Caption("从资源站找夸克分享 → 自动挑最全的一条 → 补齐缺集 → 存进网盘并改成 Infuse 认的名字");
		textBlock.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		_kw.VerticalAlignment = VerticalAlignment.Center;
		grid.Children.Add(_kw);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(_go);
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(stackPanel2);
		stackPanel.Children.Add(grid);
		stackPanel.Children.Add(Ui.Caption("最近搜过（点一下再搜，× 删除这一条）"));
		_chipPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		_chipPanel.Children.Add(BuildChips());
		stackPanel.Children.Add(_chipPanel);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		TextBlock textBlock2 = Ui.Caption("存到");
		textBlock2.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		stackPanel3.Children.Add(textBlock2);
		stackPanel3.Children.Add(_folder);
		_quarkOnly.Margin = new Thickness(16.0, 0.0, 0.0, 0.0);
		stackPanel3.Children.Add(_quarkOnly);
		stackPanel.Children.Add(stackPanel3);
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		StackPanel stackPanel5 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		TextBlock textBlock3 = Ui.Caption("保存方式");
		textBlock3.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		stackPanel5.Children.Add(textBlock3);
		EpisodePick.Mode[] array = new EpisodePick.Mode[4]
		{
			EpisodePick.Mode.All,
			EpisodePick.Mode.Only,
			EpisodePick.Mode.From,
			EpisodePick.Mode.Range
		};
		foreach (EpisodePick.Mode mode in array)
		{
			RadioButton rb = new RadioButton
			{
				Style = Ui.St("Pill"),
				Content = ModeTitle(mode),
				GroupName = "pickmode-" + _pickGroup,
				IsChecked = (mode == _mode),
				Tag = mode
			};
			rb.Checked += (object _, RoutedEventArgs _) =>
			{
				_mode = (EpisodePick.Mode)rb.Tag;
				_pickText.Visibility = ((_mode == EpisodePick.Mode.All) ? Visibility.Collapsed : Visibility.Visible);
				UpdatePickSummary();
			};
			stackPanel5.Children.Add(rb);
		}
		stackPanel4.Children.Add(stackPanel5);
		_pickRow.Children.Add(_pickText);
		_pickSummary.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		_pickRow.Children.Add(_pickSummary);
		_pickRow.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		stackPanel4.Children.Add(_pickRow);
		_pickText.Visibility = Visibility.Collapsed;
		stackPanel.Children.Add(stackPanel4);
		stackPanel.Children.Add(_status);
		stackPanel.Children.Add(_bar);
		stackPanel.Children.Add(_matchHost);
		stackPanel.Children.Add(_actions);
		stackPanel.Children.Add(_summary);
		stackPanel.Children.Add(_list);
		Border content = Ui.Card(stackPanel);
		Content = Ui.Page(content);
		ResetPickSummary();
		AppServices.SearchRequested += OnExternalSearch;
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			AppServices.SearchRequested -= OnExternalSearch;
		};
	}

	private WrapPanel BuildChips()
	{
		_chipHost.Children.Clear();
		WrapPanel chipHost = _chipHost;
		chipHost.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		List<string> list = new List<string>();
		try
		{
			list = AppServices.Store.RecentKeywords.ToList();
		}
		catch
		{
		}
		if (list.Count == 0)
		{
			chipHost.Children.Add(Ui.Tiny("还没有搜索记录"));
			return chipHost;
		}
		foreach (string k in list)
		{
			Border border = new Border
			{
				Background = Ui.AppBrush("CardAltBrush"),
				CornerRadius = new CornerRadius(13.0),
				Padding = new Thickness(10.0, 3.0, 3.0, 3.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 6.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				Orientation = Orientation.Horizontal
			};
			TextBlock textBlock = new TextBlock
			{
				Text = k,
				FontSize = 12.0,
				VerticalAlignment = VerticalAlignment.Center,
				Cursor = Cursors.Hand,
				Margin = new Thickness(0.0, 0.0, 4.0, 0.0),
				ToolTip = "点一下搜索：" + k
			};
			textBlock.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				_kw.Text = k;
				SearchAsync(k);
			};
			stackPanel.Children.Add(textBlock);
			Button button = Ui.Btn("×", () =>
			{
				try
				{
					AppServices.Store.ForgetKeyword(k);
				}
				catch
				{
				}
				RebuildChips();
			}, "BtnLink");
			button.MinHeight = 20.0;
			button.Padding = new Thickness(4.0, 0.0, 4.0, 0.0);
			button.ToolTip = "从最近搜索里删掉「" + k + "」";
			stackPanel.Children.Add(button);
			border.Child = stackPanel;
			chipHost.Children.Add(border);
		}
		Button button2 = Ui.Btn("清空记录", () =>
		{
			try
			{
				foreach (string item in AppServices.Store.RecentKeywords.ToList())
				{
					AppServices.Store.ForgetKeyword(item);
				}
			}
			catch
			{
			}
			RebuildChips();
		}, "BtnLink");
		button2.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
		chipHost.Children.Add(button2);
		return chipHost;
	}

	private void RebuildChips()
	{
		if (_chipPanel != null)
		{
			_chipPanel.Children.Clear();
			_chipPanel.Children.Add(BuildChips());
		}
	}

	private void OnExternalSearch(string keyword)
	{
		Dispatcher.Invoke(() =>
		{
			_kw.Text = keyword;
			SearchAsync(keyword);
		});
	}

	private void ResetPickSummary()
	{
		_pickSummary.Text = "缺哪集补哪集（全都要）";
		_pickSummary.Foreground = Ui.AppBrush("TextTertiary");
	}

	private void UpdatePickSummary()
	{
		if (_mode == EpisodePick.Mode.All)
		{
			ResetPickSummary();
			return;
		}
		EpisodePick episodePick = EpisodePick.Parse(_mode, _pickText.Text);
		if (episodePick != null)
		{
			_pickSummary.Text = "将保存：" + episodePick.Summary;
			_pickSummary.Foreground = Ui.AppBrush("OkBrush");
		}
		else
		{
			_pickSummary.Text = ((_mode == EpisodePick.Mode.Range) ? "没写对：比如 200 或 200-289" : "没写对：填一个集号，比如 200");
			_pickSummary.Foreground = Ui.AppBrush("WarnBrush");
		}
	}

	private void SetBusy(bool busy, string status)
	{
		_busy = busy;
		_bar.Visibility = ((!busy) ? Visibility.Collapsed : Visibility.Visible);
		_status.Text = status;
		_go.IsEnabled = !busy;
		_fetch.IsEnabled = !busy && _selected != null;
	}

	public async Task SearchAsync(string keyword)
	{
		keyword = (keyword ?? "").Trim();
		if (keyword.Length == 0)
		{
			_status.Text = "先输入剧名或片名";
			return;
		}
		_cts?.Cancel();
		_cts = new CancellationTokenSource();
		_lastKeyword = keyword;
		AppServices.Store.RememberKeyword(keyword);
		_results.Clear();
		_selected = null;
		_list.Children.Clear();
		_summary.Text = "";
		_matched = null;
		_matchHost.Children.Clear();
		SetBusy(busy: true, $"正在搜索《{keyword}》…（并发查 {ResourceSearch.CurrentSites().Count} 个资源站）");
		_list.Children.Add(Ui.EmptyState("search", "正在搜索《" + keyword + "》…", "资源站多的时候大约 5～20 秒"));
		try
		{
			Progress<string> progress = new Progress<string>((string s) =>
			{
				_status.Text = s;
			});
			_results = (await AppServices.SearchAllAsync(keyword, progress, _cts.Token)) ?? new List<SearchResult>();
			_status.Text = ((_results.Count == 0) ? "没搜到。换个关键词（去掉季数、用正式剧名），或者到设置里多开几个资源站。" : $"搜到 {_results.Count} 条链接，其中夸克 {Enumerable.Count(_results, (SearchResult r) => r.IsQuark)} 条");
			Render();
			MatchShowAsync(keyword, MediaFolder.FromStored((string)_folder.SelectedItem));
		}
		catch (OperationCanceledException)
		{
			_status.Text = "已取消";
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Log.Warn("搜索失败：" + ex3.Message);
			_status.Text = "搜索失败：" + ex3.Message;
			_list.Children.Clear();
			_list.Children.Add(Ui.InfoBox("搜索失败：" + ex3.Message, "error"));
		}
		finally
		{
			_bar.Visibility = Visibility.Collapsed;
			_go.IsEnabled = true;
		}
	}

	private async Task MatchShowAsync(string keyword, MediaFolder folder)
	{
		try
		{
			TmdbItem hit = await TmdbClient.Shared.BestAsync(keyword, folder.TmdbKind, CancellationToken.None);
			if (hit == null)
			{
				await Dispatcher.InvokeAsync(() =>
				{
					_matchHost.Children.Clear();
					_matchHost.Children.Add(new Border
					{
						Style = Ui.St("Card"),
						Child = Ui.InfoBox("没在 TMDB 里对上这部剧（可能没填 Key，或者名字太特殊）。下面照样可以按链接直接获取到网盘。", "warn")
					});
				});
				return;
			}
			_matched = hit;
			_seasons = new List<int>();
			_aired = 0;
			_expected = 0;
			_nextAir = "";
			if (hit.Kind == "tv")
			{
				try
				{
					_seasons = await TmdbClient.Shared.SeasonEpisodeListAsync(hit.Id, "tv", CancellationToken.None);
					(_aired, _nextAir) = await TmdbClient.Shared.AirStatusAsync(hit.Id, _seasons, CancellationToken.None);
				}
				catch
				{
				}
			}
			(TmdbItem Item, int Seasons, int Episodes, JsonElement? Raw)? detail = await TmdbClient.Shared.DetailAsync(hit.Id, hit.Kind, CancellationToken.None);
			if (detail.HasValue)
			{
				_expected = detail.Value.Episodes;
			}
			List<string> cast = await TmdbClient.Shared.CreditsAsync(hit.Id, hit.Kind, CancellationToken.None);
			await Dispatcher.InvokeAsync(() =>
			{
				RenderMatchCard(cast);
			});
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			Log.Warn("识别剧名失败：" + ex2.Message);
		}
	}

	private void RenderMatchCard(List<string> cast)
	{
		_matchHost.Children.Clear();
		if (_matched == null)
		{
			return;
		}
		TmdbItem matched = _matched;
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		PosterBox element = new PosterBox(92.0, 130.0, matched.Poster, (matched.Kind == "movie") ? "movie" : "tv")
		{
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0.0, 0.0, 14.0, 0.0)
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
		wrapPanel.Children.Add(WithM(Ui.Header(matched.TitleLine), 0.0, 0.0, 8.0, 0.0, 460.0));
		wrapPanel.Children.Add(WithM(Ui.Badge((matched.Kind == "movie") ? "电影" : "剧集", Ui.AppBrush("AccentBrush"), Ui.AppBrush("AccentSoft")), 0.0, 0.0, 8.0, 0.0, 0.0));
		if (matched.Rating > 0.0)
		{
			wrapPanel.Children.Add(WithM(Ui.Badge("★ " + matched.Rating.ToString("0.0"), Ui.AppBrush("WarnBrush"), Ui.AppBrush("WarnSoft")), 0.0, 0.0, 0.0, 0.0, 0.0));
		}
		stackPanel.Children.Add(wrapPanel);
		List<string> list = new List<string>();
		if (_aired > 0)
		{
			string text = "已经播到第 " + _aired + " 集";
			if (_expected > _aired)
			{
				text = text + "，还有 " + (_expected - _aired) + " 集没播";
			}
			if (!string.IsNullOrEmpty(_nextAir))
			{
				text = text + "，下一集 " + _nextAir;
			}
			list.Add(text);
		}
		if (_seasons.Count > 1)
		{
			list.Add("共 " + _seasons.Count + " 季：" + string.Join(" / ", _seasons.Select((int c, int i) => "第 " + (i + 1) + " 季 " + ((c > 0) ? (c + " 集") : "集数未知"))));
		}
		if (list.Count > 0)
		{
			TextBlock textBlock = Ui.Tiny(string.Join("；", list));
			textBlock.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
			stackPanel.Children.Add(textBlock);
		}
		if (!string.IsNullOrWhiteSpace(matched.Overview))
		{
			TextBlock content = new TextBlock
			{
				Text = matched.Overview,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.0,
				LineHeight = 19.0,
				MaxHeight = 76.0,
				Foreground = Ui.AppBrush("TextSecondary"),
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			stackPanel.Children.Add(new ScrollViewer
			{
				Content = content,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				MaxHeight = 76.0
			});
		}
		if (cast.Count > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = "主演：" + string.Join("、", cast.Take(8)),
				Style = Ui.St("Tiny"),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			});
		}
		stackPanel.Children.Add(Ui.Tiny("保存方式按上面的选择执行；「加入追更」以后巡检会按这里选的方式补集。"));
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		_matchHost.Children.Add(new Border
		{
			Style = Ui.St("Card"),
			Padding = new Thickness(14.0),
			Child = grid
		});
	}

	private static FrameworkElement WithM(FrameworkElement el, double l, double t, double r, double b, double maxW)
	{
		el.Margin = new Thickness(l, t, r, b);
		el.VerticalAlignment = VerticalAlignment.Center;
		if (maxW > 0.0)
		{
			el.MaxWidth = maxW;
		}
		return el;
	}

	private void Render()
	{
		_list.Children.Clear();
		bool quarkOnly = _quarkOnly.IsChecked == true;
		List<SearchResult> list = (from searchResult in _results
			where !quarkOnly || searchResult.IsQuark
			orderby searchResult.Score descending, searchResult.MaxEpisode descending
			select searchResult).ToList();
		if (list.Count == 0)
		{
			if (_results.Count > 0)
			{
				_list.Children.Add(Ui.EmptyState("info", "这些结果都不是夸克链接", "其他网盘不能直接转存到你的夸克，取消勾选「只看夸克」可以看全部"));
			}
			else if (_lastKeyword.Length > 0)
			{
				_list.Children.Add(Ui.EmptyState("search", "没有搜到结果", "换个关键词再试，比如去掉「第二季」「2024」这类后缀"));
			}
			else
			{
				_list.Children.Add(Ui.EmptyState("search", "输入剧名或片名开始搜索", "搜到的夸克分享会自动挑最全的一条"));
			}
			_fetch.IsEnabled = false;
			return;
		}
		string target = _lastKeyword;
		List<SearchResult> excluded = ((_expected > 0) ? list.Where((SearchResult searchResult) => searchResult.MaxEpisode > _expected).ToList() : new List<SearchResult>());
		List<SearchResult> list2 = list.Where((SearchResult item) => !excluded.Contains(item)).ToList();
		if (list2.Count == 0 && excluded.Count > 0 && !_quarkOnlyIsOn())
		{
			list2 = list.ToList();
			excluded.Clear();
		}
		if (list2.Count == 0)
		{
			list2 = list.ToList();
		}
		if (_selected == null || !list2.Contains(_selected))
		{
			_selected = list2.FirstOrDefault();
		}
		_summary.Text = $"共 {list.Count} 条（可用 {list2.Count} 条{((excluded.Count > 0) ? $"，已排除 {excluded.Count} 条" : "")}），按「集数多 → 来源评分高」排序：";
		int num = 0;
		foreach (SearchResult item in list2.Take(80))
		{
			num++;
			_list.Children.Add(Row(item, num));
		}
		if (list2.Count > 80)
		{
			_list.Children.Add(Ui.Caption($"还有 {list2.Count - 80} 条没显示，换个更精确的关键词可以缩小范围"));
		}
		if (excluded.Count > 0)
		{
			StackPanel stackPanel = Ui.HStack(8.0, Ui.Strong("已排除（集号对不上）"), Ui.Caption("标着第几百集、超过记录的总集数，多半是别的同名短剧"));
			stackPanel.Margin = new Thickness(0.0, 12.0, 0.0, 4.0);
			_list.Children.Add(stackPanel);
			foreach (SearchResult r in excluded.Take(5))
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
				TextBlock element = new TextBlock
				{
					Text = r.Title,
					FontSize = 12.0,
					TextTrimming = TextTrimming.CharacterEllipsis,
					TextWrapping = TextWrapping.NoWrap,
					ToolTip = r.Title,
					VerticalAlignment = VerticalAlignment.Center
				};
				grid.Children.Add(element);
				Button element2 = Ui.Btn("还是用这条", () =>
				{
					_selected = r;
					Render();
				}, "BtnLink");
				Grid.SetColumn(element2, 1);
				grid.Children.Add(element2);
				_list.Children.Add(grid);
			}
		}
		Button button = Ui.Btn("全站搜刮（不选链接，资源站全部结果里只刮这部剧）", () =>
		{
			SearchAsync(string.IsNullOrWhiteSpace(_kw.Text) ? target : _kw.Text.Trim());
		}, "Btn", "refresh");
		button.Margin = new Thickness(0.0, 12.0, 0.0, 0.0);
		button.ToolTip = "没有海报、或者全部链接都对不上时用：按剧名重新扫一遍资源站，按集号合并补齐";
		_list.Children.Add(button);
		_fetch.IsEnabled = !_busy && _selected != null;
	}

	private Border Row(SearchResult r, int index)
	{
		bool flag = r == _selected;
		TextBlock element = new TextBlock
		{
			Text = r.Title,
			FontSize = 13.0,
			FontWeight = (flag ? FontWeights.SemiBold : FontWeights.Normal),
			TextWrapping = TextWrapping.Wrap,
			MaxHeight = 42.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = r.Title
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		UIElementCollection children = stackPanel.Children;
		string text;
		if (flag)
		{
			text = "已选";
		}
		else
		{
			text = ((index == 1) ? "推荐" : "备选");
		}
		children.Add(Ui.Badge(text, flag ? Brushes.White : Ui.AppBrush("TextSecondary"), flag ? Ui.AppBrush("AccentBrush") : Ui.AppBrush("CardAltBrush")));
		if (!string.IsNullOrEmpty(r.Site))
		{
			stackPanel.Children.Add(Spaced(Ui.Badge(r.Site)));
		}
		if (r.MaxEpisode > 0)
		{
			stackPanel.Children.Add(Spaced(Ui.Badge("最多第 " + r.MaxEpisode + " 集", Ui.AppBrush("AccentBrush"), Ui.AppBrush("AccentSoft"))));
		}
		string text2 = SafeQuality(r);
		if (!string.IsNullOrEmpty(text2))
		{
			stackPanel.Children.Add(Spaced(Ui.Badge(text2)));
		}
		if (!string.IsNullOrEmpty(r.Datetime))
		{
			stackPanel.Children.Add(Spaced(Ui.Caption((r.Datetime.Length >= 10) ? r.Datetime.Substring(0, 10) : r.Datetime)));
		}
		if (!r.IsQuark)
		{
			stackPanel.Children.Add(Spaced(Ui.Badge("非夸克", Ui.AppBrush("WarnBrush"), Ui.AppBrush("WarnSoft"))));
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel2.Children.Add(element);
		stackPanel2.Children.Add(stackPanel);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(12.0, 0.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(Ui.Link(flag ? "已选" : "选这条", () =>
		{
			_selected = r;
			Render();
		}));
		stackPanel3.Children.Add(Ui.Link("复制", () =>
		{
			CopyUrl(r);
		}));
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(stackPanel2);
		Grid.SetColumn(stackPanel3, 1);
		grid.Children.Add(stackPanel3);
		Border border = new Border
		{
			Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			CornerRadius = new CornerRadius(8.0),
			Background = (flag ? Ui.AppBrush("AccentSoft") : Ui.AppBrush("CardBrush")),
			BorderBrush = (flag ? Ui.AppBrush("AccentBrush") : Ui.AppBrush("BorderBrush0")),
			BorderThickness = new Thickness(1.0),
			Child = grid,
			Cursor = Cursors.Hand,
			ToolTip = r.Url
		};
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			_selected = r;
			Render();
		};
		return border;
	}

	private static string SafeQuality(SearchResult r)
	{
		try
		{
			return r.QualityLabel ?? "";
		}
		catch
		{
			return "";
		}
	}

	private bool _quarkOnlyIsOn()
	{
		return _quarkOnly.IsChecked == true;
	}

	private static UIElement Spaced(UIElement el)
	{
		if (el is FrameworkElement frameworkElement)
		{
			frameworkElement.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		}
		return el;
	}

	private void CopyUrl(SearchResult? r)
	{
		if (r == null)
		{
			Dialog.Info(Window.GetWindow(this), "复制链接", "先在列表里选一条链接。");
			return;
		}
		try
		{
			Clipboard.SetText(r.Url);
			AppServices.ToastMessage("链接已复制");
		}
		catch (Exception ex)
		{
			Dialog.Error(Window.GetWindow(this), "复制失败", ex.Message);
		}
	}

	private async Task FetchAsync()
	{
		if (_selected == null)
		{
			return;
		}
		MediaFolder folder = MediaFolder.FromStored((string)_folder.SelectedItem);
		EpisodePick pick = null;
		if (_mode != EpisodePick.Mode.All)
		{
			pick = EpisodePick.Parse(_mode, _pickText.Text);
			if (pick == null)
			{
				UpdatePickSummary();
				Dialog.Warn(Window.GetWindow(this), "集号没写对", "保存方式不是「全都存」时，需要在右边填集号，比如 200 或 200-289。");
				return;
			}
		}
		string title = (string.IsNullOrWhiteSpace(_kw.Text) ? _lastKeyword : _kw.Text.Trim());
		SetBusy(busy: true, $"正在转存到「{folder.RawValue}/{title}」…");
		try
		{
			Progress<string> progress = new Progress<string>((string s) =>
			{
				_status.Text = s;
			});
			ShowOutcome(await AppServices.Transfer.TransferAsync(_selected, folder, title, pick, manualImport: false, progress), title);
		}
		catch (Exception ex)
		{
			Log.Error("转存失败：" + ex);
			SetBusy(busy: false, "转存失败：" + ex.Message);
			Dialog.Error(Window.GetWindow(this), "转存失败", ex.Message);
			return;
		}
		SetBusy(busy: false, _status.Text);
	}

	private void ShowOutcome(TransferOutcome o, string title)
	{
		if (o.Ok)
		{
			_status.Text = o.Message;
			StringBuilder stringBuilder = new StringBuilder();
			stringBuilder.AppendLine(o.Message);
			if (o.AddedEpisodes.Count > 0)
			{
				stringBuilder.AppendLine("新增集数：" + string.Join("、", o.AddedEpisodes.Take(100)));
			}
			if (o.AllEpisodes.Count > 0)
			{
				stringBuilder.AppendLine("网盘里现在共有 " + o.AllEpisodes.Count + " 集");
			}
			if (o.AddedBytes > 0)
			{
				stringBuilder.AppendLine("本次大小：" + FormatSize(o.AddedBytes));
			}
			if (!string.IsNullOrEmpty(o.OrganizedAs))
			{
				stringBuilder.AppendLine("整理成：" + o.OrganizedAs);
			}
			stringBuilder.AppendLine(o.Renamed ? "文件已按 Infuse 规则改名" : "改名没完成（下次整理会再试）");
			WatchItem watchItem = AppServices.Store.AddWatch(new WatchItem
			{
				Title = title,
				Keyword = title,
				Folder = MediaFolder.FromStored((string)_folder.SelectedItem).RawValue,
				Poster = "",
				SeenUrls = ((_selected != null) ? new List<string> { _selected.Url } : new List<string>())
			});
			if (watchItem != null)
			{
				stringBuilder.AppendLine("已加入追更：以后有新集会自动补齐。");
			}
			Dialog.Success(Window.GetWindow(this), "获取成功", stringBuilder.ToString());
		}
		else
		{
			_status.Text = o.Message;
			Dialog.Warn(Window.GetWindow(this), "没有转存", o.Message);
		}
	}

	private void AddToWatch()
	{
		string text = (string.IsNullOrWhiteSpace(_kw.Text) ? _lastKeyword : _kw.Text.Trim());
		if (string.IsNullOrWhiteSpace(text))
		{
			Dialog.Info(Window.GetWindow(this), "加入追更", "先搜索一部剧或电影。");
			return;
		}
		AppServices.Store.AddWatch(new WatchItem
		{
			Title = text,
			Keyword = text,
			Folder = MediaFolder.FromStored((string)_folder.SelectedItem).RawValue,
			SeenUrls = ((_selected != null) ? new List<string> { _selected.Url } : new List<string>())
		});
		_status.Text = "已加入追更：" + text + "（之后有新集自动转存）";
	}

	private static string ModeTitle(EpisodePick.Mode m)
	{
		return m switch
		{
			EpisodePick.Mode.All => "全都存", 
			EpisodePick.Mode.Only => "只存这几集", 
			EpisodePick.Mode.From => "从第几集起", 
			EpisodePick.Mode.Range => "某个区间", 
			_ => "全都存", 
		};
	}

	public static string FormatSize(long bytes)
	{
		if (bytes <= 0)
		{
			return "0 MB";
		}
		double num = (double)bytes / 1024.0 / 1024.0;
		return (num >= 1024.0) ? ((num / 1024.0).ToString("0.00") + " GB") : (num.ToString("0") + " MB");
	}
}
