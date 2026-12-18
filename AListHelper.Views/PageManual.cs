using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AListHelper.Views;

public sealed class PageManual : UserControl
{
	private readonly MediaFolder _folder;

	private readonly TextBox _title = Ui.Box("", "作品名，例如 仙逆 / 七宗罪");

	private readonly TextBox _url = Ui.Box("", "夸克分享链接，例如 https://pan.quark.cn/s/xxxx");

	private readonly ComboBox _mode;

	private readonly TextBox _modeText = Ui.Box("", "", 170.0);

	private readonly TextBlock _status = Ui.Caption("");

	private readonly StackPanel _list = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly TextBlock _count = Ui.Caption("");

	private readonly TextBox _filter = Ui.Box("", "搜索剧名 / 片名 / 链接");

	private readonly CheckBox _newWatched = Ui.Check("勾选", isChecked: false);

	private readonly TextBox _newSeason = Ui.Box("", "季", 52.0);

	private readonly TextBox _newFrom = Ui.Box("", "从", 60.0);

	private readonly TextBox _newTo = Ui.Box("", "到", 60.0);

	private string _busyId = "";

	private bool _postersRequested;

	public PageManual(MediaFolder folder)
	{
		PageManual pageManual = this;
		_folder = folder;
		_mode = Ui.Combo((!folder.IsMovie) ? new string[4] { "全都存", "只存这几集", "从第几集起", "某个区间" } : new string[4] { "全都存", "只存这几部", "从第几部起", "某个区间" }, "全都存", 130.0);
		_modeText.Visibility = Visibility.Collapsed;
		_mode.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			pageManual._modeText.Visibility = ((pageManual._mode.SelectedIndex == 0) ? Visibility.Collapsed : Visibility.Visible);
			TextBox modeText = pageManual._modeText;
			modeText.Tag = pageManual._mode.SelectedIndex switch
			{
				1 => (object)(folder.IsMovie ? "例如 2 3 7" : "例如 1 2 5 6 8 11"), 
				2 => folder.IsMovie ? "例如 2" : "例如 5", 
				3 => folder.IsMovie ? "例如 2-5" : "例如 2-9", 
				_ => "", 
			};
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel2.Children.Add(new IconGlyph
		{
			Kind = (folder.IsMovie ? "movie" : "tv"),
			Size = 20.0,
			Color = (folder.IsMovie ? Ui.AppBrush("WarnBrush") : Ui.AppBrush("AccentBrush")),
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		});
		stackPanel2.Children.Add(Ui.Title(folder.IsMovie ? "手动电影链接" : "手动剧集链接"));
		stackPanel.Children.Add(stackPanel2);
		TextBlock textBlock = Ui.Caption("转存到网盘「" + folder.RawValue + "/作品名」；分享里的原文件夹名会被忽略。转存后按作品名运行 Infuse 改名规则。");
		textBlock.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Margin = new Thickness(0.0, 14.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(Ui.FormRow("作品名", _title, 64.0));
		_url.LostFocus += (object _, RoutedEventArgs _) =>
		{
			pageManual.NormalizeUrlBox();
		};
		_url.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				pageManual.NormalizeUrlBox();
				e.Handled = true;
			}
		};
		stackPanel3.Children.Add(Ui.FormRow("分享链接", _url, 64.0, "从夸克 App 复制整段分享文字直接粘进来即可（带 #/list/share 或「提取码」也能识别）。"));
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel4.Children.Add(_mode);
		_modeText.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		stackPanel4.Children.Add(_modeText);
		stackPanel3.Children.Add(Ui.FormRow("保存", stackPanel4, 64.0, folder.IsMovie ? "例如 只存这几部：2 3 7；从第几部起：2；某个区间：2-5。留空「全都存」。" : "例如 只存这几集：1 2 5 6 8；从第几集起：5；某个区间：2-9。留空「全都存」。"));
		if (folder.IsMovie)
		{
			StackPanel stackPanel5 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel5.Children.Add(_newWatched);
			stackPanel5.Children.Add(Ui.Tiny("第"));
			_newFrom.Margin = new Thickness(4.0, 0.0, 4.0, 0.0);
			stackPanel5.Children.Add(_newFrom);
			stackPanel5.Children.Add(Ui.Tiny("部（多个用逗号隔开，例如 1,2,5）"));
			stackPanel3.Children.Add(Ui.FormRow("已观看", stackPanel5, 64.0, "打勾并填写第几部：这些部已经看过，转存、巡检都不会再保存。"));
		}
		if (!folder.IsMovie)
		{
			StackPanel stackPanel6 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel6.Children.Add(_newWatched);
			stackPanel6.Children.Add(Ui.Tiny("季"));
			_newSeason.Margin = new Thickness(4.0, 0.0, 10.0, 0.0);
			stackPanel6.Children.Add(_newSeason);
			stackPanel6.Children.Add(Ui.Tiny("集"));
			_newFrom.Margin = new Thickness(4.0, 0.0, 6.0, 0.0);
			stackPanel6.Children.Add(_newFrom);
			TextBlock textBlock2 = Ui.Tiny("到");
			textBlock2.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
			stackPanel6.Children.Add(textBlock2);
			stackPanel6.Children.Add(_newTo);
			stackPanel3.Children.Add(Ui.FormRow("已观看", stackPanel6, 64.0, "填了就表示这几季这几集已经看过：转存、追更、定时巡检都不会再保存这一段。"));
		}
		StackPanel stackPanel7 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel7.Children.Add(Ui.Btn("添加并转存", () =>
		{
			pageManual.AddAsync();
		}, "BtnPrimary", "download"));
		stackPanel7.Children.Add(Ui.Btn("只添加（先不转存）", () =>
		{
			pageManual.AddOnlyAsync();
		}, "Btn", "plus"));
		stackPanel3.Children.Add(stackPanel7);
		stackPanel3.Children.Add(Ui.Tiny(folder.IsMovie ? "电影只执行一次转存和改名，不加入每日巡检。" : "添加后会在每日巡检中检查这条分享；发现新集则转存并改名。"));
		Border element = new Border
		{
			Background = Ui.AppBrush("CardAltBrush"),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(14.0),
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0),
			Child = stackPanel3
		};
		stackPanel.Children.Add(element);
		_status.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		stackPanel.Children.Add(_status);
		Button button = Ui.Btn("打开「已保存链接」", () =>
		{
			AppServices.OpenLinks();
		}, "Btn", "link");
		button.Margin = new Thickness(0.0, 14.0, 0.0, 0.0);
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(Ui.Tiny("已保存的链接（可以改保存方式、已观看、单独转存）都在那一页里。"));
		Content = Ui.Page(Ui.Card(stackPanel));
		AppServices.Store.Changed += OnStoreChanged;
		Loaded += (object _, RoutedEventArgs _) =>
		{
			pageManual.Render();
			if (!pageManual._postersRequested)
			{
				pageManual._postersRequested = true;
				Task.Run(async () =>
				{
					try
					{
						await AppServices.Store.BackfillManualPostersAsync();
					}
					catch
					{
					}
				});
			}
		};
		Unloaded += (object _, RoutedEventArgs _) =>
		{
			AppServices.Store.Changed -= pageManual.OnStoreChanged;
		};
	}

	private void OnStoreChanged()
	{
		Dispatcher.BeginInvoke(new Action(Render));
	}

	private void Render()
	{
	}

	private UIElement WatchedPartsRow(ManualShare s)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		CheckBox ck = Ui.Check("已观看", s.WatchedEnabled);
		TextBox parts = Ui.Box(s.WatchedPartsText ?? "", "第几部，例如 1,2,5", 170.0);
		Action apply = () =>
		{
			AppServices.Store.SetManualWatchedParts(s.Id, parts.Text, ck.IsChecked == true);
		};
		ck.Click += (object _, RoutedEventArgs _) =>
		{
			apply();
		};
		parts.LostFocus += (object _, RoutedEventArgs _) =>
		{
			apply();
		};
		parts.PreviewKeyDown += (object _, KeyEventArgs e) =>
		{
			if (e.Key == Key.Return)
			{
				apply();
				e.Handled = true;
			}
		};
		wrapPanel.Children.Add(ck);
		FrameworkElement frameworkElement = ck;
		frameworkElement.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		wrapPanel.Children.Add(parts);
		TextBlock textBlock = Ui.Tiny("打勾后这些部不保存");
		textBlock.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(textBlock);
		return wrapPanel;
	}

	private UIElement SaveModeRow(ManualShare s)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		ComboBox combo = Ui.Combo((!_folder.IsMovie) ? new string[4] { "全都存", "只存这几集", "从第几集起", "某个区间" } : new string[4] { "全都存", "只存这几部", "从第几部起", "某个区间" }, "全都存", 130.0);
		TextBox box = Ui.Box("", "", 190.0);
		int num = (s.SaveMode ?? "all").ToLowerInvariant() switch
		{
			"only" => 1, 
			"from" => 2, 
			"range" => 3, 
			_ => 0, 
		};
		combo.SelectedIndex = num;
		box.Text = s.SaveText ?? "";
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
			TextBox textBox = box;
			textBox.Tag = combo.SelectedIndex switch
			{
				1 => (object)(_folder.IsMovie ? "例如 2 3 7" : "例如 1 2 5 6 8 11"), 
				2 => _folder.IsMovie ? "例如 2" : "例如 5", 
				3 => _folder.IsMovie ? "例如 2-5" : "例如 2-9", 
				_ => "", 
			};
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
		TextBlock textBlock = Ui.Tiny("保存方式");
		textBlock.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(textBlock);
		combo.MinWidth = 120.0;
		combo.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(combo);
		box.MinWidth = 190.0;
		wrapPanel.Children.Add(box);
		return wrapPanel;
	}

	private UIElement WatchedRow(ManualShare s)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		CheckBox ck = Ui.Check("已观看", s.WatchedEnabled);
		TextBox sea = Ui.Box(s.WatchedSeason?.ToString() ?? "", "季", 52.0);
		TextBox from = Ui.Box(s.WatchedFrom?.ToString() ?? "", "从", 64.0);
		TextBox to = Ui.Box(s.WatchedTo?.ToString() ?? "", "到", 64.0);
		sea.MinWidth = 52.0;
		from.MinWidth = 64.0;
		to.MinWidth = 64.0;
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
		TextBlock textBlock = Ui.Tiny(s.WatchedEnabled ? (s.WatchedText + " 不补") : "勾选后这段不补，只补之后的新集");
		textBlock.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(ck);
		FrameworkElement frameworkElement = ck;
		frameworkElement.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		TextBlock textBlock2 = Ui.Tiny("季");
		textBlock2.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		wrapPanel.Children.Add(textBlock2);
		sea.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		wrapPanel.Children.Add(sea);
		TextBlock textBlock3 = Ui.Tiny("集");
		textBlock3.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		wrapPanel.Children.Add(textBlock3);
		from.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(from);
		TextBlock textBlock4 = Ui.Tiny("到");
		textBlock4.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(textBlock4);
		to.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(to);
		wrapPanel.Children.Add(textBlock);
		return wrapPanel;
		static int? Num(string? v)
		{
			int result;
			return int.TryParse((v ?? "").Trim(), out result) ? new int?(result) : ((int?)null);
		}
	}

	private void NormalizeUrlBox()
	{
		string text = (_url.Text ?? "").Trim();
		if (text.Length != 0)
		{
			(string, string)? tuple = QuarkClient.ParseShareUrl(text);
			if (!tuple.HasValue)
			{
				string text2 = ((text.Length <= 60) ? text : (text.Substring(0, 60) + "…"));
				_status.Text = "暂未识别为夸克分享链接：「" + text2 + "」";
				_status.Foreground = Ui.AppBrush("WarnBrush");
			}
			else
			{
				string text3 = (string.IsNullOrEmpty(tuple.Value.Item2) ? "" : ("，提取码 " + tuple.Value.Item2));
				_status.Text = "已识别分享 id：" + tuple.Value.Item1 + text3 + "（原样保留你粘的内容）";
				_status.Foreground = Ui.AppBrush("OkBrush");
			}
		}
	}

	private void Delete(ManualShare s)
	{
		if (Dialog.Confirm(Window.GetWindow(this), "删除链接", "确定删除《" + s.Title + "》的这条链接吗？\n\n已转存到网盘的文件不会被删除。", "删除"))
		{
			AppServices.Store.RemoveManualShare(s.Id);
			AppServices.ToastMessage("已删除");
			Render();
		}
	}

	private Task AddOnlyAsync()
	{
		var (manualShare, text) = AppServices.Store.AddManualShare(_title.Text, _url.Text, _folder);
		if (manualShare == null)
		{
			_status.Text = text ?? "添加失败";
			_status.Foreground = Ui.AppBrush("DangerBrush");
			return Task.CompletedTask;
		}
		ResetForm();
		_status.Text = "已添加：" + manualShare.Title;
		_status.Foreground = Ui.AppBrush("OkBrush");
		Render();
		return Task.CompletedTask;
	}

	private async Task AddAsync()
	{
		EpisodePick pick = ParsePick();
		if (_mode.SelectedIndex != 0 && pick == null)
		{
			_status.Text = "保存方式填得不对，例如 3 7 12 / 200 / 12-20";
			_status.Foreground = Ui.AppBrush("DangerBrush");
			return;
		}
		var (item, err) = AppServices.Store.AddManualShare(_title.Text, _url.Text, _folder);
		if (item == null)
		{
			_status.Text = err ?? "添加失败";
			_status.Foreground = Ui.AppBrush("DangerBrush");
			return;
		}
		if (_folder.IsMovie && _newWatched.IsChecked == true)
		{
			AppServices.Store.SetManualWatchedParts(item.Id, _newFrom.Text, enabled: true);
			item = AppServices.Store.ManualShareById(item.Id) ?? item;
		}
		if (!_folder.IsMovie && _newWatched.IsChecked == true)
		{
			int? sq = (int.TryParse(_newSeason.Text.Trim(), out var q) ? new int?(q) : ((int?)null));
			int? f = (int.TryParse(_newFrom.Text.Trim(), out var a) ? new int?(a) : ((int?)null));
			int? t = (int.TryParse(_newTo.Text.Trim(), out var b) ? new int?(b) : ((int?)null));
			AppServices.Store.SetManualWatched(item.Id, f, t, enabled: true, sq);
			item = AppServices.Store.ManualShareById(item.Id) ?? item;
		}
		ResetForm();
		Render();
		await ImportAsync(item, pick);
	}

	private void ResetForm()
	{
		_title.Text = "";
		_url.Text = "";
		_mode.SelectedIndex = 0;
		_modeText.Text = "";
		_modeText.Visibility = Visibility.Collapsed;
		_modeText.BorderBrush = Ui.AppBrush("BorderBrush0");
		_newWatched.IsChecked = false;
		_newSeason.Text = "";
		_newFrom.Text = "";
		_newTo.Text = "";
	}

	private EpisodePick? ParsePick()
	{
		if (_mode.SelectedIndex == 0)
		{
			return EpisodePick.Parse(EpisodePick.Mode.All, "");
		}
		return EpisodePick.Parse(_mode.SelectedIndex switch
		{
			1 => EpisodePick.Mode.Only, 
			2 => EpisodePick.Mode.From, 
			_ => EpisodePick.Mode.Range, 
		}, _modeText.Text);
	}

	private async Task ImportAsync(ManualShare share, EpisodePick? pick = null)
	{
		if (!AppServices.Store.IsQuarkConnected)
		{
			Dialog.Warn(Window.GetWindow(this), "还没连接夸克", "先在「资源中心设置 → 夸克网盘」里扫码或粘贴 Cookie 登录。");
			return;
		}
		_busyId = share.Id;
		SetStatus("正在检查分享内容并准备转存…", ok: false);
		try
		{
			Progress<string> progress = new Progress<string>((string x) =>
			{
				SetStatus(x, ok: false);
			});
			TransferOutcome outcome = await Task.Run(() => AppServices.Transfer.ImportManualAsync(share, pick, progress)).ConfigureAwait(continueOnCapturedContext: true);
			if (outcome.Ok)
			{
				AppServices.Store.UpdateManualShare(share.Id, DateTime.Now, outcome.Renamed ? "" : "转存成功，但改名待补");
				SetStatus(outcome.Message + (outcome.Renamed ? "；已按剧集/电影规则改名" : "；改名没完成（看日志，或到「Infuse 改名」里手动跑一次）"), ok: true);
				try
				{
					string title = (outcome.Renamed ? ("《" + share.Title + "》已转存并改名") : ("《" + share.Title + "》已转存（改名待补）"));
					string body = outcome.Message + "\n目录：" + _folder.RawValue + "/" + outcome.OrganizedAs;
					if (!outcome.Renamed)
					{
						body += "\n改名没完成：到「Infuse 改名」里对这一部手动跑一次，或看日志里的原因。";
					}
					await BarkService.SendAsync(title, body, "手动保存");
				}
				catch (Exception ex)
				{
					Log.Warn("手动保存推送失败：" + ex.Message);
				}
			}
			else
			{
				AppServices.Store.UpdateManualShare(share.Id, null, outcome.Message);
				SetStatus(outcome.Message, ok: false);
			}
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			SetStatus(ex3.Message, ok: false);
			AppServices.Store.UpdateManualShare(share.Id, null, ex3.Message);
		}
		finally
		{
			_busyId = "";
			Render();
		}
	}

	private async Task CheckAsync(ManualShare share)
	{
		if (!AppServices.Store.IsQuarkConnected)
		{
			Dialog.Warn(Window.GetWindow(this), "还没连接夸克", "先在设置里登录夸克。");
			return;
		}
		_busyId = share.Id;
		Render();
		SetStatus("正在检查这条剧集分享有没有新集…", ok: false);
		try
		{
			TransferOutcome outcome = await Task.Run(() => AppServices.Watch.CheckManualSeriesAsync(share)).ConfigureAwait(continueOnCapturedContext: true);
			if (outcome.Ok)
			{
				AppServices.Store.UpdateManualShare(share.Id, DateTime.Now, "");
				SetStatus(outcome.Message, ok: true);
			}
			else
			{
				bool noNew = outcome.Message.Contains("没有新集") || outcome.Message.Contains("已是最新");
				AppServices.Store.UpdateManualShare(share.Id, null, noNew ? "" : outcome.Message);
				SetStatus(outcome.Message, noNew);
			}
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			SetStatus(ex2.Message, ok: false);
			AppServices.Store.UpdateManualShare(share.Id, null, ex2.Message);
		}
		finally
		{
			_busyId = "";
			Render();
		}
	}

	private void SetStatus(string text, bool ok)
	{
		_status.Text = text ?? "";
		_status.TextWrapping = TextWrapping.Wrap;
		TextBlock status = _status;
		Brush foreground;
		if (ok)
		{
			foreground = Ui.AppBrush("OkBrush");
		}
		else
		{
			foreground = ((text != null && text.Contains("失败")) ? Ui.AppBrush("DangerBrush") : Ui.AppBrush("TextSecondary"));
		}
		status.Foreground = foreground;
	}
}
