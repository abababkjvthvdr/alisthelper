using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class SearchSites
{
	private static readonly object _gate = new object();

	private static List<SiteRow>? _rows;

	private static AppSettings Cfg => AppServices.Settings;

	private static List<SiteRow> Rows
	{
		get
		{
			lock (_gate)
			{
				if (_rows == null)
				{
					LoadCore();
				}
				return _rows;
			}
		}
	}

	public static int SiteCount => Enumerable.Count(Sites, (SiteRow s) => s.Enabled);

	public static List<SiteRow> Sites
	{
		get
		{
			lock (_gate)
			{
				return Rows.ToList();
			}
		}
	}

	public static void Reload()
	{
		lock (_gate)
		{
			LoadCore();
		}
	}

	private static void LoadCore()
	{
		_rows = new List<SiteRow>();
		List<SiteConfig> source = (Cfg.SearchSites ?? new List<SiteConfig>()).Where((SiteConfig s) => !string.IsNullOrWhiteSpace(s.Key)).ToList();
		List<SiteConfig> defaults = ResourceSearch.DefaultSites();
		foreach (SiteConfig d in defaults)
		{
			SiteConfig siteConfig = source.FirstOrDefault((SiteConfig s) => s.Key == d.Key);
			_rows.Add(new SiteRow
			{
				Name = (siteConfig?.Name ?? d.Name),
				Url = d.Url.Replace("{kw}", "{kw}"),
				Template = (d.PostBody?.Replace("\"", "").Replace("{", "").Replace("}", "")
					.Replace("kw", "关键词") ?? d.Url),
				TelegramChannel = d.TelegramChannel,
				Enabled = (siteConfig?.Enabled ?? true),
				IsBuiltin = true,
				Key = d.Key
			});
		}
		foreach (SiteConfig item in source.Where((SiteConfig s) => defaults.All((SiteConfig siteConfig2) => siteConfig2.Key != s.Key)))
		{
			_rows.Add(new SiteRow
			{
				Name = item.Name,
				Url = item.Url,
				Template = (item.PostBody ?? item.Url),
				TelegramChannel = item.TelegramChannel,
				Enabled = item.Enabled,
				IsBuiltin = false,
				Key = item.Key
			});
		}
	}

	public static Task<List<SearchResult>> SearchAllAsync(string keyword, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		return ResourceSearch.SearchAsync(keyword, EnabledSitesCore(), ct, progress);
	}

	public static void AddSite(string name, string template)
	{
		string text = (name ?? "").Trim();
		string text2 = (template ?? "").Trim();
		if (text.Length != 0 && text2.Length != 0)
		{
			string key = "custom-" + Guid.NewGuid().ToString("N").Substring(0, 8);
			lock (_gate)
			{
				Rows.Add(new SiteRow
				{
					Name = text,
					Url = text2,
					Template = text2,
					Enabled = true,
					IsBuiltin = false,
					Key = key
				});
			}
			SaveSites();
		}
	}

	public static void RemoveSite(SiteRow site)
	{
		if (site == null)
		{
			return;
		}
		lock (_gate)
		{
			Rows.RemoveAll((SiteRow r) => !r.IsBuiltin && (r.Key == site.Key || (r.Name == site.Name && r.Url == site.Url)));
		}
		SaveSites();
	}

	public static void SaveSites()
	{
		List<SiteConfig> searchSites;
		lock (_gate)
		{
			searchSites = Rows.Select((SiteRow r) =>
			{
				bool flag = !string.IsNullOrEmpty(r.TelegramChannel) || (r.Name ?? "").StartsWith("TG", StringComparison.OrdinalIgnoreCase) || (r.Url ?? "").Contains("t.me");
				return new SiteConfig
				{
					Key = (string.IsNullOrWhiteSpace(r.Key) ? ("custom-" + Guid.NewGuid().ToString("N").Substring(0, 8)) : r.Key),
					Name = (r.Name ?? ""),
					Url = (r.Url ?? ""),
					Parser = (flag ? "telegram" : GuessParser(r.Url)),
					TelegramChannel = (r.TelegramChannel ?? ""),
					PostBody = ((r.Key == "pansou") ? "{\"kw\":\"{kw}\",\"res\":\"all\"}" : ""),
					Enabled = r.Enabled
				};
			}).ToList();
		}
		Cfg.SearchSites = searchSites;
		Cfg.Save();
	}

	private static string GuessParser(string? url)
	{
		string text = (url ?? "").ToLowerInvariant();
		if (text.Contains("t.me"))
		{
			return "telegram";
		}
		if (text.Contains("pansou") || text.Contains("252035"))
		{
			return "pansou";
		}
		if (text.Contains("pan.l9"))
		{
			return "l9";
		}
		if (text.Contains("pansearch"))
		{
			return "pansearch";
		}
		return "standard";
	}

	public static List<SiteConfig> EnabledSites()
	{
		return EnabledSitesCore();
	}

	private static List<SiteConfig> EnabledSitesCore()
	{
		return (from s in Sites
			where s.Enabled
			select new SiteConfig
			{
				Key = s.Key,
				Name = s.Name,
				Url = s.Url,
				PostBody = ((s.Key == "pansou") ? "{\"kw\":\"{kw}\",\"res\":\"all\"}" : ""),
				Parser = GuessParser(s.Url),
				TelegramChannel = s.TelegramChannel,
				Enabled = true
			}).ToList();
	}
}
