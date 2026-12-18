namespace AListHelper;

public sealed class KernelDetectedInfo
{
	public string Username { get; set; } = "";

	public string Version { get; set; } = "";

	public string Hint { get; set; } = "AList/OpenList 通常只保存密码哈希，不能读取明文密码。";

	public string PasswordHash { get; set; } = "";

	public int UserCount { get; set; }

	public long Role { get; set; }

	public bool Disabled { get; set; }
}
