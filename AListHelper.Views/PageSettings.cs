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

public sealed class PageSettings : UserControl
{
	private readonly StackPanel _host = new StackPanel
	{
		Orientation = Orientation.Vertical
	};

	private readonly Dictionary<string, Func<UIElement>> _sections = new Dictionary<string, Func<UIElement>>();

	private readonly Dictionary<string, RadioButton> _pills = new Dictionary<string, RadioButton>();

	private readonly StackPanel _pillRow = new StackPanel
	{
		Orientation = Orientation.Horizontal
	};

	private string _current = "";

	private CancellationTokenSource? _qrCts;

	public PageSettings()
	{
		_sections["夸克网盘"] = QuarkSection;
		_sections["追更巡检"] = PatrolSection;
		_sections["TMDB 元数据"] = TmdbSection;
		_sections["AI 判定"] = JudgeSection;
		_sections["推送 Bark"] = BarkSection;
		_sections["资源站"] = SitesSection;
		_sections["定时改名"] = TimedRenameSection;
		_sections["压缩包"] = ArchiveSection;
		_sections["保存目录"] = FolderSection;
		_sections["局域网访问"] = LanSection;
		string groupName = "settings-tabs-" + Guid.NewGuid().ToString("N").Substring(0, 8);
		foreach (string key in _sections.Keys)
		{
			RadioButton rb = new RadioButton
			{
				Style = Ui.St("Pill"),
				Content = key,
				GroupName = groupName,
				Tag = key
			};
			rb.Checked += (object _, RoutedEventArgs _) =>
			{
				SafeShow(key);
			};
			rb.PreviewMouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				if (rb.IsChecked != true)
				{
					rb.IsChecked = true;
				}
				SafeShow(key);
			};
			_pills[key] = rb;
			_pillRow.Children.Add(rb);
		}
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel.Children.Add(Ui.Title("设置"));
		TextBlock textBlock = Ui.Caption("夸克登录、追更时间点、TMDB 海报、AI 判定、Bark 推送、资源站都在这里");
		textBlock.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		ScrollViewer element = new ScrollViewer
		{
			Content = _pillRow,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
			VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Margin = new Thickness(0.0, 12.0, 0.0, 4.0)
		};
		stackPanel.Children.Add(element);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel2.Children.Add(stackPanel);
		stackPanel2.Children.Add(_host);
		Content = Ui.Page(stackPanel2);
		_pills["夸克网盘"].IsChecked = true;
	}

	public void Show(string key)
	{
		if (_sections.ContainsKey(key))
		{
			_current = key;
			if (_pills.TryGetValue(key, out RadioButton value) && value.IsChecked != true)
			{
				value.IsChecked = true;
			}
			_host.Children.Clear();
			_host.Children.Add(_sections[key]());
		}
	}

	private void SafeShow(string key)
	{
		foreach (KeyValuePair<string, RadioButton> pill in _pills)
		{
			bool flag = pill.Key == key;
			if (pill.Value.IsChecked != flag)
			{
				pill.Value.IsChecked = flag;
			}
		}
		try
		{
			Show(key);
		}
		catch (Exception ex)
		{
			Log.Error("设置分组「" + key + "」打开失败：" + ex);
			_current = key;
			_host.Children.Clear();
			_host.Children.Add(Ui.InfoBox("这个分组打不开：" + ex.Message + "\n\n其它设置分组还能正常用；把日志里这段发给我就能定位。", "error"));
		}
	}

	private UIElement QuarkSection()
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		TextBlock status = Ui.Caption("");
		Image qrImage = new Image
		{
			Width = 240.0,
			Height = 240.0,
			Stretch = Stretch.Uniform
		};
		qrImage.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.NearestNeighbor);
		Border qrBorder = new Border
		{
			Width = 264.0,
			Height = 264.0,
			Background = Brushes.White,
			BorderBrush = Ui.AppBrush("BorderBrush0"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(8.0),
			Child = qrImage,
			Visibility = Visibility.Collapsed,
			VerticalAlignment = VerticalAlignment.Top
		};
		TextBlock phase = Ui.Caption("点左侧「生成二维码」");
		StackPanel conn = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		Button startBtn = Ui.Btn("生成二维码", () =>
		{
		}, "BtnPrimary", "qr");
		Button button = Ui.Btn("扫码不行？手动粘贴 Cookie", () =>
		{
		});
		StackPanel manual = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Visibility = Visibility.Collapsed
		};
		manual.Children.Add(Ui.Tiny("浏览器登录 pan.quark.cn → F12 → Network → 任一请求 → 复制 Cookie 整段"));
		TextBox cookieBox = Ui.Multiline("", 90.0, "把 cookie 整段粘进来（包含 __puus= 那一段）");
		cookieBox.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		manual.Children.Add(cookieBox);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(Ui.Btn("保存 Cookie", () =>
		{
			string text = cookieBox.Text.Trim();
			if (text.Length < 10)
			{
				status.Text = "Cookie 太短了，复制整段试试";
				status.Foreground = Ui.AppBrush("DangerBrush");
			}
			else
			{
				AppServices.Store.SetQuark(text, QuarkClient.AccountUid(text));
				status.Text = "已保存 Cookie，现在可以转存了";
				status.Foreground = Ui.AppBrush("OkBrush");
				RefreshQuark();
			}
		}, "BtnPrimary", "check"));
		stackPanel2.Children.Add(Ui.Btn("浏览器打开 pan.quark.cn", () =>
		{
			AppServices.OpenUrl("https://pan.quark.cn");
		}, "Btn", "globe"));
		manual.Children.Add(stackPanel2);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			manual.Visibility = ((manual.Visibility == Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
		};
		startBtn.Click += (object _, RoutedEventArgs _) =>
		{
			StartQrAsync(qrImage, qrBorder, phase, startBtn);
		};
		RefreshQuark();
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		stackPanel3.Children.Add(conn);
		stackPanel3.Children.Add(new Border
		{
			Height = 10.0
		});
		WrapPanel wrapPanel = new WrapPanel();
		wrapPanel.Children.Add(startBtn);
		Button button2 = Ui.Btn("断开连接", () =>
		{
			if (Dialog.Confirm(Window.GetWindow(this), "断开夸克", "断开后转存和追更巡检都会停。确定吗？"))
			{
				AppServices.Store.ClearQuark();
				status.Text = "已断开";
				status.Foreground = Ui.AppBrush("TextSecondary");
				RefreshQuark();
			}
		}, "BtnDanger");
		button2.Margin = new Thickness(6.0, 0.0, 6.0, 0.0);
		wrapPanel.Children.Add(button2);
		wrapPanel.Children.Add(button);
		stackPanel3.Children.Add(wrapPanel);
		stackPanel3.Children.Add(phase);
		stackPanel3.Children.Add(status);
		status.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
		stackPanel3.Children.Add(manual);
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(stackPanel3);
		qrBorder.Margin = new Thickness(20.0, 0.0, 0.0, 0.0);
		Grid.SetColumn(qrBorder, 1);
		grid.Children.Add(qrBorder);
		return Ui.CardStack(12.0, Ui.SectionHead("qr", "夸克网盘", "扫码登录（推荐）或手动粘贴 Cookie"), grid);
		void RefreshQuark()
		{
			conn.Children.Clear();
			bool isQuarkConnected = AppServices.Store.IsQuarkConnected;
			conn.Children.Add(Ui.HStack(8.0, new Border
			{
				Background = (isQuarkConnected ? Ui.AppBrush("OkBrush") : Ui.AppBrush("WarnBrush")),
				CornerRadius = new CornerRadius(9.0),
				Padding = new Thickness(8.0, 2.0, 8.0, 2.0),
				Child = new TextBlock
				{
					Text = (isQuarkConnected ? "已连接" : "未连接"),
					Foreground = Brushes.White,
					FontSize = 11.0,
					VerticalAlignment = VerticalAlignment.Center
				}
			}, Ui.Caption(isQuarkConnected ? ("账号 " + MaskUid(AppServices.Store.QuarkUid)) : "用手机夸克 App 扫码登录，登录后会自动保存 Cookie 用于转存")));
			TextBlock textBlock = Ui.Caption(isQuarkConnected ? "Cookie 已保存，转存时会自动使用。如果提示登录失效，重新扫码即可。" : "转存、追更巡检、手动链接都依赖夸克登录。");
			textBlock.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
			conn.Children.Add(textBlock);
		}
	}

	private static QrState ToQrState(QuarkQrStatus s)
	{
		return s switch
		{
			QuarkQrStatus.Confirmed => QrState.Confirmed, 
			QuarkQrStatus.Expired => QrState.Expired, 
			_ => QrState.Waiting, 
		};
	}

	private static string MaskUid(string uid)
	{
		string result;
		if (string.IsNullOrEmpty(uid))
		{
			result = "（未知）";
		}
		else
		{
			result = ((uid.Length <= 10) ? uid : (uid.Substring(0, 10) + "…"));
		}
		return result;
	}

	private async Task StartQrAsync(Image img, Border box, TextBlock phase, Button start)
	{
		_qrCts?.Cancel();
		_qrCts = new CancellationTokenSource();
		CancellationToken cts = _qrCts.Token;
		start.IsEnabled = false;
		phase.Text = "正在获取登录二维码…";
		try
		{
			QrLoginSession session = await QuarkQrLogin.StartAsync(cts).ConfigureAwait(continueOnCapturedContext: true);
			img.Source = AppServices.QuarkQr.RenderQr(session.QrContent, 180);
			box.Visibility = Visibility.Visible;
			phase.Text = "请用夸克 App 扫码，扫码后在手机上点确认";
			for (int i = 0; i < 90; i++)
			{
				await Task.Delay(1000, cts);
				(QuarkQrStatus Status, string Ticket) tuple = await session.PollAsync(cts).ConfigureAwait(continueOnCapturedContext: true);
				QuarkQrStatus status = tuple.Status;
				string ticket = tuple.Ticket;
				QrPollInfo st = new QrPollInfo
				{
					State = ToQrState(status),
					Ticket = ticket
				};
				if (st.State != QrState.Waiting)
				{
					if (st.State == QrState.Expired)
					{
						phase.Text = "二维码已过期，点「重新生成」";
						break;
					}
					if (st.State == QrState.Confirmed)
					{
						phase.Text = "已确认，正在获取登录凭证…";
						var (cookie, uid) = await QuarkQrLogin.ExchangeCookieAsync(st.Ticket ?? "", cts).ConfigureAwait(continueOnCapturedContext: true);
						AppServices.Store.SetQuark(cookie, uid);
						phase.Text = "登录成功";
						box.Visibility = Visibility.Collapsed;
						Show(_current);
						return;
					}
				}
			}
			if (!cts.IsCancellationRequested && phase.Text.StartsWith("请用"))
			{
				phase.Text = "超时了，点「重新生成」再试";
			}
		}
		catch (OperationCanceledException)
		{
			phase.Text = "已取消";
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			phase.Text = "二维码获取失败：" + ex3.Message;
			Log.Warn("夸克扫码失败：" + ex3.Message);
		}
		finally
		{
			start.IsEnabled = true;
		}
	}

	private UIElement PatrolSection()
	{
		AppSettings settings = AppServices.Settings;
		CheckBox patrolOn = Ui.Check("启用定时巡检", settings.PatrolEnabled);
		CheckBox manualOnly = Ui.Check("只查手动链接", settings.PatrolManualOnly);
		CheckBox renameOn = Ui.Check("保存完紧接着改名（所有来源）", settings.RenameTogetherWithPatrol);
		CheckBox runOnStartup = Ui.Check("启动软件时补跑一次巡检", settings.PatrolRunOnStartup);
		WrapPanel times = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		TextBlock next = Ui.Caption("");
		TextBlock state = Ui.Caption("");
		Refresh();
		patrolOn.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.PatrolEnabled = patrolOn.IsChecked == true;
			AppServices.Settings.Save();
			AppServices.Watch.Restart();
			Refresh();
		};
		TextBlock manualOnlyHint = Ui.Tiny("");
		TextBlock renameHint = Ui.Tiny("");
		manualOnly.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.PatrolManualOnly = manualOnly.IsChecked == true;
			AppServices.Settings.Save();
			RefreshHints();
		};
		renameOn.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.RenameTogetherWithPatrol = renameOn.IsChecked == true;
			AppServices.Settings.Save();
			RefreshHints();
		};
		RefreshHints();
		runOnStartup.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.PatrolRunOnStartup = runOnStartup.IsChecked == true;
			AppServices.Settings.Save();
		};
		TimePicker input = new TimePicker(TimeSpan.FromHours(10.5));
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		Button child = Ui.Btn("加这个时间点", () =>
		{
			TimeSpan value = input.Value;
			string text = $"{value.Hours:00}:{value.Minutes:00}";
			List<string> list = (AppServices.Settings.PatrolTimes ?? Array.Empty<string>()).ToList();
			if (!list.Contains(text))
			{
				list.Add(text);
			}
			AppServices.Settings.PatrolTimes = list.ToArray();
			AppServices.Settings.Save();
			AppServices.Watch.Restart();
			state.Text = "已添加 " + text;
			state.Foreground = Ui.AppBrush("OkBrush");
			Refresh();
		}, "BtnPrimary", "plus");
		input.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
		wrapPanel.Children.Add(input);
		Border element = new Border
		{
			Child = child,
			Margin = new Thickness(6.0, 0.0, 6.0, 0.0)
		};
		wrapPanel.Children.Add(element);
		wrapPanel.Children.Add(Ui.Btn("恢复默认（10:00 / 20:00）", () =>
		{
			AppServices.Settings.PatrolTimes = new string[2] { "10:00", "20:00" };
			AppServices.Settings.Save();
			AppServices.Watch.Restart();
			Refresh();
		}));
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		Button element2 = Ui.Btn("立即巡检", () =>
		{
			RunNowAsync(state);
		}, "Btn", "refresh");
		wrapPanel2.Children.Add(element2);
		next.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		wrapPanel2.Children.Add(next);
		return Ui.CardStack(10.0, Ui.SectionHead("clock", "追更巡检", "到点自动把「剧集链接 / 电影链接」里保存的分享查一遍：有新集就转存到夸克 → 紧接着改成 Infuse 认的名字 → 推一条 Bark。"), patrolOn, manualOnly, manualOnlyHint, renameOn, renameHint, runOnStartup, times, wrapPanel, state, wrapPanel2);
		void Refresh()
		{
			times.Children.Clear();
			List<string> list = (AppServices.Settings.PatrolTimes ?? Array.Empty<string>()).OrderBy((string x) => x).ToList();
			if (list.Count == 0)
			{
				times.Children.Add(Ui.Tiny("还没有时间点：先在下面加一个，不然开了开关也不会巡检"));
			}
			foreach (string t in list)
			{
				Border border = new Border
				{
					Background = Ui.AppBrush("CardAltBrush"),
					CornerRadius = new CornerRadius(12.0),
					Padding = new Thickness(10.0, 3.0, 3.0, 3.0),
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
					Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
				});
				Button button = Ui.Btn("×", () =>
				{
					AppServices.Settings.PatrolTimes = list.Where((string y) => y != t).ToArray();
					AppServices.Settings.Save();
					AppServices.Watch.Restart();
					Refresh();
				}, "BtnLink");
				button.MinHeight = 20.0;
				button.Padding = new Thickness(4.0, 0.0, 4.0, 0.0);
				stackPanel.Children.Add(button);
				border.Child = stackPanel;
				times.Children.Add(border);
			}
			AppSettings settings2 = AppServices.Settings;
			TextBlock textBlock = next;
			string text;
			if (settings2.PatrolEnabled)
			{
				text = ((list.Count == 0) ? "没有时间点，不会巡检" : AppServices.Watch.NextRunText);
			}
			else
			{
				text = "定时巡检已关闭";
			}
			textBlock.Text = text;
			next.Foreground = ((settings2.PatrolEnabled && list.Count > 0) ? Ui.AppBrush("TextTertiary") : Ui.AppBrush("WarnBrush"));
		}
		void RefreshHints()
		{
			manualOnlyHint.Text = ((manualOnly.IsChecked == true) ? "开着：巡检只检查你在「剧集链接 / 电影链接」里保存的那条分享，不在资源站搜刮；链接里没有就是没有。" : "关着：巡检会去资源站搜最新分享，也会查你的手动链接。");
			renameHint.Text = ((renameOn.IsChecked == true) ? "开着：不管是搜索页、推荐页、手动链接，还是巡检发现新集，文件存进 剧集/电影 之后立刻按 Infuse 规则改名。" : "关着：所有保存都只存不改名，全部交给「Infuse 改名」里你自己设的定时任务去改。");
		}
	}

	private async Task RunNowAsync(TextBlock state)
	{
		if (!AppServices.Store.IsQuarkConnected)
		{
			state.Text = "还没连接夸克，先在「夸克网盘」里登录";
			state.Foreground = Ui.AppBrush("DangerBrush");
			return;
		}
		state.Text = "巡检中…";
		state.Foreground = Ui.AppBrush("TextSecondary");
		try
		{
			Progress<string> progress = new Progress<string>((string x) =>
			{
				state.Text = x;
			});
			PatrolResult r = await AppServices.Watch.RunPatrolAsync(progress, CancellationToken.None);
			state.Text = r.Summary;
			state.Foreground = Ui.AppBrush("TextSecondary");
			Dialog.Info(Window.GetWindow(this), "巡检完成", r.Detail);
		}
		catch (Exception ex)
		{
			state.Text = "巡检失败：" + ex.Message;
			state.Foreground = Ui.AppBrush("DangerBrush");
		}
	}

	private UIElement TmdbSection()
	{
		AppSettings settings = AppServices.Settings;
		TextBox keyBox = Ui.Box(settings.TmdbKey, "粘贴 API Key (v3) 或 API Read Access Token (v4)");
		keyBox.FontFamily = ((FontFamily)(Application.Current?.TryFindResource("MonoFont"))) ?? new FontFamily("Consolas");
		keyBox.MinHeight = 32.0;
		keyBox.MinWidth = 360.0;
		CheckBox proxyOn = Ui.Check("使用公共 TMDB 通道（国内网络必须开：API + 海报都走它）", settings.TmdbProxyEnabled);
		TextBlock netState = Ui.Caption("网络：" + TmdbNet.Summary);
		Button button = Ui.Btn("重新检测网络", () =>
		{
			netState.Text = "正在检测 TMDB …";
			AppServices.RecheckTmdbAsync().ContinueWith((Task<string> _) => Dispatcher.Invoke(() => netState.Text = "网络：" + TmdbNet.Summary));
		}, "Btn", "refresh");
		TextBox proxyBox = Ui.Box(string.IsNullOrWhiteSpace(settings.TmdbProxy) ? TmdbService.DefaultProxy : settings.TmdbProxy, "公共通道地址");
		proxyBox.MinWidth = 380.0;
		TextBlock state = Ui.Caption("");
		TextBlock badge = new TextBlock
		{
			Style = Ui.St("Caption"),
			VerticalAlignment = VerticalAlignment.Center
		};
		Badge();
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		wrapPanel.Children.Add(keyBox);
		Button button2 = Ui.Btn("保存", () =>
		{
		}, "BtnPrimary");
		button2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(button2);
		Button button3 = Ui.Btn("测试", () =>
		{
		});
		button3.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(button3);
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			DoSave(test: false);
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			DoSave(test: true);
		};
		proxyOn.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.TmdbProxyEnabled = proxyOn.IsChecked == true;
			AppServices.Settings.TmdbProxyDisabled = proxyOn.IsChecked != true;
			AppServices.Settings.Save();
			AppServices.Tmdb.Invalidate();
		};
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		wrapPanel2.Children.Add(proxyBox);
		Button button4 = Ui.Btn("保存地址", () =>
		{
			AppServices.Settings.TmdbProxy = proxyBox.Text.Trim();
			AppServices.Settings.Save();
			AppServices.Tmdb.Invalidate();
			state.Text = "公共通道地址已保存";
			state.Foreground = Ui.AppBrush("OkBrush");
		});
		button4.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel2.Children.Add(button4);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(Ui.Tiny("怎么拿 Key："));
		string[] array = new string[5] { "1. 用浏览器打开 themoviedb.org，注册并登录（免费）", "2. 右上头像 → 设置（Settings）→ 左侧 API", "3. 点「Create」或「Request an API Key」→ 选 Developer → 用途随便填（个人使用）", "4. 通过后页面上有两个值：API Key (v3 auth) 32 位字母数字；API Read Access Token (v4) 很长的一串 eyJ 开头，两种都支持", "5. 粘到上面的输入框 → 点「保存」→ 点「测试」看到绿色就成功了" };
		foreach (string text in array)
		{
			stackPanel.Children.Add(Ui.Tiny(text));
		}
		return Ui.CardStack(10.0, Ui.SpaceBetween(Ui.SectionHead("star", "TMDB 元数据", "搜索时按海报选剧、剧名目录带年份、首页推荐出图都靠它"), badge), Ui.Paragraph("填一个 TMDB API Key（v3）就能按海报选剧。不填也能用：搜索时海报会从 B 站 · 腾讯 · 爱奇艺 · 优酷 取。"), wrapPanel, state, Ui.Line(), proxyOn, Ui.HStack(10.0, button, netState), Ui.Paragraph("打开后，没填 Key 时海报 / 简介 / 演员 / 集数会走这个地址（默认是开源项目 mediary-scout 作者公开的 TMDB 代理）。请求经过他的服务器、用的是他的 Key，他会做缓存和限流；服务随时可能失效。有自己的 Key 时永远优先用你自己的。", "Caption"), wrapPanel2, stackPanel);
		void Badge()
		{
			bool flag = !string.IsNullOrWhiteSpace(AppServices.Settings.TmdbKey);
			badge.Text = (flag ? "已配置" : "未配置");
			badge.Foreground = (flag ? Ui.AppBrush("OkBrush") : Ui.AppBrush("WarnBrush"));
		}
		async Task DoSave(bool test)
		{
			string k = TmdbService.NormalizeKey(keyBox.Text);
			if (k.Length == 0)
			{
				state.Text = "保存失败：输入是空的";
				state.Foreground = Ui.AppBrush("DangerBrush");
			}
			else
			{
				keyBox.Text = k;
				AppServices.Settings.TmdbKey = k;
				AppServices.Settings.Save();
				AppServices.Tmdb.Invalidate();
				Badge();
				state.Text = (test ? $"已保存（{k.Length} 位），正在验证…" : $"已保存（{k.Length} 位）");
				state.Foreground = Ui.AppBrush("OkBrush");
				if (test)
				{
					await Task.Delay(200);
					string r = await AppServices.Tmdb.VerifyAsync();
					state.Text = r;
					state.Foreground = (r.Contains("失败") ? Ui.AppBrush("DangerBrush") : Ui.AppBrush("OkBrush"));
				}
			}
		}
	}

	private UIElement JudgeSection()
	{
		AppSettings settings = AppServices.Settings;
		CheckBox on = Ui.Check("启用 AI 判定", settings.AiEnabled);
		TextBox baseBox = Ui.Box(settings.AiBaseUrl, "https://aizfz.xyz/v1");
		baseBox.MinWidth = 300.0;
		PasswordBox keyBox = Ui.Password(settings.AiKey);
		keyBox.MinWidth = 240.0;
		ComboBox modelBox = Ui.Combo(Array.Empty<string>(), settings.AiModel, 260.0);
		if (!string.IsNullOrWhiteSpace(settings.AiModel) && !modelBox.Items.Contains(settings.AiModel))
		{
			modelBox.Items.Add(settings.AiModel);
		}
		modelBox.SelectedItem = settings.AiModel;
		TextBlock state = Ui.Caption("");
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel.Children.Add(modelBox);
		Button button = Ui.Btn("刷新模型", () =>
		{
		}, "Btn", "refresh");
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		stackPanel.Children.Add(button);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			RefreshModels();
		};
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		wrapPanel.Children.Add(Ui.Btn("保存", () =>
		{
			string text = (modelBox.SelectedItem as string) ?? "";
			if (text.Length == 0)
			{
				state.Text = "请先输入接口和密钥并从模型列表里选一个";
				state.Foreground = Ui.AppBrush("WarnBrush");
			}
			else
			{
				AppServices.Settings.AiBaseUrl = baseBox.Text.Trim();
				AppServices.Settings.AiKey = keyBox.Password.Trim();
				AppServices.Settings.AiModel = text;
				AppServices.Settings.AiEnabled = on.IsChecked == true;
				AppServices.Settings.Save();
				state.Text = ((on.IsChecked == true) ? ("已保存：" + text) : "已保存（AI 判定未启用）");
				state.Foreground = Ui.AppBrush("OkBrush");
			}
		}, "BtnPrimary", "check"));
		Button button2 = Ui.Btn("测试", () =>
		{
		}, "Btn", "play");
		button2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			TestJudgeAsync(state);
		};
		wrapPanel.Children.Add(button2);
		return Ui.CardStack(10.0, Ui.SectionHead("star", "AI 判定", "转存后把分享里的真实文件清单交给模型，逐条判断「这是本剧的集 / 这是别的作品 / 这是重复版本」"), Ui.Paragraph("合集包里夹带的别的剧、同名不同年的作品、短剧冒充电影，都靠它挡掉。不填也能用，只是退回按文件名规则筛。"), on, Ui.FormRow("接口", baseBox, 56.0), Ui.FormRow("密钥", keyBox, 56.0), Ui.FormRow("模型", stackPanel, 56.0), wrapPanel, state, Ui.Tiny("任何 OpenAI 兼容接口都行：DeepSeek、OpenAI、智谱、通义，或本地 ollama（接口填 http://127.0.0.1:11434/v1，密钥留空）。"));
		async Task RefreshModels()
		{
			string b = baseBox.Text.Trim();
			string k = keyBox.Password.Trim();
			if (b.Length == 0 || k.Length == 0)
			{
				state.Text = "请输入接口地址和密钥后自动获取模型";
				state.Foreground = Ui.AppBrush("WarnBrush");
				return;
			}
			state.Text = "正在读取模型列表…";
			state.Foreground = Ui.AppBrush("TextSecondary");
			try
			{
				List<string> models = await AppServices.Judge.ListModelsAsync(b, k);
				modelBox.Items.Clear();
				foreach (string m in models)
				{
					modelBox.Items.Add(m);
				}
				if (modelBox.Items.Count == 0)
				{
					state.Text = "接口连通，但 /models 没有返回模型列表；请确认服务支持 OpenAI 兼容的 GET /v1/models。";
					state.Foreground = Ui.AppBrush("WarnBrush");
				}
				else
				{
					string prev = modelBox.SelectedItem as string;
					if (prev != null && modelBox.Items.Contains(prev))
					{
						modelBox.SelectedItem = prev;
					}
					else
					{
						modelBox.SelectedItem = modelBox.Items.Cast<string>().FirstOrDefault((string x) => x.Contains("deepseek", StringComparison.OrdinalIgnoreCase)) ?? modelBox.Items[0];
					}
					state.Text = $"✅ 获取到 {modelBox.Items.Count} 个模型，请从列表中选择";
					state.Foreground = Ui.AppBrush("OkBrush");
				}
			}
			catch (Exception ex)
			{
				state.Text = "❌ 获取模型失败：" + ex.Message;
				state.Foreground = Ui.AppBrush("DangerBrush");
			}
		}
	}

	private async Task TestJudgeAsync(TextBlock state)
	{
		state.Text = "正在测试…";
		state.Foreground = Ui.AppBrush("TextSecondary");
		try
		{
			string r = (state.Text = await AppServices.Judge.TestAsync());
			state.Foreground = (r.StartsWith("✅") ? Ui.AppBrush("OkBrush") : Ui.AppBrush("DangerBrush"));
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			state.Text = "❌ 测试失败：" + ex2.Message;
			state.Foreground = Ui.AppBrush("DangerBrush");
		}
	}

	private UIElement BarkSection()
	{
		StackPanel list = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		TextBlock state = Ui.Caption("");
		TextBox newKey = Ui.Box("", "Bark Key 或 完整推送地址（https://api.day.app/xxxx）");
		newKey.MinWidth = 360.0;
		Button button = Ui.Btn("添加 Key", () =>
		{
			string text = BarkService.NormalizeKey(newKey.Text);
			if (text.Length == 0)
			{
				state.Text = "Key 是空的";
				state.Foreground = Ui.AppBrush("DangerBrush");
			}
			else
			{
				List<string> list2 = (AppServices.Settings.BarkKeys ?? Array.Empty<string>()).ToList();
				if (!list2.Contains(text))
				{
					list2.Add(text);
				}
				AppServices.Settings.BarkKeys = list2.ToArray();
				AppServices.Settings.Save();
				newKey.Text = "";
				state.Text = "已添加";
				state.Foreground = Ui.AppBrush("OkBrush");
				Render();
			}
		}, "BtnPrimary", "plus");
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		wrapPanel.Children.Add(newKey);
		Button button2 = Ui.Btn("推送一条试试", () =>
		{
			TestBarkAsync((AppServices.Settings.BarkKeys ?? Array.Empty<string>()).FirstOrDefault() ?? BarkService.NormalizeKey(newKey.Text), state);
		}, "Btn", "send");
		button2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(button2);
		Render();
		return Ui.CardStack(10.0, Ui.SectionHead("send", "推送通知（Bark）", "定时巡检发现新集会推一条，写明哪部剧/电影更新了哪几集、多大、还缺哪些集"), Ui.Paragraph("不填 Key 就只入库不推送。可以加多个 Key，会同时推送。"), list, button, wrapPanel, state, Ui.Tiny("怎么拿 Key：App Store 装 Bark → 打开 App 首页的那串地址（形如 https://api.day.app/你的Key/）→ 复制最后那段，或整段地址直接粘进来。"));
		void Render()
		{
			list.Children.Clear();
			string[] keys = AppServices.Settings.BarkKeys ?? Array.Empty<string>();
			if (keys.Length == 0)
			{
				list.Children.Add(Ui.Tiny("还没有配置推送 Key"));
			}
			foreach (string k in keys.ToList())
			{
				WrapPanel wrapPanel2 = new WrapPanel
				{
					Orientation = Orientation.Horizontal,
					Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
				};
				wrapPanel2.Children.Add(WithM(Ui.Mono(Mask(k)), 0.0, 0.0, 8.0, 0.0, 260.0));
				Button button3 = Ui.Btn("测试", () =>
				{
					TestBarkAsync(k, state);
				}, "BtnLink");
				button3.Margin = new Thickness(0.0, 0.0, 6.0, 0.0);
				wrapPanel2.Children.Add(button3);
				wrapPanel2.Children.Add(Ui.Btn("删除", () =>
				{
					AppServices.Settings.BarkKeys = keys.Where((string x) => x != k).ToArray();
					AppServices.Settings.Save();
					Render();
				}, "BtnLink"));
				list.Children.Add(wrapPanel2);
			}
		}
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

	private static string Mask(string key)
	{
		key = BarkService.NormalizeKey(key);
		if (key.Length <= 8)
		{
			return key;
		}
		string text = key.Substring(0, 4);
		string text2 = key;
		return text + "…" + text2.Substring(text2.Length - 4);
	}

	private async Task TestBarkAsync(string key, TextBlock state)
	{
		if (string.IsNullOrWhiteSpace(key))
		{
			state.Text = "先添加一个 Bark Key";
			state.Foreground = Ui.AppBrush("WarnBrush");
			return;
		}
		state.Text = "正在推送…";
		state.Foreground = Ui.AppBrush("TextSecondary");
		try
		{
			string r = (state.Text = await BarkService.SendRawAsync(key, "AListHelper 测试推送", "看到这条说明 Bark 配置成功 \ud83c\udf89", "AListHelper"));
			state.Foreground = ((r.Contains("成功") || r.Contains("✅")) ? Ui.AppBrush("OkBrush") : Ui.AppBrush("DangerBrush"));
		}
		catch (Exception ex)
		{
			state.Text = "推送失败：" + ex.Message;
			state.Foreground = Ui.AppBrush("DangerBrush");
		}
	}

	private UIElement SitesSection()
	{
		StackPanel sites = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		TextBlock state = Ui.Caption("");
		TextBox name = Ui.Box("", "站点名称，例如 我的盘搜", 200.0);
		TextBox tpl2 = Ui.Box("", "接口模板，用 {kw} 占位：https://example.com/api/search?q={kw}", 380.0);
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		wrapPanel.Children.Add(name);
		tpl2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(tpl2);
		Button button = Ui.Btn("添加资源站", () =>
		{
			string text = name.Text.Trim();
			string text2 = tpl2.Text.Trim();
			if (text.Length == 0 || text2.Length == 0)
			{
				state.Text = "站点名称和接口模板都要填";
				state.Foreground = Ui.AppBrush("DangerBrush");
			}
			else if (!text2.Contains("{kw}"))
			{
				state.Text = "接口模板里要用 {kw} 占位关键词";
				state.Foreground = Ui.AppBrush("DangerBrush");
			}
			else
			{
				SearchSites.AddSite(text, text2);
				name.Text = "";
				tpl2.Text = "";
				state.Text = "已添加：" + text;
				state.Foreground = Ui.AppBrush("OkBrush");
				Render();
			}
		}, "BtnPrimary", "plus");
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(button);
		Render();
		return Ui.CardStack(10.0, Ui.SectionHead("globe", "资源站", "搜索和自动追剧会并发查下面所有启用的站点，只收夸克链接，结果按链接去重。全部可增可删。"), sites, Ui.Line(), Ui.Strong("添加资源站"), wrapPanel, state, Ui.Tiny("接口返回支持两种格式：{\"data\":{\"merged_by_type\":{网盘:[{url,password,note,datetime}]}}}，或 data 直接是数组（每项含 url/title）。没有写网盘类型时会从链接域名自动判断。"));
		void Render()
		{
			sites.Children.Clear();
			foreach (SiteRow site in SearchSites.Sites.ToList())
			{
				Grid grid = new Grid
				{
					Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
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
				CheckBox ck = Ui.Check("", site.Enabled);
				ck.ToolTip = "启用 / 停用这个资源站";
				ck.VerticalAlignment = VerticalAlignment.Top;
				ck.Margin = new Thickness(0.0, 2.0, 10.0, 0.0);
				ck.Click += (object _, RoutedEventArgs _) =>
				{
					site.Enabled = ck.IsChecked == true;
					SearchSites.SaveSites();
				};
				grid.Children.Add(ck);
				StackPanel stackPanel = new StackPanel
				{
					Orientation = Orientation.Vertical
				};
				WrapPanel wrapPanel2 = new WrapPanel
				{
					Orientation = Orientation.Horizontal
				};
				wrapPanel2.Children.Add(WithM(Ui.OneLineStrong(site.Name), 0.0, 0.0, 8.0, 0.0, 240.0));
				wrapPanel2.Children.Add(Ui.Badge(site.IsBuiltin ? "内置" : "自定义"));
				if (!string.IsNullOrEmpty(site.TelegramChannel))
				{
					wrapPanel2.Children.Add(WithM(Ui.Badge("Telegram", Ui.AppBrush("AccentBrush"), Ui.AppBrush("AccentSoft")), 6.0, 0.0, 0.0, 0.0, 0.0));
				}
				stackPanel.Children.Add(wrapPanel2);
				TextBlock textBlock = Ui.Mono(string.IsNullOrEmpty(site.Template) ? site.Url : site.Template);
				textBlock.TextTrimming = TextTrimming.CharacterEllipsis;
				textBlock.TextWrapping = TextWrapping.NoWrap;
				textBlock.ToolTip = textBlock.Text;
				stackPanel.Children.Add(textBlock);
				Grid.SetColumn(stackPanel, 1);
				grid.Children.Add(stackPanel);
				if (!site.IsBuiltin)
				{
					Button element = Ui.Btn("删除", () =>
					{
						SearchSites.SaveSites();
						Render();
					}, "BtnLink");
					Grid.SetColumn(element, 2);
					grid.Children.Add(element);
				}
				sites.Children.Add(grid);
			}
		}
	}

	private UIElement TimedRenameSection()
	{
		AppSettings s = AppServices.Settings;
		StackPanel list = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		TextBlock state = Ui.Caption("");
		Render();
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		Button element = Ui.Btn("＋ 添加根目录", () =>
		{
			FolderPickerDialog.TimedPick timedPick = FolderPickerDialog.PickTimed(Window.GetWindow(this), "添加定时改名根目录（右键文件夹选模式）", "/");
			if (timedPick != null)
			{
				AddJob(timedPick.Root, timedPick.MovieMode, timedPick.Time);
			}
		}, "BtnPrimary", "plus");
		wrapPanel.Children.Add(element);
		Button button = Ui.Btn("在网盘里选择目录", () =>
		{
			FolderPickerDialog.TimedPick timedPick = FolderPickerDialog.PickTimed(Window.GetWindow(this), "添加定时改名根目录（右键文件夹选模式）", "/");
			if (timedPick != null)
			{
				AddJob(timedPick.Root, timedPick.MovieMode, timedPick.Time);
			}
		}, "Btn", "folder");
		button.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		wrapPanel.Children.Add(button);
		return Ui.CardStack(10.0, Ui.SectionHead("clock", "定时改名", "根目录下一层文件夹就是剧名 / 片名；剧集模式 → 剧名 s01e01；电影模式 → 片名 + 年份。每个目录可以有多个时间点，各自一天跑一次。"), list, wrapPanel, state, Ui.Tiny("用法：点「＋ 添加根目录」→ 在网盘里进到放剧集/电影的文件夹 → 右键它选「剧集模式」或「电影模式」→ 选时间。想一天跑多次，就在那个目录的胶囊行点「＋ 加时间点」。"));
		void AddJob(string root, bool movie, string time)
		{
			List<TimedRenameJob> list2 = s.EffectiveRenameJobs();
			TimedRenameJob timedRenameJob = list2.FirstOrDefault((TimedRenameJob x) => x.Root == root && x.Time == time);
			if (timedRenameJob != null)
			{
				timedRenameJob.MovieMode = movie;
			}
			else
			{
				list2.Add(new TimedRenameJob
				{
					Root = root,
					MovieMode = movie,
					Time = time
				});
			}
			s.SaveRenameJobs(list2);
			AppServices.Watch.Restart();
			state.Text = $"已添加：{root}（{(movie ? "电影" : "剧集")}模式，每天 {time}）";
			state.Foreground = Ui.AppBrush("OkBrush");
			Render();
		}
		void Render()
		{
			list.Children.Clear();
			List<TimedRenameJob> list2 = (from j in s.EffectiveRenameJobs()
				where !string.IsNullOrWhiteSpace(j.Root)
				select j).ToList();
			if (list2.Count == 0)
			{
				list.Children.Add(Ui.Tiny("还没有定时改名：点下面「＋ 添加根目录」，在网盘里右键文件夹选「剧集模式 / 电影模式」并选时间。同一个目录可以加多个时间点。"));
			}
			foreach (IGrouping<string, TimedRenameJob> group in (from j in list2
				group j by j.Root).ToList())
			{
				string root = group.Key;
				TimedRenameJob first = group.First();
				Border border = new Border
				{
					Background = Ui.AppBrush("CardAltBrush"),
					CornerRadius = new CornerRadius(8.0),
					Padding = new Thickness(12.0, 9.0, 12.0, 9.0),
					Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
				};
				StackPanel stackPanel = new StackPanel
				{
					Orientation = Orientation.Vertical
				};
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
					}
				};
				StackPanel stackPanel2 = new StackPanel
				{
					Orientation = Orientation.Vertical
				};
				stackPanel2.Children.Add(Ui.OneLineStrong(root));
				string text = (from kv in s.RenameDoneMap ?? new Dictionary<string, string>()
					where kv.Key == root || kv.Key.StartsWith(root + "|", StringComparison.Ordinal)
					select kv.Value into v
					orderby v descending
					select v).FirstOrDefault();
				stackPanel2.Children.Add(Ui.Tiny(((text == null) ? "还没跑过" : ("上次改名：" + text)) + $" · {(first.MovieMode ? "电影模式（片名 + 年份）" : "剧集模式（剧名 s01e01）")} · {group.Count()} 个时间点"));
				grid.Children.Add(stackPanel2);
				WrapPanel wrapPanel2 = new WrapPanel
				{
					Orientation = Orientation.Horizontal,
					VerticalAlignment = VerticalAlignment.Center
				};
				Button button2 = Ui.Btn(first.MovieMode ? "电影模式" : "剧集模式", () =>
				{
					foreach (TimedRenameJob item in from x in s.EffectiveRenameJobs()
						where x.Root == root
						select x)
					{
						item.MovieMode = !first.MovieMode;
					}
					s.SaveRenameJobs(s.EffectiveRenameJobs());
					AppServices.Watch.Restart();
					Render();
				}, "Btn", first.MovieMode ? "movie" : "tv");
				button2.ToolTip = "点一下把整个目录切换成电影 / 剧集模式";
				wrapPanel2.Children.Add(button2);
				Button button3 = Ui.Btn("立即跑一次", () =>
				{
					RunTimedAsync(root, first.MovieMode, state);
				}, "Btn", "play");
				button3.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
				wrapPanel2.Children.Add(button3);
				Button button4 = Ui.Btn("移除整个目录", () =>
				{
					s.SaveRenameJobs((from x in s.EffectiveRenameJobs()
						where x.Root != root
						select x).ToList());
					AppServices.Watch.Restart();
					Render();
				}, "BtnLink");
				button4.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
				wrapPanel2.Children.Add(button4);
				Grid.SetColumn(wrapPanel2, 1);
				grid.Children.Add(wrapPanel2);
				stackPanel.Children.Add(grid);
				WrapPanel wrapPanel3 = new WrapPanel
				{
					Orientation = Orientation.Horizontal,
					Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
				};
				foreach (TimedRenameJob item2 in group.OrderBy((TimedRenameJob j) => j.Time).ToList())
				{
					Border border2 = new Border
					{
						Background = Brushes.White,
						BorderBrush = Ui.AppBrush("BorderBrush0"),
						BorderThickness = new Thickness(1.0),
						CornerRadius = new CornerRadius(14.0),
						Padding = new Thickness(8.0, 2.0, 4.0, 2.0),
						Margin = new Thickness(0.0, 0.0, 8.0, 6.0)
					};
					StackPanel stackPanel3 = new StackPanel
					{
						Orientation = Orientation.Horizontal,
						VerticalAlignment = VerticalAlignment.Center
					};
					TimePicker timePicker = new TimePicker(TimeText.TryParse(item2.Time, out var value) ? value : TimeSpan.FromHours(3.5))
					{
						Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
					};
					string jobTime = item2.Time;
					timePicker.ValueChanged += (TimeSpan v) =>
					{
						string text2 = TimeText.Format(v);
						List<TimedRenameJob> list3 = s.EffectiveRenameJobs();
						TimedRenameJob timedRenameJob = list3.FirstOrDefault((TimedRenameJob x) => x.Root == root && x.Time == jobTime);
						if (timedRenameJob != null)
						{
							jobTime = text2;
							timedRenameJob.Time = text2;
							s.SaveRenameJobs(list3);
							AppServices.Watch.Restart();
						}
					};
					stackPanel3.Children.Add(timePicker);
					Button button5 = Ui.Btn("×", () =>
					{
						List<TimedRenameJob> list3 = s.EffectiveRenameJobs();
						TimedRenameJob timedRenameJob = list3.FirstOrDefault((TimedRenameJob x) => x.Root == root && x.Time == jobTime);
						if (timedRenameJob != null)
						{
							list3.Remove(timedRenameJob);
						}
						s.SaveRenameJobs(list3);
						AppServices.Watch.Restart();
						Render();
					}, "BtnLink");
					button5.ToolTip = "只删这个时间点";
					button5.Padding = new Thickness(4.0, 0.0, 4.0, 0.0);
					stackPanel3.Children.Add(button5);
					border2.Child = stackPanel3;
					wrapPanel3.Children.Add(border2);
				}
				Button button6 = Ui.Btn("＋ 加时间点", () =>
				{
					TimeSpan value2 = TimeSpan.FromHours(3.5);
					if (TimeText.TryParse(group.OrderBy((TimedRenameJob j) => j.Time).Last().Time, out var value3))
					{
						value2 = value3.Add(TimeSpan.FromHours(1));
					}
					TimePicker picker = new TimePicker(value2);
					StackPanel stackPanel4 = new StackPanel
					{
						Orientation = Orientation.Vertical
					};
					stackPanel4.Children.Add(Ui.Caption("文件夹：" + root));
					stackPanel4.Children.Add(Ui.Caption("再给这个目录加一个时间点（一天可以跑多次）"));
					picker.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
					stackPanel4.Children.Add(picker);
					if (Dialog.PromptCustom(Window.GetWindow(this), "加时间点", "", stackPanel4, () => picker.Text(), out string result) && TimeText.TryParse(result, out var value4))
					{
						List<TimedRenameJob> list3 = s.EffectiveRenameJobs();
						string timeText = TimeText.Format(value4);
						if (list3.Any((TimedRenameJob x) => x.Root == root && x.Time == timeText))
						{
							state.Text = root + " 已经有 " + timeText + " 这个时间点了";
							state.Foreground = Ui.AppBrush("WarnBrush");
						}
						else
						{
							list3.Add(new TimedRenameJob
							{
								Root = root,
								MovieMode = first.MovieMode,
								Time = timeText
							});
							s.SaveRenameJobs(list3);
							AppServices.Watch.Restart();
							state.Text = "已给 " + root + " 加上时间点 " + timeText;
							state.Foreground = Ui.AppBrush("OkBrush");
							Render();
						}
					}
				}, "BtnLink", "plus");
				button6.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
				wrapPanel3.Children.Add(button6);
				stackPanel.Children.Add(wrapPanel3);
				border.Child = stackPanel;
				list.Children.Add(border);
			}
		}
	}

	private async Task RunTimedAsync(string root, bool movieMode, TextBlock state)
	{
		state.Text = $"正在按{(movieMode ? "电影" : "剧集")}模式改名 {root} …";
		state.Foreground = Ui.AppBrush("TextSecondary");
		try
		{
			PatrolResult r = await AppServices.Rename.RunTimedAsync(root, movieMode, new Progress<string>((string x) =>
			{
				state.Text = x;
			}));
			state.Text = r.Summary + ((r.Detail.Length > 0) ? ("：" + r.Detail.Replace("\n", " / ")) : "");
			state.Foreground = Ui.AppBrush("TextSecondary");
		}
		catch (Exception ex)
		{
			state.Text = "改名失败：" + ex.Message;
			state.Foreground = Ui.AppBrush("DangerBrush");
		}
	}

	private UIElement ArchiveSection()
	{
		AppSettings settings = AppServices.Settings;
		CheckBox ck = Ui.Check("资源中心不存压缩包（zip / rar / 7z 跳过）", settings.SkipArchivesResourceCenter);
		ck.Click += (object _, RoutedEventArgs _) =>
		{
			AppServices.Settings.SkipArchivesResourceCenter = ck.IsChecked == true;
			AppServices.Settings.Save();
		};
		return Ui.CardStack(10.0, Ui.SectionHead("file", "压缩包"), ck, Ui.Tiny("搜剧 / 追踪 / 定时巡检时，分享里的 .zip、.rar、.7z 不转存、也不进目录；已经存进来的压缩包在「整理」时也会被清掉。Infuse 改名工具里的解压开关是另一套，不受影响。"));
	}

	private UIElement FolderSection()
	{
		AppSettings s = AppServices.Settings;
		TextBox tv = Ui.Box(s.TvRootFolder, "剧集", 200.0);
		tv.IsReadOnly = true;
		tv.ToolTip = "点右边「选择…」在网盘里挑文件夹";
		TextBox movie = Ui.Box(s.MovieRootFolder, "电影", 200.0);
		movie.IsReadOnly = true;
		movie.ToolTip = "点右边「选择…」在网盘里挑文件夹";
		WrapPanel wrapPanel = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		tv.Margin = new Thickness(0.0, 0.0, 8.0, 6.0);
		wrapPanel.Children.Add(tv);
		Button button = Ui.Btn("选择…", () =>
		{
			string text = FolderPickerDialog.Pick(Window.GetWindow(this), "选择剧集目录", s.TvRootFolder, allowRoot: false);
			if (text != null)
			{
				s.TvRootFolder = text.Trim('/');
				s.Save();
				tv.Text = s.TvRootFolder;
				AppServices.ToastMessage("剧集目录已设为：" + s.TvRootFolder);
			}
		}, "Btn", "folder");
		button.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
		wrapPanel.Children.Add(button);
		wrapPanel.Children.Add(Ui.Btn("在网盘里看", () =>
		{
			AppServices.OpenFolder(AppServices.AList.DataDir);
		}, "BtnLink", "globe"));
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Orientation = Orientation.Horizontal
		};
		movie.Margin = new Thickness(0.0, 0.0, 8.0, 6.0);
		wrapPanel2.Children.Add(movie);
		Button button2 = Ui.Btn("选择…", () =>
		{
			string text = FolderPickerDialog.Pick(Window.GetWindow(this), "选择电影目录", s.MovieRootFolder, allowRoot: false);
			if (text != null)
			{
				s.MovieRootFolder = text.Trim('/');
				s.Save();
				movie.Text = s.MovieRootFolder;
				AppServices.ToastMessage("电影目录已设为：" + s.MovieRootFolder);
			}
		}, "Btn", "folder");
		button2.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
		wrapPanel2.Children.Add(button2);
		List<UIElement> items = new List<UIElement>
		{
			Ui.Mono("dav/"),
			Ui.Mono("├── " + s.TvRootFolder + "/"),
			Ui.Mono("│   └── 遮天 (2023)/  ← 剧名文件夹，里面直接是视频"),
			Ui.Mono("└── " + s.MovieRootFolder + "/"),
			Ui.Mono("    └── 七宗罪 (1995)/  ← 片名文件夹，里面直接是视频")
		};
		Border border = new Border
		{
			Background = Ui.AppBrush("CardAltBrush"),
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(12.0),
			Child = Stack(items),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		Button button3 = Ui.Btn("在 Infuse 里这样填：WebDAV 地址 " + AppServices.Settings.DavBaseUrl, () =>
		{
			AppServices.OpenWebPage();
		}, "BtnLink", "globe");
		return Ui.CardStack(10.0, Ui.SectionHead("folder", "保存目录", "自动巡检存资源直接放在网盘里这两个文件夹下（动漫并入剧集，改名规则一样）。目录在网盘里选，不用手写。"), Ui.FormRow("剧集目录", wrapPanel, 72.0), Ui.FormRow("电影目录", wrapPanel2, 72.0), border, Ui.Tiny("目录名会自动去掉 {tmdb-xxx} 标记，保留年份。"), Ui.Tiny("定时改名的根目录在「定时改名」里自己在网盘里选，不预设任何目录。"), button3);
	}

	private UIElement LanSection()
	{
		AppSettings s = AppServices.Settings;
		CheckBox keepAwake = Ui.Check("息屏后保持局域网可连（推荐开启）", s.KeepAwakeForLan);
		keepAwake.Click += (object _, RoutedEventArgs _) =>
		{
			s.KeepAwakeForLan = keepAwake.IsChecked == true;
			s.Save();
			KeepAwake.Apply(s.KeepAwakeForLan, s.KeepScreenOnForLan);
			AppServices.ToastMessage(s.KeepAwakeForLan
				? "已开启：系统不睡 + 网络心跳持续唤醒 WiFi 网卡，局域网可继续连接"
				: "已关闭：息屏后 WiFi 网卡可能进入省电，手机/Infuse 可能连不上");
		};
		CheckBox keepScreen = Ui.Check("强力模式：连屏幕也不关闭（息屏仍连不上时开启）", s.KeepScreenOnForLan);
		keepScreen.Click += (object _, RoutedEventArgs _) =>
		{
			s.KeepScreenOnForLan = keepScreen.IsChecked == true;
			s.Save();
			KeepAwake.Apply(s.KeepAwakeForLan, s.KeepScreenOnForLan);
			AppServices.ToastMessage(s.KeepScreenOnForLan
				? "强力模式已开：屏幕将持续点亮，彻底避免息屏断连（更费电）"
				: "强力模式已关：屏幕恢复自动关闭，靠网络心跳保活");
		};
		return Ui.CardStack(12.0,
			Ui.SectionHead("globe", "局域网访问", "让手机 / 电视 / Infuse 在电脑息屏后依然能连到 alist/openlist"),
			keepAwake,
			Ui.Paragraph("开启后：程序运行时阻止系统空闲睡眠，并每 15 秒 ping 一次网关产生网络流量，让 WiFi 网卡保持活跃——这是解决「息屏后连不上」的关键（很多笔记本息屏后系统没睡，但 WiFi 网卡省电导致局域网断连）。", "Caption"),
			keepScreen,
			Ui.Paragraph("如果开了上面的开关、息屏后手机仍然连不上，请再开这个「强力模式」：连屏幕也不让关闭，最彻底。代价是屏幕一直亮、更费电。", "Caption"),
			Ui.Paragraph("关闭第一项后：电脑按 Windows 电源设置正常休眠，休眠期间局域网设备将无法连接（唤醒后恢复）。", "Caption"),
			Ui.Tiny("提示：修改立即生效，不用重启软件。此设置只在本程序运行期间起作用，退出程序后 Windows 恢复自己的电源策略。若两台设备连不上，也可能是路由器开启了 AP 隔离，需在路由器设置里关闭。"));
	}

	private static StackPanel Stack(IEnumerable<UIElement> items)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Vertical
		};
		foreach (UIElement item in items)
		{
			stackPanel.Children.Add(item);
		}
		return stackPanel;
	}
}
