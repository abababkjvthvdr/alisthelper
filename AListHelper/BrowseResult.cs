using System.Collections.Generic;

namespace AListHelper;

public sealed class BrowseResult
{
	public bool Ok { get; set; }

	public string Message { get; set; } = "";

	public List<BrowseEntry> Entries { get; set; } = new List<BrowseEntry>();
}
