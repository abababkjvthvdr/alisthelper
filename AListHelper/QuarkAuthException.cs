namespace AListHelper;

public sealed class QuarkAuthException : QuarkException
{
	public QuarkAuthException(string message, string path = "")
		: base(31001, message, path)
	{
	}
}
