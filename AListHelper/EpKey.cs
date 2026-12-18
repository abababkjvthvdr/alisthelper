using System;

namespace AListHelper;

public readonly struct EpKey : IEquatable<EpKey>, IComparable<EpKey>
{
	public int Season { get; }

	public int Episode { get; }

	public string Text => (Season > 1) ? $"第 {Season} 季 第 {Episode} 集" : $"第 {Episode} 集";

	public string Tag => $"s{Season}e{Episode:D2}";

	public EpKey(int season, int episode)
	{
		Season = Math.Max(1, season);
		Episode = Math.Max(0, episode);
	}

	public override string ToString()
	{
		return Text;
	}

	public bool Equals(EpKey other)
	{
		return Season == other.Season && Episode == other.Episode;
	}

	public override bool Equals(object? obj)
	{
		return obj is EpKey other && Equals(other);
	}

	public override int GetHashCode()
	{
		return (Season * 10007) ^ Episode;
	}

	public int CompareTo(EpKey other)
	{
		int num = Season.CompareTo(other.Season);
		return (num != 0) ? num : Episode.CompareTo(other.Episode);
	}

	public static bool operator ==(EpKey a, EpKey b)
	{
		return a.Equals(b);
	}

	public static bool operator !=(EpKey a, EpKey b)
	{
		return !a.Equals(b);
	}

	public static bool operator <(EpKey a, EpKey b)
	{
		return a.CompareTo(b) < 0;
	}

	public static bool operator >(EpKey a, EpKey b)
	{
		return a.CompareTo(b) > 0;
	}

	public static EpKey? FromFileName(string? fileName)
	{
		int? num = ShareRules.Episode(fileName);
		if (!num.HasValue)
		{
			return null;
		}
		return new EpKey(Math.Max(1, ShareRules.Season(fileName)), num.Value);
	}

	public static EpKey? FromFileName(string? fileName, int? folderSeason)
	{
		int? num = ShareRules.Episode(fileName);
		if (!num.HasValue)
		{
			return null;
		}
		int val = folderSeason ?? Math.Max(1, ShareRules.Season(fileName));
		return new EpKey(Math.Max(1, val), num.Value);
	}
}
