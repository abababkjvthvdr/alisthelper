using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using AListHelper.Views;

namespace AListHelper;

public partial class App : Application
{
	private sealed class Fallback : Window
	{
		public static void Create()
		{
			Fallback w = new Fallback
			{
				Title = "AListHelper",
				Width = 460.0,
				SizeToContent = SizeToContent.Height,
				WindowStartupLocation = WindowStartupLocation.CenterScreen
			};
			StackPanel sp = new StackPanel
			{
				Margin = new Thickness(20.0)
			};
			sp.Children.Add(new TextBlock
			{
				Text = "主界面没能加载，但下面的功能可以正常用：",
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 12.0)
			});
			Add("打开资源中心（搜索 / 推荐 / 设置）", () =>
			{
				AppServices.OpenHub();
			});
			Add("Infuse 改名", () =>
			{
				AppServices.OpenRename();
			});
			Add("打开日志目录", () =>
			{
				AppServices.OpenFolder(Log.Dir);
			});
			Add("重启软件（重新加载主界面）", () =>
			{
				string text = Environment.ProcessPath ?? "";
				if (text.Length > 0)
				{
					Process.Start(new ProcessStartInfo(text)
					{
						UseShellExecute = true
					});
				}
				Application.Current?.Shutdown(0);
			});
			w.Content = sp;
			w.Show();
			void Add(string text, Action a)
			{
				Button button = new Button
				{
					Content = text,
					Height = 34.0,
					Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
					HorizontalContentAlignment = HorizontalAlignment.Center
				};
				button.Click += (object _, RoutedEventArgs _) =>
				{
					try
					{
						a();
					}
					catch (Exception ex)
					{
						MessageBox.Show(w, ex.Message, "出错了");
					}
				};
				sp.Children.Add(button);
			}
		}
	}

	private Mutex? _singleInstance;

	private bool _ownsMutex;

	public static App? Instance { get; private set; }

	protected override void OnStartup(StartupEventArgs e)
	{
		Instance = this;
		base.OnStartup(e);
		string[] args = e.Args;
		foreach (string text in args)
		{
			if (text.Equals("--selftest", StringComparison.OrdinalIgnoreCase))
			{
				int exitCode = RunSelfTestSafe();
				try
				{
					Console.Out.Flush();
				}
				catch
				{
				}
				Shutdown(exitCode);
				return;
			}
			if (text.Equals("--uitytest", StringComparison.OrdinalIgnoreCase) || text.Equals("--ui-check", StringComparison.OrdinalIgnoreCase))
			{
				LoadTheme();
				try
				{
					AppServices.Startup();
				}
				catch
				{
				}
				int exitCode2 = 1;
				try
				{
					exitCode2 = LayoutSelfCheck.Run();
				}
				catch (Exception ex)
				{
					Log.Error("界面自检失败：" + ex);
				}
				Shutdown(exitCode2);
				return;
			}
		}
		AppDomain.CurrentDomain.UnhandledException += (object _, UnhandledExceptionEventArgs e2) =>
		{
			try
			{
				if (e2.ExceptionObject is Exception ex4)
				{
					Log.Error("未处理的异常：" + ex4);
				}
			}
			catch
			{
			}
		};
		DispatcherUnhandledException += (object _, DispatcherUnhandledExceptionEventArgs e2) =>
		{
			e2.Handled = true;
			try
			{
				Log.Error("界面异常：" + e2.Exception);
			}
			catch
			{
			}
			try
			{
				AppServices.ToastMessage("出错了：" + e2.Exception.Message + "（已记入日志）");
			}
			catch
			{
			}
		};
		TaskScheduler.UnobservedTaskException += (object? _, UnobservedTaskExceptionEventArgs e2) =>
		{
			try
			{
				Log.Warn("后台任务异常：" + e2.Exception.GetBaseException().Message);
			}
			catch
			{
			}
			e2.SetObserved();
		};
		LoadTheme();
		try
		{
			_singleInstance = new Mutex(initiallyOwned: true, "Local\\AListHelper.SingleInstance", out _ownsMutex);
			if (!_ownsMutex)
			{
				try
				{
					EventWaitHandle eventWaitHandle = EventWaitHandle.OpenExisting("Local\\AListHelper.ShowWindow");
					eventWaitHandle.Set();
					Task.Delay(400).ContinueWith((Task _) =>
					{
						Dispatcher.Invoke(() =>
						{
							Shutdown(0);
						});
					});
					return;
				}
				catch
				{
					MessageBox.Show("AListHelper 已经在运行了，请到右下角托盘或任务栏里找它。", "AListHelper");
					Shutdown(0);
					return;
				}
			}
		}
		catch
		{
			_ownsMutex = false;
		}
		try
		{
			AppServices.Startup();
		}
		catch (Exception ex2)
		{
			Log.Error("后台服务初始化失败：" + ex2);
		}
		try
		{
			AppServices.OpenMainWindow();
		}
		catch (Exception ex3)
		{
			Log.Error("主窗口打开失败：" + ex3);
			MessageBox.Show("主窗口打开失败：" + ex3.GetType().Name + "：" + ex3.Message + "\n\n详细堆栈（发给我就能定位）：\n" + ex3.ToString() + "\n\n日志：" + Log.LogPath, "AListHelper", MessageBoxButton.OK, MessageBoxImage.Hand);
			try
			{
				ShutdownMode = ShutdownMode.OnExplicitShutdown;
				Fallback.Create();
				return;
			}
			catch
			{
				return;
			}
		}
		Task.Run(async () =>
		{
			try
			{
				await AppServices.StartSchedulersAsync();
			}
			catch (Exception ex4)
			{
				Exception ex5 = ex4;
				Log.Warn("调度启动失败：" + ex5.Message);
			}
		});
	}

	private static int RunSelfTestSafe()
	{
		try
		{
			return SelfTest.Run();
		}
		catch (Exception ex)
		{
			try
			{
				Log.Error("自测异常：" + ex);
			}
			catch
			{
			}
			return 3;
		}
	}

	public static void LoadTheme()
	{
		try
		{
			if (Application.Current != null && !Application.Current.Resources.MergedDictionaries.Any((ResourceDictionary d) => d.Source != null && d.Source.OriginalString.Contains("Theme")))
			{
				Uri source = new Uri("pack://application:,,,/Theme/Theme.xaml", UriKind.Absolute);
				Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
				{
					Source = source
				});
			}
		}
		catch (Exception ex)
		{
			try
			{
				MessageBox.Show("主题资源加载失败：" + ex.Message, "AListHelper", MessageBoxButton.OK, MessageBoxImage.Hand);
			}
			catch
			{
			}
		}
	}

	protected override void OnExit(ExitEventArgs e)
	{
		try
		{
			AppServices.Shutdown();
		}
		catch
		{
		}
		if (_ownsMutex && _singleInstance != null)
		{
			try
			{
				_singleInstance.ReleaseMutex();
			}
			catch
			{
			}
		}
		_singleInstance?.Dispose();
		base.OnExit(e);
	}
}
