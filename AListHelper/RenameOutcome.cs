using System.Collections.Generic;

namespace AListHelper;

public sealed class RenameOutcome
{
	public int Renamed { get; set; }

	public int Skipped { get; set; }

	public int Removed { get; set; }

	public int Failed { get; set; }

	public List<string> Details { get; } = new List<string>();

	public string Message { get; set; } = "";

	public bool Ok => Failed == 0;
}
