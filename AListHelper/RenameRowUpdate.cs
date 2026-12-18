namespace AListHelper;

public sealed class RenameRowUpdate
{
	public object? Row { get; set; }

	public string Path { get; set; } = "";

	public string State { get; set; } = "";

	public string Result { get; set; } = "";
}
