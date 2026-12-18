namespace AListHelper;

public static class AppSettingsExtensions
{
	public static void Save(this AppSettings settings)
	{
		SettingsStore.Save();
	}

	public static string LogDir(this AppSettings settings)
	{
		return AppSettings.Dir;
	}
}
