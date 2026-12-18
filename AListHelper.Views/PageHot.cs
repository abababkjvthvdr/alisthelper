using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AListHelper.Views;

public sealed class PageHot : UserControl
{
	private readonly TextBlock _headerLine = new TextBlock
	{
		Style = Ui.St("Header"),
		FontSize = 13.5,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock _status = Ui.Caption("");

	private readonly TextBlock _source = Ui.Tiny("");

	private readonly FlowPanel _flow = new FlowPanel();

	private readonly StackPanel _flowWrap = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly ProgressBar _bar = new ProgressBar
	{
		IsIndeterminate = true,
		Visibility = Visibility.Collapsed,
		Width = 160.0,
		VerticalAlignment = VerticalAlignment.Center,
		Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
	};

	private readonly StackPanel _detailHost = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly Border _detailCard;

	private readonly Border _listCard;

	private readonly Button _reload;

	private string _region = "国内";

	private string _kind = "剧集";

	private string _ranking = "热度";

	private List<RecommendItem> _items = new List<RecommendItem>();

	private CancellationTokenSource? _cts;

	private bool _loading;

	private Func<(EpisodePick.Mode mode, string text)>? _pickModeGetter;

	private Func<int>? _seasonGetter;

	private MediaFolder selectedFolder = MediaFolder.Tv;

	public PageHot()
	{
		_reload = Ui.Btn("换一批", () =>
		{
			LoadAsync(reset: false);
		}, "Btn", "refresh");
		_detailCard = Ui.Card(_detailHost);
		_detailCard.Visibility = Visibility.Collapsed;
		StackPanel element = Ui.HStack(10.0, new IconGlyph
		{
			Kind = "flame",
			Size = 20.0,
			Color = Ui.AppBrush("WarnBrush")
		}, Ui.Title("推荐"), _headerLine);
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			},
			Children = { (UIElement)element }
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(_bar);
		stackPanel.Children.Add(_reload);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		_status.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel2.Children.Add(grid);
		stackPanel2.Children.Add(_status);
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 12.0, 0.0, 6.0)
		};
		wrapPanel.Children.Add(Group("地区", new string[2] { "国内", "海外" }, _region, (string v) =>
		{
			_region = v;
			AppServices.Recommend.ClearCache();
			_items = new List<RecommendItem>();
			_flow.Children.Clear();
			UpdateSourceText();
			LoadAsync(reset: true);
		}));
		wrapPanel.Children.Add(Group("类型", new string[3] { "电影", "剧集", "动漫" }, _kind, (string v) =>
		{
			_kind = v;
			AppServices.Recommend.ClearCache();
			_items = new List<RecommendItem>();
			_flow.Children.Clear();
			LoadAsync(reset: true);
		}));
		wrapPanel.Children.Add(Group("排序", new string[4] { "热度", "评分", "更新时间", "上映时间" }, _ranking, (string v) =>
		{
			_ranking = v;
			AppServices.Recommend.ClearCache();
			_items = new List<RecommendItem>();
			_flow.Children.Clear();
			LoadAsync(reset: true);
		}));
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		TextBlock textBlock = Ui.Tiny("来源");
		textBlock.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		stackPanel3.Children.Add(textBlock);
		stackPanel3.Children.Add(_source);
		UpdateSourceText();
		_flowWrap.Children.Add(_flow);
		Border element2 = (_listCard = Ui.Card(_flowWrap));
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel4.Children.Add(stackPanel2);
		stackPanel4.Children.Add(wrapPanel);
		stackPanel4.Children.Add(stackPanel3);
		stackPanel4.Children.Add(_detailCard);
		stackPanel4.Children.Add(element2);
		Content = Ui.Page(stackPanel4);
		Loaded += (object _, RoutedEventArgs _) =>
		{
			if (_items.Count == 0 && !_loading)
			{
				LoadAsync(reset: true);
			}
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			_cts?.Cancel();
		};
	}

	private void UpdateSourceText()
	{
		_source.Text = ((_region == "国内") ? "TMDB 数据 · 爱奇艺 · 优酷 · 腾讯视频 · bilibili（只收这些平台上能看的）" : "TMDB 数据 · Netflix · HBO Max · Amazon Prime Video · Hulu · Paramount+ · Peacock · Crunchyroll · Viki（只收这些平台上包月能看的）");
	}

	private static Border Group(string label, string[] options, string selected, Action<string> onPick)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		TextBlock textBlock = Ui.Caption(label);
		textBlock.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		wrapPanel.Children.Add(textBlock);
		string groupName = "g-" + Guid.NewGuid().ToString("N");
		foreach (string o in options)
		{
			RadioButton radioButton = new RadioButton
			{
				GroupName = groupName,
				Style = Ui.St("Pill"),
				Content = o,
				IsChecked = (o == selected)
			};
			radioButton.Checked += (object _, RoutedEventArgs _) =>
			{
				onPick(o);
			};
			wrapPanel.Children.Add(radioButton);
		}
		return new Border
		{
			Child = wrapPanel,
			Margin = new Thickness(0.0, 0.0, 18.0, 8.0),
			VerticalAlignment = VerticalAlignment.Center
		};
	}

	private async Task LoadAsync(bool reset)
	{
		if (_loading)
		{
			return;
		}
		_cts?.Cancel();
		_cts = new CancellationTokenSource();
		_loading = true;
		_bar.Visibility = Visibility.Visible;
		_bar.Width = 90.0;
		_status.Text = "正在加载…";
		_headerLine.Text = "· " + _region + "·" + _kind;
		UpdateSourceText();
		try
		{
			Progress<string> progress = new Progress<string>((string s) =>
			{
				_status.Text = s;
			});
			_items = (await AppServices.Recommend.LoadAsync(_region, _kind, _ranking, reset, progress, _cts.Token)) ?? new List<RecommendItem>();
			if (_items.Count == 0 && _region == "海外")
			{
				_status.Text = (TmdbClient.HasAccess ? "没有拿到数据，点「换一批」或检查网络" : "海外榜需要 TMDB Key：到「设置 → TMDB 元数据」填一个（免费）");
			}
			Render();
			TextBlock status = _status;
			string text;
			if (_items.Count > 0)
			{
				text = $"共 {_items.Count} 部";
			}
			else
			{
				text = (_status.Text.StartsWith("正在") ? "没有拿到数据" : _status.Text);
			}
			status.Text = text;
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			_status.Text = "加载失败：" + ex3.Message;
			Log.Warn("推荐加载失败：" + ex3.Message);
		}
		finally
		{
			_loading = false;
			_bar.Visibility = Visibility.Collapsed;
		}
	}

	private void Render()
	{
		_flow.Children.Clear();
		if (_items.Count == 0)
		{
			_flowWrap.Children.Clear();
			_flowWrap.Children.Add(Ui.EmptyState("flame", "没有拿到榜单数据", (AppServices.Settings.TmdbKey.Length == 0) ? "推荐榜用 TMDB 出数据。到「设置 → TMDB」填一个 API Key（免费）就能用。" : "可能是网络连不上 TMDB。到「设置 → TMDB」点「测试」看看，或者过一会儿再点「换一批」。"));
			return;
		}
		if (_flowWrap.Children.Count == 0 || !_flowWrap.Children.Contains(_flow))
		{
			_flowWrap.Children.Insert(0, _flow);
		}
		foreach (RecommendItem item in _items)
		{
			_flow.Children.Add(Card(item));
		}
	}

	private Border Card(RecommendItem it)
	{
		PosterBox element = new PosterBox(0.0, 0.0, it.Poster, (_kind == "电影") ? "movie" : ((_kind == "动漫") ? "star" : "tv"))
		{
			Height = 176.0,
			Width = 116.0,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Top
		};
		TextBlock element2 = new TextBlock
		{
			Text = it.Title,
			FontSize = 12.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			MaxHeight = 36.0,
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = it.Title,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		TextBlock element3 = new TextBlock
		{
			Text = it.MetaLine,
			Style = Ui.St("Tiny"),
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
		};
		TextBlock element4 = new TextBlock
		{
			Text = ((it.Score > 0.0) ? ("★ " + it.Score.ToString("0.0")) : ""),
			FontSize = 11.0,
			Foreground = Ui.AppBrush("WarnBrush"),
			TextTrimming = TextTrimming.CharacterEllipsis,
			TextWrapping = TextWrapping.NoWrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(element2);
		stackPanel.Children.Add(element3);
		stackPanel.Children.Add(element4);
		Border b = new Border
		{
			Child = stackPanel,
			Padding = new Thickness(8.0, 8.0, 8.0, 6.0),
			CornerRadius = new CornerRadius(8.0),
			Background = Ui.AppBrush("CardBrush"),
			BorderBrush = Ui.AppBrush("BorderBrush0"),
			BorderThickness = new Thickness(1.0),
			Cursor = Cursors.Hand,
			ToolTip = it.Title + ((it.Year.Length > 0) ? ("（" + it.Year + "）") : ""),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch
		};
		b.MouseEnter += (object _, MouseEventArgs _) =>
		{
			b.BorderBrush = Ui.AppBrush("AccentBrush");
		};
		b.MouseLeave += (object _, MouseEventArgs _) =>
		{
			b.BorderBrush = Ui.AppBrush("BorderBrush0");
		};
		b.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			ShowDetail(it);
		};
		return b;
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

	private async Task FillSeasonAndAirAsync(string tmdbId, StackPanel host)
	{
		List<int> seasons = new List<int>();
		int aired = 0;
		int total = 0;
		string next = "";
		try
		{
			if (tmdbId.Length > 0)
			{
				seasons = await TmdbClient.Shared.SeasonEpisodeListAsync(tmdbId, "tv", CancellationToken.None);
				(int Aired, string NextDate) air = await TmdbClient.Shared.AirStatusAsync(tmdbId, seasons, CancellationToken.None);
				aired = air.Aired;
				next = air.NextDate;
				(TmdbItem Item, int Seasons, int Episodes, JsonElement? Raw)? d = await TmdbClient.Shared.DetailAsync(tmdbId, "tv", CancellationToken.None);
				if (d.HasValue)
				{
					total = d.Value.Episodes;
				}
			}
		}
		catch
		{
		}
		string airLine = "";
		if (aired > 0)
		{
			airLine = "已经播到第 " + aired + " 集";
			if (total > aired)
			{
				airLine = airLine + "，还有 " + (total - aired) + " 集没播";
			}
			if (!string.IsNullOrEmpty(next))
			{
				airLine = airLine + "，下一集 " + next;
			}
		}
		int choices = Math.Max(Enumerable.Count(seasons, (int s) => s > 0), (total <= 60) ? 1 : 12);
		await Dispatcher.InvokeAsync(() =>
		{
			host.Children.Clear();
			if (!string.IsNullOrEmpty(airLine))
			{
				TextBlock textBlock = Ui.Tiny(airLine);
				textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
				host.Children.Add(textBlock);
			}
			if (choices > 1)
			{
				WrapPanel wrapPanel = new WrapPanel
				{
					Orientation = Orientation.Horizontal
				};
				TextBlock textBlock2 = Ui.Caption("季");
				textBlock2.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
				wrapPanel.Children.Add(textBlock2);
				List<string> list = new List<string> { "哪一季都算" };
				for (int i = 1; i <= Math.Min(choices, 30); i++)
				{
					string item = ((total > 60 && Enumerable.Count(seasons, (int s) => s > 0) <= 1) ? ("第 " + i + " 番（年番 / 分季资源）") : ((i > seasons.Count || seasons[i - 1] <= 0) ? ("第 " + i + " 季") : ("第 " + i + " 季（" + seasons[i - 1] + " 集）")));
					list.Add(item);
				}
				ComboBox combo = Ui.Combo(list, list[0], 220.0);
				combo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
				{
				};
				wrapPanel.Children.Add(combo);
				TextBlock textBlock3 = Ui.Tiny((total > 60 && Enumerable.Count(seasons, (int s) => s > 0) <= 1) ? "选一季/一番就只存这一段的集" : "选一季就只存这一季");
				textBlock3.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
				wrapPanel.Children.Add(textBlock3);
				host.Children.Add(wrapPanel);
				_seasonGetter = () => combo.SelectedIndex;
			}
		});
	}

	private void ShowDetail(RecommendItem it)
	{
		_detailHost.Children.Clear();
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		PosterBox element = new PosterBox(96.0, 136.0, it.Poster, (_kind == "电影") ? "movie" : "tv")
		{
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(0.0, 0.0, 16.0, 0.0)
		};
		grid.Children.Add(element);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		Grid element2 = Ui.SpaceBetween(Ui.Header(it.Title), Ui.Btn("关闭", () =>
		{
			_detailCard.Visibility = Visibility.Collapsed;
		}, "BtnLink", "close"));
		stackPanel.Children.Add(element2);
		TextBlock textBlock = Ui.Caption(it.MetaLine + ((it.Score > 0.0) ? $" · ★ {it.Score:0.0}" : ""));
		textBlock.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		TextBlock textBlock2 = new TextBlock
		{
			Text = (string.IsNullOrWhiteSpace(it.Overview) ? "（正在取简介…）" : it.Overview),
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			LineHeight = 20.0,
			MaxHeight = 120.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Foreground = Ui.AppBrush("TextSecondary")
		};
		ScrollViewer element3 = new ScrollViewer
		{
			Content = textBlock2,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			MaxHeight = 120.0
		};
		stackPanel.Children.Add(element3);
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		Button button = Ui.Btn("追踪", () =>
		{
			TrackAsync(it, selectedFolder);
		}, "BtnPrimary", "star");
		button.ToolTip = "按下面选的保存方式全自动：挑分享、补齐缺集、收进网盘、改名，并提示新增了几集 / 还差几集";
		wrapPanel.Children.Add(button);
		Button button2 = Ui.Btn("自己选版本（获取到网盘）", () =>
		{
			AppServices.OpenHubAndSearch(it.Title);
		}, "Btn", "search");
		button2.Margin = new Thickness(6.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(button2);
		Button element4 = Ui.Btn("按这个名字搜索", () =>
		{
			AppServices.OpenHubAndSearch(it.Title);
		}, "Btn", "search");
		wrapPanel.Children.Add(element4);
		stackPanel.Children.Add(wrapPanel);
		List<RadioButton> pickModes = new List<RadioButton>();
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		TextBlock textBlock3 = Ui.Caption("保存方式");
		textBlock3.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		wrapPanel2.Children.Add(textBlock3);
		string groupName = "hotpick-" + Guid.NewGuid().ToString("N");
		EpisodePick.Mode[] array = new EpisodePick.Mode[4]
		{
			EpisodePick.Mode.All,
			EpisodePick.Mode.Only,
			EpisodePick.Mode.From,
			EpisodePick.Mode.Range
		};
		foreach (EpisodePick.Mode mode in array)
		{
			RadioButton radioButton = new RadioButton
			{
				GroupName = groupName,
				Style = Ui.St("Pill"),
				Content = ModeTitle(mode),
				IsChecked = (mode == EpisodePick.Mode.All),
				Tag = mode
			};
			pickModes.Add(radioButton);
			wrapPanel2.Children.Add(radioButton);
		}
		stackPanel.Children.Add(wrapPanel2);
		TextBox pickBox = Ui.Box("", "集号，例如 200 或 200-289", 240.0);
		pickBox.Visibility = Visibility.Collapsed;
		pickBox.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel.Children.Add(pickBox);
		foreach (RadioButton rb in pickModes)
		{
			rb.Checked += (object _, RoutedEventArgs _) =>
			{
				pickBox.Visibility = (((EpisodePick.Mode)rb.Tag == EpisodePick.Mode.All) ? Visibility.Collapsed : Visibility.Visible);
			};
		}
		_pickModeGetter = () => (mode: CurrentMode(), text: pickBox.Text);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(stackPanel2);
		_seasonGetter = () => 0;
		if (!it.IsMovie)
		{
			string tmdbId = new string((it.TmdbId ?? "").Split('-')[0].Where(char.IsDigit).ToArray());
			FillSeasonAndAirAsync(tmdbId, stackPanel2);
		}
		stackPanel.Children.Add(Ui.Tiny("「追踪」= 按上面选的保存方式全自动：挑分享、补齐缺集、收进网盘、改名。每次巡检都会按这个方式补。"));
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		_detailHost.Children.Add(grid);
		_detailCard.Visibility = Visibility.Visible;
		FillOverviewAsync(it, textBlock2, textBlock);
		EpisodePick.Mode CurrentMode()
		{
			return (pickModes.FirstOrDefault((RadioButton r) => r.IsChecked == true)?.Tag is EpisodePick.Mode mode2) ? mode2 : EpisodePick.Mode.All;
		}
	}

	private async Task FillOverviewAsync(RecommendItem it, TextBlock overview, TextBlock meta)
	{
		try
		{
			TmdbDetailInfo d = await AppServices.Tmdb.DetailAsync(it.TmdbId, it.IsMovie, CancellationToken.None);
			if (d != null)
			{
				if (!string.IsNullOrWhiteSpace(d.Overview))
				{
					overview.Text = d.Overview;
				}
				if (d.Cast.Count > 0)
				{
					overview.Text = overview.Text + "\n\n主演：" + string.Join("、", d.Cast.Take(10));
				}
				if (d.TotalEpisodes > 0)
				{
					meta.Text = it.MetaLine + $" · 共 {d.TotalEpisodes} 集";
				}
			}
		}
		catch
		{
		}
	}

	private async Task TrackAsync(RecommendItem it, MediaFolder? folderOverride = null)
	{
		MediaFolder folder = folderOverride ?? ((it.IsMovie || _kind == "电影") ? MediaFolder.Movie : MediaFolder.Tv);
		EpisodePick pick = null;
		var (mode, text) = _pickModeGetter?.Invoke() ?? (EpisodePick.Mode.All, "");
		if (mode != EpisodePick.Mode.All || (_seasonGetter?.Invoke() ?? 0) > 0)
		{
			pick = EpisodePick.Parse(mode, text);
			if (pick == null)
			{
				Dialog.Warn(Window.GetWindow(this), "集号没写对", "保存方式不是「全都存」时，需要填集号，例如 200 或 200-289。");
				return;
			}
		}
		WatchItem w = AppServices.Store.AddWatch(new WatchItem
		{
			Title = it.Title,
			Keyword = it.Title,
			Folder = folder.RawValue,
			Poster = (it.Poster ?? "")
		});
		try
		{
			if (w != null)
			{
				await AppServices.Store.RefreshManualPosterAsync(w.Id);
			}
		}
		catch
		{
		}
		int season = _seasonGetter?.Invoke() ?? 0;
		if (pick != null && season > 0)
		{
			pick.Season = season;
		}
		if (w != null && pick != null)
		{
			AppServices.Store.UpdateWatch(w.Id, (WatchItem x) =>
			{
				x.PickMode = mode.ToString();
				x.PickText = pick.Text;
				x.PickSeason = season;
			});
		}
		else if (w != null && season > 0)
		{
			AppServices.Store.UpdateWatch(w.Id, (WatchItem x) =>
			{
				x.PickSeason = season;
			});
		}
		if (!AppServices.Store.IsQuarkConnected)
		{
			Dialog.Info(Window.GetWindow(this), "已追踪", "已追踪《" + it.Title + "》。\n\n还没连接夸克网盘：到「设置 → 夸克网盘」扫码登录后，巡检时才会自动补齐。");
			return;
		}
		await Dialog.TrackProgress(Window.GetWindow(this), "追踪《" + it.Title + "》", async (IProgress<string> progress) =>
		{
			TransferOutcome r = await AppServices.Watch.CheckOneAsync(w.Id);
			return (r.Ok ? "✅ " : "⚠\ufe0f ") + r.Detail;
		});
	}
}
