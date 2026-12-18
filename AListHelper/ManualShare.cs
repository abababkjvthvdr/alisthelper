using System;
using System.Text.Json.Serialization;

namespace AListHelper;

public sealed class ManualShare
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string Title { get; set; } = "";

	public string Url { get; set; } = "";

	public string FolderRaw { get; set; } = "剧集";

	public DateTime CreatedAt { get; set; } = DateTime.Now;

	public DateTime? LastImportedAt { get; set; }

	public string LastError { get; set; } = "";

	public string Poster { get; set; } = "";

	public int? WatchedFrom { get; set; }

	public int? WatchedTo { get; set; }

	public bool WatchedEnabled { get; set; }

	public int? WatchedSeason { get; set; }

	public string WatchedPartsText { get; set; } = "";

	public string SaveMode { get; set; } = "all";

	public string SaveText { get; set; } = "";

	[JsonIgnore]
	public MediaFolder Folder => MediaFolder.FromStored(FolderRaw);

	[JsonIgnore]
	public bool IsMovie => Folder.IsMovie;

	[JsonIgnore]
	public (int Lo, int Hi)? WatchedRange => WatchedRangeHelper.Compute(WatchedEnabled, WatchedFrom, WatchedTo);

	[JsonIgnore]
	public string WatchedText => WatchedRangeHelper.Text(WatchedEnabled, WatchedFrom, WatchedTo, WatchedSeason);

	public ManualShare Copy()
	{
		return (ManualShare)MemberwiseClone();
	}
}
