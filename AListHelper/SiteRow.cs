namespace AListHelper;

public sealed class SiteRow
{
	public string Key { get; set; } = "";

	public string Name { get; set; } = "";

	public string Url { get; set; } = "";

	public string Template { get; set; } = "";

	public string TelegramChannel { get; set; } = "";

	public bool Enabled { get; set; } = true;

	public bool IsBuiltin { get; set; }
}
