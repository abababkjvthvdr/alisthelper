using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AListHelper.Views;

public sealed class LinkCard : Border
{
	private readonly ManualShare _share;

	private readonly MediaFolder _folder;

	private readonly Action _onDelete;

	public LinkCard(ManualShare s, Action onDelete)
	{
		_share = s;
		_folder = s.Folder;
		_onDelete = onDelete;
		Grid grid = new Grid
		{
			MinHeight = 34.0
		};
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
		PosterBox posterBox = new PosterBox(28.0, 38.0, s.Poster, _folder.IsMovie ? "movie" : "tv")
		{
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		posterBox.VerticalAlignment = VerticalAlignment.Center;
		grid.Children.Add(posterBox);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical,
			VerticalAlignment = VerticalAlignment.Center
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		wrapPanel.Children.Add(Ui.OneLineStrong(s.Title));
		List<string> list = new List<string> { _folder.IsMovie ? "电影" : "剧集" };
		if (!string.IsNullOrEmpty(s.SaveMode) && s.SaveMode != "all")
		{
			list.Add(EpisodePick.FromModeName(s.SaveMode, s.SaveText).Summary);
		}
		if (s.WatchedEnabled)
		{
			list.Add("已观看 " + (_folder.IsMovie ? (s.WatchedPartsText + " 部") : s.WatchedText));
		}
		TextBlock textBlock = Ui.Tiny(string.Join(" · ", list.Where((string x) => !string.IsNullOrWhiteSpace(x))));
		textBlock.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(textBlock);
		stackPanel.Children.Add(wrapPanel);
		StackPanel details = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Visibility = Visibility.Collapsed,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		details.Children.Add(Ui.OneLine(s.Url));
		details.Children.Add(SaveModeEditor(s));
		details.Children.Add(WatchedEditor(s));
		if (!string.IsNullOrEmpty(s.LastError))
		{
			details.Children.Add(Ui.Status(s.LastError, ok: false));
		}
		else if (s.LastImportedAt.HasValue)
		{
			details.Children.Add(Ui.Tiny("上次转存：" + s.LastImportedAt.Value.ToString("yyyy-MM-dd HH:mm")));
		}
		stackPanel.Children.Add(details);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		};
		Button more = Ui.Btn("详情", () =>
		{
		});
		more.Click += (object _, RoutedEventArgs _) =>
		{
			bool flag = details.Visibility != Visibility.Visible;
			details.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			more.Content = (flag ? "收起" : "详情");
		};
		stackPanel2.Children.Add(more);
		Button button = Ui.Btn("更新", () =>
		{
			Update(_share.Id);
		});
		button.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		button.ToolTip = (_folder.IsMovie ? "按当前设置检查一次：还没存过的就补进来（已观看的那几部不补）" : "检查这条分享：有比现在更新的集就补进来（已观看的不补）——和定时巡检完全一样");
		stackPanel2.Children.Add(button);
		Button button2 = Ui.Btn("删除", () =>
		{
			Del(_share.Id, _share.Title);
		}, "BtnDanger", "trash");
		button2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		stackPanel2.Children.Add(button2);
		Grid.SetColumn(stackPanel2, 2);
		grid.Children.Add(stackPanel2);
		Padding = new Thickness(8.0, 3.0, 8.0, 3.0);
		Margin = new Thickness(0.0, 0.0, 0.0, 3.0);
		CornerRadius = new CornerRadius(8.0);
		Background = Ui.AppBrush("CardBrush");
		BorderBrush = Ui.AppBrush("BorderBrush0");
		BorderThickness = new Thickness(1.0);
		Child = grid;
	}

	private UIElement SaveModeEditor(ManualShare s)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		TextBlock textBlock = Ui.Tiny("保存方式");
		textBlock.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(textBlock);
		ComboBox combo = Ui.Combo((!_folder.IsMovie) ? new string[4] { "全都存", "只存这几集", "从第几集起", "某个区间" } : new string[4] { "全都存", "只存这几部", "从第几部起", "某个区间" }, "全都存", 120.0);
		TextBox box = Ui.Box(s.SaveText ?? "", _folder.IsMovie ? "例如 2 3 7" : "例如 1 2 5 6 8", 180.0);
		int num = (s.SaveMode ?? "all").ToLowerInvariant() switch
		{
			"only" => 1, 
			"from" => 2, 
			"range" => 3, 
			_ => 0, 
		};
		combo.SelectedIndex = num;
		box.Visibility = ((num == 0) ? Visibility.Collapsed : Visibility.Visible);
		Action apply = () =>
		{
			EpisodePick.Mode mode = combo.SelectedIndex switch
			{
				1 => EpisodePick.Mode.Only, 
				2 => EpisodePick.Mode.From, 
				3 => EpisodePick.Mode.Range, 
				_ => EpisodePick.Mode.All, 
			};
			EpisodePick episodePick = EpisodePick.Parse(mode, box.Text);
			if (mode != EpisodePick.Mode.All && episodePick == null)
			{
				box.BorderBrush = Ui.AppBrush("DangerBrush");
			}
			else
			{
				box.BorderBrush = Ui.AppBrush("BorderBrush0");
				AppServices.Store.SetManualSaveMode(s.Id, episodePick ?? new EpisodePick
				{
					Picked = EpisodePick.Mode.All,
					Text = box.Text
				});
			}
		};
		combo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			box.Visibility = ((combo.SelectedIndex == 0) ? Visibility.Collapsed : Visibility.Visible);
			apply();
		};
		box.LostFocus += (object _, RoutedEventArgs _) =>
		{
			apply();
		};
		box.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				apply();
				e.Handled = true;
			}
		};
		combo.MinWidth = 110.0;
		combo.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(combo);
		wrapPanel.Children.Add(box);
		return wrapPanel;
	}

	private UIElement WatchedEditor(ManualShare s)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		CheckBox ck = Ui.Check("已观看", s.WatchedEnabled);
		wrapPanel.Children.Add(ck);
		FrameworkElement frameworkElement = ck;
		frameworkElement.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		if (_folder.IsMovie)
		{
			TextBox parts = Ui.Box(s.WatchedPartsText ?? "", "第几部，例如 1,2,5", 170.0);
			Action applyM = () =>
			{
				AppServices.Store.SetManualWatchedParts(s.Id, parts.Text, ck.IsChecked == true);
			};
			ck.Click += (object _, RoutedEventArgs _) =>
			{
				applyM();
			};
			parts.LostFocus += (object _, RoutedEventArgs _) =>
			{
				applyM();
			};
			parts.PreviewKeyDown += (object _, KeyEventArgs e) =>
			{
				if (e.Key == Key.Return)
				{
					applyM();
					e.Handled = true;
				}
			};
			wrapPanel.Children.Add(parts);
			TextBlock textBlock = Ui.Tiny("打勾后这些部不保存");
			textBlock.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
			wrapPanel.Children.Add(textBlock);
			return wrapPanel;
		}
		TextBlock textBlock2 = Ui.Tiny("季");
		textBlock2.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		wrapPanel.Children.Add(textBlock2);
		TextBox sea = Ui.Box(s.WatchedSeason?.ToString() ?? "", "季", 50.0);
		sea.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		wrapPanel.Children.Add(sea);
		TextBlock textBlock3 = Ui.Tiny("集");
		textBlock3.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		wrapPanel.Children.Add(textBlock3);
		TextBox from = Ui.Box(s.WatchedFrom?.ToString() ?? "", "从", 56.0);
		from.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		wrapPanel.Children.Add(from);
		TextBlock textBlock4 = Ui.Tiny("到");
		textBlock4.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		wrapPanel.Children.Add(textBlock4);
		TextBox to = Ui.Box(s.WatchedTo?.ToString() ?? "", "到", 56.0);
		to.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(to);
		ck.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Store.SetManualWatchedEnabled(s.Id, ck.IsChecked == true);
		};
		sea.LostFocus += (object _, RoutedEventArgs _) =>
		{
			AppServices.Store.SetManualWatchedSeason(s.Id, Num(sea.Text));
		};
		from.LostFocus += (object _, RoutedEventArgs _) =>
		{
			AppServices.Store.SetManualWatchedFrom(s.Id, Num(from.Text));
		};
		to.LostFocus += (object _, RoutedEventArgs _) =>
		{
			AppServices.Store.SetManualWatchedTo(s.Id, Num(to.Text));
		};
		TextBlock textBlock5 = Ui.Tiny("勾选后这一段不补，只补后面的新集");
		textBlock5.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(textBlock5);
		return wrapPanel;
		static int? Num(string? v)
		{
			int result;
			return int.TryParse((v ?? "").Trim(), out result) ? new int?(result) : ((int?)null);
		}
	}

	private static void Update(string id)
	{
		if (!AppServices.Store.IsQuarkConnected)
		{
			AppServices.ToastMessage("先在设置里连接夸克网盘");
			return;
		}
		AppServices.ToastMessage("正在检查有没有新集…");
		Task.Run(async () =>
		{
			try
			{
				ManualShare share = AppServices.Store.ManualShareById(id);
				if (share == null)
				{
					AppServices.ToastMessage("这条链接已经不在了");
				}
				else
				{
					(List<(int Season, int Ep)> Keys, List<string> Names) before = await AppServices.Watch.SnapshotAsync(share.Title, share.Folder).ConfigureAwait(continueOnCapturedContext: false);
					TransferOutcome r = await AppServices.Watch.UpdateManualShareAsync(share).ConfigureAwait(continueOnCapturedContext: false);
					(List<(int Season, int Ep)> Keys, List<string> Names) after = await AppServices.Watch.SnapshotAsync((r.OrganizedAs.Length == 0) ? share.Title : r.OrganizedAs, share.Folder).ConfigureAwait(continueOnCapturedContext: false);
					string msg = "《" + share.Title + "》" + r.Message;
					AppServices.ToastMessage(msg);
					try
					{
						string head = ((!r.Ok) ? ("《" + share.Title + "》更新失败") : (r.Renamed ? ("《" + share.Title + "》已更新并改名") : ("《" + share.Title + "》已更新（改名待补）")));
						string body = (r.Ok ? WatchScheduler.PushDetail(share.Title, before, after, (r.OrganizedAs.Length == 0) ? share.Title : r.OrganizedAs, r.Renamed) : r.Message);
						await BarkService.SendAsync(head, body, "已保存链接").ConfigureAwait(continueOnCapturedContext: false);
					}
					catch (Exception ex)
					{
						Log.Warn("更新推送失败：" + ex.Message);
					}
				}
			}
			catch (Exception ex2)
			{
				Exception ex3 = ex2;
				Log.Warn("更新失败：" + ex3.Message);
				AppServices.ToastMessage("更新失败：" + ex3.Message);
			}
		});
	}

	private void Del(string id, string title)
	{
		if (Dialog.Confirm(Window.GetWindow(Application.Current?.MainWindow), "删除链接", "删除《" + title + "》这条链接？\n\n已经存进网盘的文件不会被删除。", "删除"))
		{
			AppServices.Store.RemoveManualShare(id);
			AppServices.ToastMessage("已删除《" + title + "》");
			_onDelete?.Invoke();
		}
	}
}
