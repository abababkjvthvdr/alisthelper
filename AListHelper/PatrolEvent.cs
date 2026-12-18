namespace AListHelper;

public sealed class PatrolEvent
{
	public string Text { get; set; } = "";

	public string Title { get; set; } = "";

	public int Done { get; set; }

	public int Total { get; set; }

	public bool IsError { get; set; }

	public override string ToString()
	{
		return Text;
	}
}
