using System;
using System.Collections.Generic;

namespace AListHelper;

public sealed class RenamePlanItem
{
	public string Folder { get; set; } = "";

	public string Show { get; set; } = "";

	public string Kind { get; set; } = "剧集";

	public string Path { get; set; } = "";

	public string OldName { get; set; } = "";

	public string NewName { get; set; } = "";

	public bool Delete { get; set; }

	public bool Selected { get; set; } = true;

	public string Result { get; set; } = "";

	public string MoveToDir { get; set; } = "";

	public HashSet<string> Reserved { get; set; } = new HashSet<string>(StringComparer.Ordinal);

	public string DisplayOld => Path;

	public string DisplayNew => string.IsNullOrEmpty(MoveToDir) ? NewName : (MoveToDir.TrimEnd('/') + "/" + NewName);
}
