using System;
using System.IO;

namespace AListHelper;

public sealed class RemoteEntry
{
	public string Name { get; set; } = "";

	public string Path { get; set; } = "";

	public bool IsDirectory { get; set; }

	public long Size { get; set; }

	public DateTime? Modified { get; set; }

	public string Fid { get; set; } = "";

	public int SeasonTag { get; set; }

	public string ParentPath
	{
		get
		{
			string text = (Path ?? "").TrimEnd('/');
			int num = text.LastIndexOf('/');
			return (num <= 0) ? "/" : text.Substring(0, num);
		}
	}

	public string Extension => System.IO.Path.GetExtension(Name).TrimStart('.').ToLowerInvariant();

	public override string ToString()
	{
		return (IsDirectory ? "[目录] " : "[文件] ") + Name;
	}
}
