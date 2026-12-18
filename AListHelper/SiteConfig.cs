namespace AListHelper;

public sealed class SiteConfig
{
	public string Key { get; set; } = "";

	public string Name { get; set; } = "";

	public string Url { get; set; } = "";

	public string PostBody { get; set; } = "";

	public string Parser { get; set; } = "standard";

	public string TelegramChannel { get; set; } = "";

	public bool Enabled { get; set; } = true;

	public SiteConfig Clone()
	{
		return new SiteConfig
		{
			Key = Key,
			Name = Name,
			Url = Url,
			PostBody = PostBody,
			Parser = Parser,
			TelegramChannel = TelegramChannel,
			Enabled = Enabled
		};
	}
}
