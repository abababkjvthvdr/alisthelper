namespace AListHelper;

public sealed class QuarkItem
{
	public string Fid { get; set; } = "";

	public string Name { get; set; } = "";

	public bool IsDir { get; set; }

	public long Size { get; set; }

	public string ShareFidToken { get; set; } = "";

	public string PdirFid { get; set; } = "";

	public double CreatedAt { get; set; }

	public QuarkItem()
	{
	}

	public QuarkItem(string fid, string name, bool isDir, long size)
	{
		Fid = fid;
		Name = name;
		IsDir = isDir;
		Size = size;
	}

	public override string ToString()
	{
		return (IsDir ? "[目录] " : "[文件] ") + Name;
	}
}
