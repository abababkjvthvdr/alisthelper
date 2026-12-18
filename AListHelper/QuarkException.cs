using System;

namespace AListHelper;

public class QuarkException : Exception
{
	public int Code { get; }

	public string Path { get; }

	public bool IsDeadLink
	{
		get
		{
			int code = Code;
			bool flag = (uint)(code - 41010) <= 3u;
			return flag || Message.Contains("41010") || Message.Contains("41011") || Message.Contains("41012") || Message.Contains("41013") || Message.Contains("违规") || Message.Contains("已失效") || Message.Contains("已取消") || Message.Contains("作废");
		}
	}

	public QuarkException(int code, string message, string path = "")
		: base(message)
	{
		Code = code;
		Path = path;
	}
}
