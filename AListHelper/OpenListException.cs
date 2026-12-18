using System;

namespace AListHelper;

public sealed class OpenListException : Exception
{
	public int Code { get; }

	public OpenListException(int code, string message)
		: base(message)
	{
		Code = code;
	}
}
