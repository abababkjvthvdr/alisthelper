namespace AListHelper.Views;

public sealed class RenameRow
{
	public bool Selected { get; set; } = true;

	public string OldName { get; set; } = "";

	public string NewName { get; set; } = "";

	public string Folder { get; set; } = "";

	public string Episode { get; set; } = "";

	public string Result { get; set; } = "";

	public string State { get; set; } = "待改名";

	public string Note { get; set; } = "";

	public string Kind { get; set; } = "tv";

	public long Size { get; set; }

	public string Path { get; set; } = "";

	public bool NeedsRename => State == "待改名" || State == "失败";

	public string MoveToDir { get; set; } = "";

	public bool Delete { get; set; }
}
