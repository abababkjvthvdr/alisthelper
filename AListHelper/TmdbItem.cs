namespace AListHelper;

public sealed class TmdbItem
{
	public string Id { get; set; } = "";

	public string Name { get; set; } = "";

	public string OriginalName { get; set; } = "";

	public string Year { get; set; } = "";

	public string Poster { get; set; } = "";

	public string Overview { get; set; } = "";

	public string Kind { get; set; } = "tv";

	public string OriginalLanguage { get; set; } = "";

	public string OriginCountry { get; set; } = "";

	public double Rating { get; set; }

	public string Updated { get; set; } = "";

	public string TypeLabel => (Kind == "movie") ? "电影" : "剧集";

	public string FolderName => string.IsNullOrEmpty(Year) ? Name : (Name + " (" + Year + ")");

	public string SearchKey => string.IsNullOrEmpty(Id) ? Id : (Id + "-" + Kind);

	public string TitleLine => Name + (string.IsNullOrEmpty(Year) ? "" : (" (" + Year + ")"));

	public override string ToString()
	{
		return TitleLine;
	}
}
