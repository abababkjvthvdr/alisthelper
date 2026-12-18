using System;

namespace AListHelper;

public sealed class BrowseEntry
{
	public string Name { get; set; } = "";

	public string Path { get; set; } = "";

	public bool IsDirectory { get; set; }

	public long Size { get; set; }

	public DateTime? Modified { get; set; }

	public bool IsVideo => !IsDirectory && ShareRules.IsVideo(Name);

	public bool IsArchive => !IsDirectory && ShareRules.IsArchive(Name);
}
