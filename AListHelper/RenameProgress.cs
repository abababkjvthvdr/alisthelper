using System.Collections.Generic;

namespace AListHelper;

public sealed class RenameProgress
{
	public string Text { get; set; } = "";

	public int Done { get; set; }

	public int Total { get; set; }

	public List<RenameRowUpdate> Updated { get; set; } = new List<RenameRowUpdate>();
}
