namespace AListHelper;

public sealed class QuarkLoginResult
{
	public bool Ok { get; init; }

	public string Cookie { get; init; } = "";

	public string Uid { get; init; } = "";

	public string Message { get; init; } = "";
}
