using System;

namespace AListHelper;

internal static class KernelSettingsExtensions
{
	public static bool IsAlist(this AppSettings s)
	{
		return string.Equals(s.SelectedKernel, "alist", StringComparison.OrdinalIgnoreCase);
	}
}
