using System.Collections.Generic;

namespace AListHelper;

public sealed class TmdbDetailInfo
{
	public string Overview { get; set; } = "";

	public int TotalEpisodes { get; set; }

	public List<string> Cast { get; set; } = new List<string>();
}
