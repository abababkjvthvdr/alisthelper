using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace AListHelper.Views;

public static class GlobalShortcuts
{
	private const int WmHotkey = 786;

	private const uint ModControl = 2u;

	private const uint ModShift = 4u;

	private const int IdSearch = 41217;

	private const int IdSettings = 41218;

	private const int IdHub = 41219;

	private const int IdRename = 41220;

	private static nint _hwnd;

	private static HwndSource? _source;

	[DllImport("user32.dll")]
	private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

	[DllImport("user32.dll")]
	private static extern bool UnregisterHotKey(nint hWnd, int id);

	public static void Install(Window window)
	{
		if (window == null)
		{
			return;
		}
		try
		{
			WindowInteropHelper windowInteropHelper = new WindowInteropHelper(window);
			_hwnd = windowInteropHelper.Handle;
			if (_hwnd == IntPtr.Zero)
			{
				window.SourceInitialized += (object? _, EventArgs _) =>
				{
					InstallHooks(window);
				};
			}
			else
			{
				InstallHooks(window);
			}
		}
		catch (Exception ex)
		{
			Log.Warn("注册全局快捷键失败：" + ex.Message);
		}
	}

	private static void InstallHooks(Window window)
	{
		try
		{
			_hwnd = new WindowInteropHelper(window).Handle;
			if (_hwnd != IntPtr.Zero)
			{
				_source = HwndSource.FromHwnd(_hwnd);
				_source?.AddHook(WndProc);
				bool flag = true;
				flag &= RegisterHotKey(_hwnd, 41217, 6u, (uint)KeyInterop.VirtualKeyFromKey(Key.F));
				flag &= RegisterHotKey(_hwnd, 41218, 6u, (uint)KeyInterop.VirtualKeyFromKey(Key.R));
				flag &= RegisterHotKey(_hwnd, 41219, 6u, (uint)KeyInterop.VirtualKeyFromKey(Key.K));
				if (!(flag & RegisterHotKey(_hwnd, 41220, 6u, (uint)KeyInterop.VirtualKeyFromKey(Key.X))))
				{
					Log.Warn("部分全局快捷键已被其它程序占用（不影响其它功能）");
				}
				Log.Write("全局快捷键已注册：Ctrl+Shift+F / R / K / X");
			}
		}
		catch (Exception ex)
		{
			Log.Warn("注册全局快捷键失败：" + ex.Message);
		}
	}

	private static nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (msg != 786)
		{
			return IntPtr.Zero;
		}
		try
		{
			switch (((IntPtr)wParam).ToInt32())
			{
			case 41217:
				AppServices.ShowMainWindow();
				if (AppServices.MainSearchFocus != null)
				{
					AppServices.MainSearchFocus();
				}
				break;
			case 41218:
				AppServices.OpenHub("settings");
				break;
			case 41219:
				AppServices.ToggleHub();
				break;
			case 41220:
				AppServices.OpenRename();
				break;
			}
		}
		catch (Exception ex)
		{
			Log.Warn("快捷键处理失败：" + ex.Message);
		}
		handled = true;
		return IntPtr.Zero;
	}

	public static void Uninstall()
	{
		try
		{
			if (_hwnd != IntPtr.Zero)
			{
				UnregisterHotKey(_hwnd, 41217);
				UnregisterHotKey(_hwnd, 41218);
				UnregisterHotKey(_hwnd, 41219);
				UnregisterHotKey(_hwnd, 41220);
				_source?.RemoveHook(WndProc);
				_hwnd = IntPtr.Zero;
			}
		}
		catch
		{
		}
	}
}
