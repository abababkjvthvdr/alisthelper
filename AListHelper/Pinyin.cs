using System;
using System.Collections.Generic;
using System.Text;

namespace AListHelper;

public static class Pinyin
{
	private static readonly (char Initial, int Code)[] Boundaries = new (char, int)[23]
	{
		('a', 1601),
		('b', 1655),
		('c', 1788),
		('d', 1970),
		('e', 2080),
		('f', 2132),
		('g', 2196),
		('h', 2316),
		('j', 2496),
		('k', 2616),
		('l', 2673),
		('m', 2880),
		('n', 2964),
		('o', 3040),
		('p', 3096),
		('q', 3164),
		('r', 3316),
		('s', 3396),
		('t', 3624),
		('w', 3756),
		('x', 3864),
		('y', 4056),
		('z', 4564)
	};

	private static readonly Dictionary<char, char> Cache = new Dictionary<char, char>();

	private static readonly object Gate = new object();

	private static readonly Lazy<Dictionary<char, char>> Table = new Lazy<Dictionary<char, char>>(() => BuildTable());

	public static IReadOnlyList<char> Initials_Covered { get; } = new char[23]
	{
		'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'j', 'k',
		'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't', 'w',
		'x', 'y', 'z'
	};

	public static char Initial(char ch)
	{
		if (ch < '一' || ch > '鿿')
		{
			return '\0';
		}
		lock (Gate)
		{
			if (Cache.TryGetValue(ch, out var value))
			{
				return value;
			}
		}
		char c = Lookup(ch);
		lock (Gate)
		{
			Cache[ch] = c;
		}
		return c;
	}

	public static string InitialOrSelf(char ch)
	{
		if (ch <= '\u007f')
		{
			return char.IsLetter(ch) ? char.ToLowerInvariant(ch).ToString() : "";
		}
		char c = Initial(ch);
		return (c == '\0') ? ch.ToString() : c.ToString();
	}

	public static string Full(char ch)
	{
		char c = Initial(ch);
		return (c == '\0') ? "" : c.ToString();
	}

	public static string Initials(string? s)
	{
		if (string.IsNullOrEmpty(s))
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (char c in s)
		{
			if (ShareRules.IsCjk(c))
			{
				char c2 = Initial(c);
				if (c2 != '\0')
				{
					stringBuilder.Append(c2);
				}
			}
			else if (c <= '\u007f' && char.IsLetter(c))
			{
				stringBuilder.Append(char.ToLowerInvariant(c));
			}
		}
		return stringBuilder.ToString();
	}

	private static char Lookup(char ch)
	{
		Dictionary<char, char> value = Table.Value;
		char value2;
		return value.TryGetValue(ch, out value2) ? value2 : '\0';
	}

	private static Dictionary<char, char> BuildTable()
	{
		Dictionary<char, char> dictionary = new Dictionary<char, char>();
		try
		{
			Encoding encoding;
			try
			{
				encoding = Encoding.GetEncoding(936);
			}
			catch (Exception)
			{
				return dictionary;
			}
			for (int i = 16; i <= 55; i++)
			{
				for (int j = 1; j <= 94; j++)
				{
					byte[] bytes = new byte[2]
					{
						(byte)(160 + i),
						(byte)(160 + j)
					};
					string text = encoding.GetString(bytes);
					if (text.Length != 1)
					{
						continue;
					}
					char c = text[0];
					if (c < '一' || c > '鿿')
					{
						continue;
					}
					int num = i * 100 + j;
					char c2 = '\0';
					for (int k = 0; k < Boundaries.Length; k++)
					{
						int item = Boundaries[k].Code;
						int num2 = ((k + 1 < Boundaries.Length) ? Boundaries[k + 1].Code : 5594);
						if (num >= item && num < num2)
						{
							c2 = Boundaries[k].Initial;
							break;
						}
					}
					if (c2 != '\0')
					{
						dictionary[c] = c2;
					}
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}
}
