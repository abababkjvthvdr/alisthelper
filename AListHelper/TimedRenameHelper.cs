using System;
using System.Collections.Generic;
using System.Linq;

namespace AListHelper;

public static class TimedRenameHelper
{
	public static int? EpisodeNumber(string? fileName)
	{
		return ShareRules.Episode(fileName);
	}

	public static string ResolveDavUrl(string rawPath, string davBase)
	{
		return new DavClient(davBase, "", "").UrlFor(rawPath);
	}

	public static string DavEncoded(string url)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
		{
			return url;
		}
		IEnumerable<string> values = result.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString);
		return result.Scheme + "://" + result.Authority + "/" + string.Join("/", values);
	}
}
