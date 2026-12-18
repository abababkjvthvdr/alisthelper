using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;

namespace AListHelper.Views;

public sealed class Tray : IDisposable
{
	private NotifyIcon? _icon;

	private Icon? _appIcon;

	private ToolStripMenuItem? _kernelItem;

	private static ToolStripMenuItem? systemKernel;

	public void Install()
	{
		try
		{
			_appIcon = LoadIcon();
			ContextMenuStrip contextMenuStrip = new ContextMenuStrip
			{
				Font = new Font("Microsoft YaHei UI", 9f)
			};
			contextMenuStrip.Items.Add("显示主窗口", null, (object? _, EventArgs _) =>
			{
				AppServices.ShowMainWindow();
			});
			ToolStripMenuItem kernelItem = new ToolStripMenuItem(IsKernelRunning() ? "停止 AList/OpenList" : "启动 AList/OpenList");
			kernelItem.Click += (object? _, EventArgs _) =>
			{
				ToggleKernel();
			};
			contextMenuStrip.Items.Add(kernelItem);
			contextMenuStrip.Items.Add("打开网页后台", null, (object? _, EventArgs _) =>
			{
				AppServices.OpenWebPage();
			});
			contextMenuStrip.Items.Add(new ToolStripSeparator());
			contextMenuStrip.Items.Add("资源中心", null, (object? _, EventArgs _) =>
			{
				AppServices.OpenHub();
			});
			contextMenuStrip.Items.Add("Infuse 改名", null, (object? _, EventArgs _) =>
			{
				AppServices.OpenRename();
			});
			contextMenuStrip.Items.Add("打开日志目录", null, (object? _, EventArgs _) =>
			{
				AppServices.OpenFolder(Log.Dir);
			});
			contextMenuStrip.Items.Add(new ToolStripSeparator());
			contextMenuStrip.Items.Add("退出", null, (object? _, EventArgs _) =>
			{
				Quit();
			});
			contextMenuStrip.Opening += (object? _, CancelEventArgs _) =>
			{
				kernelItem.Text = (IsKernelRunning() ? "停止 AList/OpenList" : "启动 AList/OpenList");
				systemKernel = kernelItem;
			};
			_kernelItem = kernelItem;
			_icon = new NotifyIcon
			{
				Icon = _appIcon,
				Text = "AList Helper",
				Visible = true,
				ContextMenuStrip = contextMenuStrip
			};
			_icon.MouseClick += (object? _, MouseEventArgs e) =>
			{
				if (e.Button == MouseButtons.Left)
				{
					AppServices.ShowMainWindow();
				}
			};
			_icon.MouseDoubleClick += (object? _, MouseEventArgs e) =>
			{
				if (e.Button == MouseButtons.Left)
				{
					AppServices.ShowMainWindow();
				}
			};
			Log.Write("托盘图标已启用");
		}
		catch (Exception ex)
		{
			Log.Warn("托盘图标创建失败（不影响主界面）：" + ex.Message);
		}
	}

	private static void ToggleMainWindow()
	{
		Window window = System.Windows.Application.Current?.MainWindow;
		if (window == null || !window.IsVisible)
		{
			AppServices.ShowMainWindow();
		}
		else if (window.WindowState == WindowState.Minimized)
		{
			window.WindowState = WindowState.Normal;
			window.Activate();
		}
		else if (window.IsActive)
		{
			window.Hide();
		}
		else
		{
			window.Activate();
		}
	}

	private static bool IsKernelRunning()
	{
		try
		{
			return AppServices.AList.IsRunning;
		}
		catch
		{
			return false;
		}
	}

	private static void ToggleKernel()
	{
		try
		{
			if (AppServices.AList.IsRunning)
			{
				AppServices.MarkUserStoppedKernel();
				AppServices.AList.Stop();
				AppServices.ToastMessage("内核已停止");
			}
			else
			{
				AppServices.AList.StartAsync().ContinueWith((Task<bool> t) =>
				{
					AppServices.ToastMessage(t.Result ? "内核已启动，可以打开网页后台了" : ("内核启动失败：" + AppServices.AList.LastError));
				});
			}
			if (systemKernel != null)
			{
				systemKernel.Text = (IsKernelRunning() ? "停止 AList/OpenList" : "启动 AList/OpenList");
			}
		}
		catch (Exception ex)
		{
			Log.Warn("托盘切换内核失败：" + ex.Message);
		}
	}

	private static void Quit()
	{
		try
		{
			AppServices.Shutdown();
		}
		catch
		{
		}
		System.Windows.Application.Current?.Shutdown();
	}

	private static Icon LoadIcon()
	{
		try
		{
			string processPath = Environment.ProcessPath;
			if (!string.IsNullOrEmpty(processPath) && File.Exists(processPath))
			{
				Icon icon = Icon.ExtractAssociatedIcon(processPath);
				if (icon != null)
				{
					return icon;
				}
			}
		}
		catch
		{
		}
		return SystemIcons.Application;
	}

	public void Dispose()
	{
		try
		{
			if (_icon != null)
			{
				_icon.Visible = false;
				_icon.Dispose();
			}
		}
		catch
		{
		}
		try
		{
			_appIcon?.Dispose();
		}
		catch
		{
		}
		_icon = null;
	}
}
