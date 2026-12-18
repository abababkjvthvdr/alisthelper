using System;

namespace AListHelper;

public static class TimeText
{
	public static bool TryParse(string? text, out TimeSpan value)
	{
		value = TimeSpan.Zero;
		string text2 = (text ?? "").Trim().Replace("：", ":");
		if (text2.Length == 0)
		{
			return false;
		}
		if (text2.Contains(':'))
		{
			string[] array = text2.Split(':');
			if (!int.TryParse(array[0], out var result))
			{
				return false;
			}
			int num = ((array.Length > 1 && int.TryParse(array[1], out var result2)) ? result2 : 0);
			if (result < 0 || result > 23 || num < 0 || num > 59)
			{
				return false;
			}
			value = new TimeSpan(result, num, 0);
			return true;
		}
		if (!int.TryParse(text2, out var result3))
		{
			return false;
		}
		if (text2.Length <= 2)
		{
			if (result3 > 23)
			{
				return false;
			}
			value = new TimeSpan(result3, 0, 0);
			return true;
		}
		int num2 = result3 / 100;
		int num3 = result3 % 100;
		if (num2 > 23 || num3 > 59)
		{
			return false;
		}
		value = new TimeSpan(num2, num3, 0);
		return true;
	}

	public static string Format(TimeSpan v)
	{
		return $"{v.Hours:00}:{v.Minutes:00}";
	}
}
