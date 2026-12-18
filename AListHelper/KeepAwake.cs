using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace AListHelper;

/// <summary>
/// 息屏后保持局域网设备（手机 / 电视 / Infuse）能连到本机 alist/openlist。
///
/// 实测根因：本机是 Modern Standby（S0 低电量待机，无 S3）。息屏后系统进入
/// DRIPS 低功耗状态，所有用户进程被「冻结」（实测：关屏后进程冻结 5.5 分钟），
/// alist/openlist 内核随之停止响应，手机自然连不上 —— 系统并没有真正"睡眠"。
///
/// 关键修复：SetThreadExecutionState 是【线程级】电源请求，请求随申请它的线程
/// 存活，线程一结束就失效。旧版 WinForms 之所以能息屏连接，是因为它在长期存活
/// 的主 UI 线程上持续持有该请求；规则版此前只在启动流程里申请一次，随即失效。
/// 本版改为在【专用长期线程】上申请并每 15 秒刷新，确保请求一直有效，
/// 从而阻止息屏后系统冻结进程。
/// </summary>
internal static class KeepAwake
{
	private const uint ES_SYSTEM_REQUIRED = 0x00000001;
	private const uint ES_DISPLAY_REQUIRED = 0x00000002;
	private const uint ES_AWAYMODE_REQUIRED = 0x00000040;
	private const uint ES_CONTINUOUS = 0x80000000;

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern uint SetThreadExecutionState(uint esFlags);

	private static bool _enabled;
	private static bool _keepScreenOn;
	private static Timer? _heartbeatTimer;
	private static Thread? _powerThread;
	private static readonly ManualResetEventSlim _stopPower = new(false);
	private static readonly ManualResetEventSlim _powerApplied = new(false);
	private static bool _powerOk;
	private static int _tick;

	private static uint CurrentFlags
	{
		get
		{
			uint f = ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_AWAYMODE_REQUIRED;
			if (_keepScreenOn)
			{
				f |= ES_DISPLAY_REQUIRED;
			}
			return f;
		}
	}

	/// <summary>应用配置。wantEnabled=是否启用；keepScreenOn=强力模式（连屏幕也不关）。</summary>
	public static void Apply(bool wantEnabled, bool keepScreenOn = false)
	{
		_keepScreenOn = keepScreenOn;
		if (wantEnabled)
		{
			Enable();
		}
		else
		{
			Disable();
		}
	}

	public static void Enable()
	{
		StopPowerThread();
		StopHeartbeat();
		try
		{
			uint flags = CurrentFlags;
			_powerApplied.Reset();
			_powerOk = false;
			_powerThread = new Thread(() => PowerLoop(flags))
			{
				IsBackground = true,
				Name = "AListHelper-KeepAwake"
			};
			_powerThread.Start();
			_powerApplied.Wait(3000);
			_enabled = _powerOk;
			if (!_enabled)
			{
				Log.Warn("局域网保活v3开启失败：系统未接受 SetThreadExecutionState");
				return;
			}

			StartHeartbeat();
			Log.Write(_keepScreenOn
				? "局域网保活v3已开启（强力模式）：长期电源请求 + 屏幕不关 + 网络心跳"
				: "局域网保活v3已开启：专用线程持续持有电源请求，阻止息屏冻结进程（屏幕仍会关闭省电）");
		}
		catch (Exception ex)
		{
			_enabled = false;
			Log.Warn("局域网保活v3开启失败：" + ex.Message);
		}
	}

	/// <summary>
	/// 在专用长期线程上申请电源请求并持续刷新——这是阻止息屏冻结进程的关键。
	/// </summary>
	private static void PowerLoop(uint flags)
	{
		try
		{
			uint prev = SetThreadExecutionState(flags);
			_powerOk = prev != 0;
		}
		catch
		{
			_powerOk = false;
		}
		finally
		{
			_powerApplied.Set();
		}
		if (!_powerOk)
		{
			return;
		}

		while (!_stopPower.Wait(15_000))
		{
			try
			{
				SetThreadExecutionState(flags);
			}
			catch
			{
			}
		}
		try
		{
			SetThreadExecutionState(ES_CONTINUOUS);
		}
		catch
		{
		}
	}

	private static void StopPowerThread()
	{
		_stopPower.Set();
		Thread? thread = _powerThread;
		if (thread != null && thread.IsAlive)
		{
			try
			{
				thread.Join(2000);
			}
			catch
			{
			}
		}
		_powerThread = null;
	}

	/// <summary>关闭，恢复系统默认电源策略并停止心跳。</summary>
	public static void Disable()
	{
		StopHeartbeat();
		StopPowerThread();
		_stopPower.Reset();
		_enabled = false;
		Log.Write("局域网保活已关闭，恢复系统默认电源策略");
	}

	private static void StartHeartbeat()
	{
		try
		{
			_heartbeatTimer?.Dispose();
			_heartbeatTimer = new Timer(OnHeartbeat, null, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(15));
		}
		catch (Exception ex)
		{
			Log.Warn("网络心跳启动失败：" + ex.Message);
		}
	}

	private static void StopHeartbeat()
	{
		try
		{
			_heartbeatTimer?.Dispose();
			_heartbeatTimer = null;
		}
		catch
		{
		}
	}

	private static void OnHeartbeat(object? state)
	{
		if (!_enabled)
		{
			return;
		}
		Interlocked.Increment(ref _tick);
		try
		{
			IPAddress? gateway = FindGateway();
			if (gateway == null)
			{
				return;
			}
			using var ping = new Ping();
			ping.Send(gateway, 1000);
		}
		catch
		{
		}
	}

	private static IPAddress? FindGateway()
	{
		try
		{
			foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
			{
				if (ni.OperationalStatus != OperationalStatus.Up)
				{
					continue;
				}
				if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
				{
					continue;
				}
				foreach (GatewayIPAddressInformation gw in ni.GetIPProperties().GatewayAddresses)
				{
					if (gw.Address.AddressFamily == AddressFamily.InterNetwork)
					{
						return gw.Address;
					}
				}
			}
		}
		catch
		{
		}
		return null;
	}
}
