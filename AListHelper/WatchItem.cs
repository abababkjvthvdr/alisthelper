using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AListHelper;

public sealed class WatchItem
{
	public string Id { get; set; } = Guid.NewGuid().ToString("N");

	public string Title { get; set; } = "";

	public string Keyword { get; set; } = "";

	public string Folder { get; set; } = "剧集";

	public string LastEpisode { get; set; } = "";

	public DateTime CheckedAt { get; set; } = DateTime.MinValue;

	public string Poster { get; set; } = "";

	public int MaxSeen { get; set; }

	public string LastError { get; set; } = "";

	public List<string> SeenUrls { get; set; } = new List<string>();

	public List<string> DeadUrls { get; set; } = new List<string>();

	public bool Enabled { get; set; } = true;

	public bool IsMovie { get; set; }

	public bool FolderWasLearned { get; set; }

	public string? PickMode { get; set; }

	public string? PickText { get; set; }

	public int PickSeason { get; set; }

	public EpisodePick? Pick
	{
		get
		{
			if (string.IsNullOrWhiteSpace(PickMode) || !Enum.TryParse<EpisodePick.Mode>(PickMode, ignoreCase: true, out var _))
			{
				return (PickSeason > 0) ? new EpisodePick
				{
					Picked = EpisodePick.Mode.All,
					Season = PickSeason
				} : null;
			}
			Enum.TryParse<EpisodePick.Mode>(PickMode, ignoreCase: true, out var result2);
			if (result2 == EpisodePick.Mode.All)
			{
				return (PickSeason > 0) ? new EpisodePick
				{
					Picked = EpisodePick.Mode.All,
					Season = PickSeason
				} : null;
			}
			EpisodePick episodePick = EpisodePick.Parse(result2, PickText);
			if (episodePick != null)
			{
				episodePick.Season = PickSeason;
			}
			return episodePick;
		}
	}

	public int? WatchedFrom { get; set; }

	public int? WatchedTo { get; set; }

	public bool WatchedEnabled { get; set; }

	public int? WatchedSeason { get; set; }

	public string WatchedPartsText { get; set; } = "";

	public bool ManualLinkOwned { get; set; }

	[JsonIgnore]
	public bool IsMovieEffective => FolderWasLearned ? IsMovie : AListHelper.MediaFolder.FromStored(Folder).IsMovie;

	[JsonIgnore]
	public MediaFolder MediaFolder
	{
		get
		{
			MediaFolder result;
			if (FolderWasLearned)
			{
				result = (IsMovie ? AListHelper.MediaFolder.Movie : AListHelper.MediaFolder.Tv);
			}
			else
			{
				result = AListHelper.MediaFolder.FromStored(Folder);
			}
			return result;
		}
	}

	[JsonIgnore]
	public (int Lo, int Hi)? WatchedRange => WatchedRangeHelper.Compute(WatchedEnabled, WatchedFrom, WatchedTo);

	[JsonIgnore]
	public string WatchedText => WatchedRangeHelper.Text(WatchedEnabled, WatchedFrom, WatchedTo, WatchedSeason);

	[JsonIgnore]
	public string LastEpisodeText
	{
		get
		{
			string result;
			if (string.IsNullOrEmpty(LastEpisode))
			{
				result = ((MaxSeen > 0) ? $"第 {MaxSeen} 集" : "还没转存过");
			}
			else
			{
				result = "第 " + LastEpisode + " 集";
			}
			return result;
		}
	}

	public WatchItem Copy()
	{
		WatchItem watchItem = (WatchItem)MemberwiseClone();
		watchItem.SeenUrls = new List<string>(SeenUrls ?? new List<string>());
		watchItem.DeadUrls = new List<string>(DeadUrls ?? new List<string>());
		return watchItem;
	}
}
