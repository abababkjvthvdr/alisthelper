namespace AListHelper;

public sealed class RecommendItem
{
	public string TmdbId { get; set; } = "";

	public string Title { get; set; } = "";

	public string Year { get; set; } = "";

	public string Type { get; set; } = "";

	public string Poster { get; set; } = "";

	public string Overview { get; set; } = "";

	public double Score { get; set; }

	public bool IsMovie { get; set; }

	public string MetaLine { get; set; } = "";
}
