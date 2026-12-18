using System;
using System.Text.Json.Serialization;

namespace AListHelper;

public sealed class TransferRecord
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string Title { get; set; } = "";

	public string Episode { get; set; } = "";

	public string Folder { get; set; } = "";

	public string Url { get; set; } = "";

	public string Quality { get; set; } = "";

	public DateTime At { get; set; } = DateTime.Now;

	public bool Automatic { get; set; }

	public string Poster { get; set; } = "";

	[JsonIgnore]
	public string AtText => At.ToString("MM-dd HH:mm");

	[JsonIgnore]
	public string SourceText => Automatic ? "自动巡检" : "手动";
}
