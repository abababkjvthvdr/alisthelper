using System;
using System.Collections.Generic;

namespace AListHelper;

public sealed class MediaFolder
{
	public static readonly MediaFolder Tv = new MediaFolder("tv", "剧集");

	public static readonly MediaFolder Movie = new MediaFolder("movie", "电影");

	public string Id { get; }

	public string RawValue { get; }

	public static IReadOnlyList<MediaFolder> All { get; } = new MediaFolder[2] { Tv, Movie };

	public bool IsMovie => Id == "movie";

	public string TmdbKind => IsMovie ? "movie" : "tv";

	private MediaFolder(string id, string raw)
	{
		Id = id;
		RawValue = raw;
	}

	public static MediaFolder FromStored(string? raw)
	{
		string text = (raw ?? "").Trim();
		if (text == "剧集")
		{
			return Tv;
		}
		if (text == "电影")
		{
			return Movie;
		}
		string text2 = text.ToLowerInvariant();
		if (text.Contains("电影") || text2 == "movie" || text2 == "movies" || text2 == "film")
		{
			return Movie;
		}
		bool flag;
		switch (text)
		{
		case "动漫":
		case "电视剧":
		case "美剧":
		case "韩剧":
		case "日剧":
		case "国产剧":
		case "番剧":
		case "anime":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return Tv;
		}
		switch (text2)
		{
		case "tv":
		case "series":
		case "shows":
		case "tvshows":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return Tv;
		}
		return Tv;
	}

	public string FolderName(AppSettings? settings = null)
	{
		string result;
		if (IsMovie)
		{
			result = (string.IsNullOrWhiteSpace(settings?.MovieRootFolder) ? "电影" : settings.MovieRootFolder);
		}
		else
		{
			result = (string.IsNullOrWhiteSpace(settings?.TvRootFolder) ? "剧集" : settings.TvRootFolder);
		}
		return result;
	}

	public string DavPath(AppSettings? settings = null)
	{
		string text = (settings?.LibraryPrefix ?? "").Trim();
		if (text.StartsWith("/dav", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(4);
		}
		text = text.Trim('/');
		string text2 = FolderName(settings).Trim('/');
		if (text2.Contains('/'))
		{
			return ((text.Length == 0) ? "" : ("/" + text)) + "/" + text2;
		}
		return ((text.Length == 0) ? "" : ("/" + text)) + "/" + text2;
	}

	public override string ToString()
	{
		return RawValue;
	}
}
