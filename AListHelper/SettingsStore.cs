namespace AListHelper;

public static class SettingsStore
{
	private static readonly object Gate = new object();

	private static AppSettings? _current;

	public static AppSettings Current
	{
		get
		{
			lock (Gate)
			{
				return _current ?? (_current = LoadCore());
			}
		}
	}

	public static AppSettings Reload()
	{
		lock (Gate)
		{
			return _current = LoadCore();
		}
	}

	private static AppSettings LoadCore()
	{
		AppSettings appSettings = AppSettings.Load();
		appSettings.MarkClean();
		return appSettings;
	}

	public static void Save()
	{
		lock (Gate)
		{
			_current?.Save();
		}
		try
		{
			AppServices.RaiseSettingsChanged();
		}
		catch
		{
		}
	}

	public static bool SaveIfDirty()
	{
		bool flag;
		lock (Gate)
		{
			if (_current == null)
			{
				return false;
			}
			string text = _current.Serialize();
			if (text == _current.Snapshot && !_current.Dirty)
			{
				_current.Dirty = false;
				return false;
			}
			_current.Save();
			flag = true;
		}
		if (flag)
		{
			try
			{
				AppServices.RaiseSettingsChanged();
			}
			catch
			{
			}
		}
		return flag;
	}

	public static void Replace(AppSettings settings)
	{
		settings.Normalize();
		lock (Gate)
		{
			_current = settings;
		}
		Save();
	}

	public static AppSettings ResetToDefaults()
	{
		AppSettings appSettings = new AppSettings();
		Replace(appSettings);
		return appSettings;
	}
}
