using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace AListHelper;

public sealed class AppSettings
{
	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		Converters = 
		{
			(JsonConverter)new FlexibleStringConverter(),
			(JsonConverter)new FlexibleIntConverter(),
			(JsonConverter)new FlexibleBoolConverter()
		}
	};

	public const string DefaultTmdbKey = "";

	public const string DefaultBarkKey = "";

	public string QuarkCookie { get; set; } = "";

	public string QuarkUid { get; set; } = "";

	public string RootFid { get; set; } = "0";

	public string TmdbKey { get; set; } = "";

	public string TmdbLang { get; set; } = "zh-CN";

	public bool TmdbProxyDisabled { get; set; }

	public bool TmdbProxyEnabled { get; set; } = true;

	public string TmdbProxy { get; set; } = "";

	public int Port { get; set; } = 5244;

	/// <summary>息屏后保持系统运行，避免局域网设备断连（不阻止屏幕关闭省电）。默认开启。</summary>
	public bool KeepAwakeForLan { get; set; } = true;

	/// <summary>强力模式：连屏幕也不关闭（ES_DISPLAY_REQUIRED），彻底杜绝 Modern Standby 息屏断连。默认关闭。</summary>
	public bool KeepScreenOnForLan { get; set; } = false;

	public string AdminUser { get; set; } = "admin";

	public string AdminPass { get; set; } = "admin";

	public string LastKnownAdminUsername { get; set; } = "admin";

	public string LastKnownAdminPassword { get; set; } = "admin";

	public string KnownAdminHash { get; set; } = "";

	public string SelectedKernel { get; set; } = "openlist";

	public string KernelPath { get; set; } = "";

	public bool UserPickedKernel { get; set; }

	public string BuiltinAlistPath { get; set; } = "";

	public bool HasCustomAdminPassword { get; set; }

	public string InstalledAlistVersion { get; set; } = "";

	public string InstalledOpenListVersion { get; set; } = "";

	public DateTime? VersionsSavedAt { get; set; }

	public DateTime? LastKernelCheckAt { get; set; }

	public string BuiltinOpenListPath { get; set; } = "";

	public string DataDir { get; set; } = "";

	public bool AutoStartServer { get; set; } = false;

	public bool LaunchAtLogin { get; set; }

	public bool MinimizeToTrayOnClose { get; set; } = true;

	public string BindAddress { get; set; } = "0.0.0.0";

	public string ExtraArguments { get; set; } = "";

	public bool AiEnabled { get; set; }

	public string AiBaseUrl { get; set; } = "https://aizfz.xyz/v1";

	public string AiModel { get; set; } = "deepseek-v4.1-flash";

	public string AiKey { get; set; } = "";

	public string RenameRoot { get; set; } = "";

	public bool SkipArchives { get; set; } = true;

	public string[] RenameRoots { get; set; } = Array.Empty<string>();

	public string[] BarkKeys { get; set; } = new string[1] { "" };

	public string[] PatrolTimes { get; set; } = new string[10] { "08:00", "10:00", "12:00", "14:00", "16:00", "18:00", "20:00", "21:00", "22:00", "23:00" };

	public bool PatrolEnabled { get; set; }

	public bool RenameTogetherWithPatrol { get; set; } = true;

	public DateTime? LastPatrolAt { get; set; }

	public bool PatrolRunOnStartup { get; set; } = true;

	public bool PatrolManualOnly { get; set; }

	public string[] RenameTimes { get; set; } = Array.Empty<string>();

	public List<TimedRenameJob> RenameJobs { get; set; } = new List<TimedRenameJob>();

	public Dictionary<string, string> RenameDoneMap { get; set; } = new Dictionary<string, string>();

	public int MinVideoMB { get; set; } = 300;

	public bool SkipArchivesResourceCenter { get; set; } = true;

	public int MaxAttempts { get; set; } = 8;

	public string TvRootFolder { get; set; } = "剧集";

	public string MovieRootFolder { get; set; } = "电影";

	public string LibraryPrefix { get; set; } = "";

	public string SearchSitesJson { get; set; } = "";

	public List<SiteConfig> SearchSites { get; set; } = new List<SiteConfig>();

	public List<string> RecentKeywords { get; set; } = new List<string>();

	public Dictionary<string, string> TmdbKindCache { get; set; } = new Dictionary<string, string>();

	public Dictionary<string, string> TitleRename { get; set; } = new Dictionary<string, string>();

	public Dictionary<string, string> LastShareUrl { get; set; } = new Dictionary<string, string>();

	public List<WatchItem> Watches { get; set; } = new List<WatchItem>();

	public List<ManualShare> ManualShares { get; set; } = new List<ManualShare>();

	public List<TransferRecord> History { get; set; } = new List<TransferRecord>();

	[JsonIgnore]
	public string Snapshot { get; internal set; } = "";

	[JsonIgnore]
	public bool Dirty { get; internal set; }

	public static string Dir
	{
		get
		{
			string text = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			if (string.IsNullOrWhiteSpace(text))
			{
				text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
			}
			string text2 = Path.Combine(text, "AListHelper");
			try
			{
				Directory.CreateDirectory(text2);
			}
			catch (Exception ex)
			{
				Log.Warn("配置目录不可写，改用临时目录：" + ex.Message);
				text2 = Path.Combine(Path.GetTempPath(), "AListHelper");
				try
				{
					Directory.CreateDirectory(text2);
				}
				catch
				{
				}
			}
			return text2;
		}
	}

	public static string FilePath => Path.Combine(Dir, "settings.json");

	public string DavBaseUrl => $"http://127.0.0.1:{EffectivePort}/dav/";

	public int EffectivePort => (Port <= 0 || Port > 65535) ? 5244 : Port;

	public bool PortIsLegacyDefault => Port == 5245;

	public string EffectiveAdminUser => string.IsNullOrWhiteSpace(LastKnownAdminUsername) ? "admin" : LastKnownAdminUsername;

	public string EffectiveAdminPass => LastKnownAdminPassword ?? "";

	public string TvCategoryPath => JoinLibrary(MediaFolder.Tv.FolderName(this));

	public string MovieCategoryPath => JoinLibrary(MediaFolder.Movie.FolderName(this));

	public int EffectiveMinVideoMB => (MinVideoMB >= 0) ? MinVideoMB : 0;

	public string DavPath => "/dav";

	public string LogDir => Dir;

	public static JsonSerializerOptions JsonOptions => Options;

	public List<TimedRenameJob> EffectiveRenameJobs()
	{
		if (RenameJobs != null && RenameJobs.Count > 0)
		{
			return RenameJobs;
		}
		List<TimedRenameJob> list = new List<TimedRenameJob>();
		string time = (RenameTimes ?? Array.Empty<string>()).FirstOrDefault((string t) => !string.IsNullOrWhiteSpace(t)) ?? "03:30";
		string[] array = RenameRoots ?? Array.Empty<string>();
		foreach (string text in array)
		{
			if (!string.IsNullOrWhiteSpace(text))
			{
				list.Add(new TimedRenameJob
				{
					Root = text,
					MovieMode = (text.Contains("电影", StringComparison.OrdinalIgnoreCase) || text.Contains("movie", StringComparison.OrdinalIgnoreCase)),
					Time = time
				});
			}
		}
		return list;
	}

	public bool? RenameModeForPath(string? davPath)
	{
		if (string.IsNullOrWhiteSpace(davPath))
		{
			return null;
		}
		string text = davPath.TrimEnd('/');
		if (text.Length == 0)
		{
			return null;
		}
		TimedRenameJob timedRenameJob = null;
		foreach (TimedRenameJob item in EffectiveRenameJobs())
		{
			string text2 = (item.Root ?? "").TrimEnd('/');
			if (text2.Length != 0 && (text.Equals(text2, StringComparison.OrdinalIgnoreCase) || text.StartsWith(text2 + "/", StringComparison.OrdinalIgnoreCase)) && (timedRenameJob == null || text2.Length > timedRenameJob.Root.TrimEnd('/').Length))
			{
				timedRenameJob = item;
			}
		}
		return timedRenameJob?.MovieMode;
	}

	public void SaveRenameJobs(List<TimedRenameJob> jobs)
	{
		RenameJobs = (jobs ?? new List<TimedRenameJob>()).Where((TimedRenameJob j) => !string.IsNullOrWhiteSpace(j.Root)).ToList();
		RenameRoots = RenameJobs.Select((TimedRenameJob j) => j.Root).ToArray();
		RenameTimes = (from j in RenameJobs
			select j.Time into t
			where !string.IsNullOrWhiteSpace(t)
			select t).Distinct().ToArray();
		SettingsStore.Save();
	}

	public bool RenameDoneToday(string root)
	{
		string value;
		return RenameDoneMap != null && RenameDoneMap.TryGetValue(root ?? "", out value) && value == DateTime.Now.ToString("yyyy-MM-dd");
	}

	public void MarkRenameDone(string root)
	{
		if (RenameDoneMap == null)
		{
			Dictionary<string, string> dictionary = (RenameDoneMap = new Dictionary<string, string>());
		}
		RenameDoneMap[root ?? ""] = DateTime.Now.ToString("yyyy-MM-dd");
	}

	internal void MarkClean()
	{
		try
		{
			Snapshot = Serialize();
		}
		catch
		{
		}
		Dirty = false;
	}

	private string JoinLibrary(string name)
	{
		string text = NormalizePrefix(LibraryPrefix);
		return text + "/" + name.Trim('/');
	}

	private static string NormalizePrefix(string raw)
	{
		string text = (raw ?? "").Trim();
		if (text.StartsWith("/dav", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(4);
		}
		text = text.Trim('/');
		return (text.Length == 0) ? "" : ("/" + text);
	}

	public static AppSettings Load()
	{
		string filePath = FilePath;
		try
		{
			if (File.Exists(filePath))
			{
				string text = File.ReadAllText(filePath).Trim();
				if (text.Length > 0)
				{
					AppSettings appSettings = Deserialize(text);
					appSettings.Normalize();
					return appSettings;
				}
			}
		}
		catch (Exception ex)
		{
			Log.Warn("读取配置失败：" + ex.Message);
			try
			{
				File.Copy(filePath, filePath + ".bad", overwrite: true);
			}
			catch
			{
			}
			try
			{
				string path = filePath + ".bak";
				if (File.Exists(path))
				{
					AppSettings appSettings2 = Deserialize(File.ReadAllText(path));
					appSettings2.Normalize();
					Log.Write("已从配置备份 settings.json.bak 恢复");
					return appSettings2;
				}
			}
			catch (Exception ex2)
			{
				Log.Warn("读取配置备份也失败：" + ex2.Message);
			}
		}
		AppSettings appSettings3 = new AppSettings();
		appSettings3.Normalize();
		return appSettings3;
	}

	public static AppSettings Deserialize(string text)
	{
		JsonObject jsonObject;
		try
		{
			JsonDocumentOptions documentOptions = new JsonDocumentOptions
			{
				AllowTrailingCommas = true,
				CommentHandling = JsonCommentHandling.Skip
			};
			jsonObject = (JsonNode.Parse(text, null, documentOptions) as JsonObject) ?? new JsonObject();
		}
		catch (Exception ex)
		{
			Log.Warn("配置文件不是合法 JSON，已忽略：" + ex.Message);
			try
			{
				File.Copy(FilePath, FilePath + ".bad-" + DateTime.Now.ToString("yyyyMMddHHmmss"), overwrite: true);
			}
			catch
			{
			}
			AppSettings appSettings = new AppSettings();
			appSettings.Normalize();
			return appSettings;
		}
		Migrate(jsonObject);
		try
		{
			return jsonObject.Deserialize<AppSettings>(Options) ?? new AppSettings();
		}
		catch (Exception ex2)
		{
			Log.Warn("配置里有字段读不懂，逐个去掉重试：" + ex2.Message);
		}
		AppSettings appSettings2 = new AppSettings();
		PropertyInfo[] properties = typeof(AppSettings).GetProperties(BindingFlags.Instance | BindingFlags.Public);
		foreach (PropertyInfo propertyInfo in properties)
		{
			if (propertyInfo.SetMethod == null || propertyInfo.GetCustomAttributes(typeof(JsonIgnoreAttribute), inherit: true).Length != 0 || !jsonObject.TryGetPropertyValue(propertyInfo.Name, out JsonNode jsonNode) || jsonNode == null)
			{
				continue;
			}
			try
			{
				object obj2 = jsonNode.Deserialize(propertyInfo.PropertyType, Options);
				if (obj2 != null)
				{
					propertyInfo.SetValue(appSettings2, obj2);
				}
			}
			catch
			{
				Log.Warn("配置字段 " + propertyInfo.Name + " 读不懂，已用默认值");
			}
		}
		return appSettings2;
	}

	private static void Migrate(JsonObject root)
	{
		Keep("RootFid", new string[1] { "rootFid" });
		Keep("PatrolEnabled", new string[1] { "watchEnabled" });
		Keep("PatrolTimes", new string[2] { "dailyTimes", "watchTimes" });
		Keep("PatrolRunOnStartup", new string[1] { "runOnStartup" });
		Keep("AiEnabled", new string[1] { "aiEnabled" });
		Keep("AiBaseUrl", new string[1] { "aiBaseURL" });
		Keep("AiKey", new string[1] { "aiApiKey" });
		Keep("MaxAttempts", new string[1] { "maxAttempts" });
		Keep("RecentKeywords", new string[1] { "recentKeywords" });
		Keep("TmdbKindCache", new string[1] { "tmdbKindCache" });
		Keep("History", new string[1] { "history" });
		Keep("KernelPath", new string[3] { "AListExecutablePath", "OpenListExecutablePath", "selectedExecutablePath" });
		Keep("SelectedKernel", new string[1] { "selectedKernel" });
		if (Get("Port") is JsonValue jsonValue && jsonValue.TryGetValue<string>(out string value))
		{
			if (int.TryParse(value, out var result) && result > 0)
			{
				root["Port"] = result;
			}
			else
			{
				root.Remove("Port");
			}
		}
		if (!(root["Watches"] is JsonArray jsonArray))
		{
			return;
		}
		foreach (JsonNode item in jsonArray)
		{
			if (item is JsonObject jsonObject)
			{
				if (jsonObject["Folder"] is JsonValue jsonValue2 && jsonValue2.TryGetValue<string>(out string value2))
				{
					jsonObject["Folder"] = MediaFolder.FromStored(value2).RawValue;
				}
				if (jsonObject["Keyword"] == null && jsonObject["TitleKeyword"] != null)
				{
					jsonObject["Keyword"] = jsonObject["TitleKeyword"].DeepClone();
				}
				if (jsonObject["LastEpisode"] == null && jsonObject["MaxSeen"] is JsonValue jsonValue3 && jsonValue3.TryGetValue<int>(out var value3) && value3 > 0)
				{
					jsonObject["LastEpisode"] = value3.ToString();
				}
			}
		}
		JsonNode? Get(string name)
		{
			JsonNode jsonNode;
			return root.TryGetPropertyValue(name, out jsonNode) ? jsonNode : null;
		}
		void Keep(string target, params string[] legacy)
		{
			if (Get(target) == null)
			{
				foreach (string name in legacy)
				{
					JsonNode jsonNode = Get(name);
					if (jsonNode != null)
					{
						root[target] = jsonNode.DeepClone();
						break;
					}
				}
			}
		}
	}

	public void Normalize()
	{
		if (Port == 5245)
		{
			Port = 5244;
		}
		if (Watches == null)
		{
			List<WatchItem> list = (Watches = new List<WatchItem>());
		}
		if (ManualShares == null)
		{
			List<ManualShare> list3 = (ManualShares = new List<ManualShare>());
		}
		if (History == null)
		{
			List<TransferRecord> list5 = (History = new List<TransferRecord>());
		}
		if (BarkKeys == null)
		{
			string[] array = (BarkKeys = Array.Empty<string>());
		}
		PatrolTimes = (PatrolTimes ?? Array.Empty<string>()).Where((string t) => !string.IsNullOrWhiteSpace(t)).ToArray();
		if (PatrolTimes.Length == 0)
		{
			PatrolTimes = new string[2] { "10:00", "20:00" };
		}
		RenameRoots = (from r in RenameRoots ?? Array.Empty<string>()
			where !string.IsNullOrWhiteSpace(r)
			where !r.Contains("Mediary Scout", StringComparison.OrdinalIgnoreCase)
			select r).ToArray();
		if (RenameRoot.Contains("Mediary Scout", StringComparison.OrdinalIgnoreCase))
		{
			RenameRoot = "";
		}
		if (RenameRoot.Length > 0 && !RenameRoots.Contains(RenameRoot))
		{
			RenameRoots = RenameRoots.Append(RenameRoot).ToArray();
		}
		if (RenameJobs == null)
		{
			List<TimedRenameJob> list7 = (RenameJobs = new List<TimedRenameJob>());
		}
		RenameJobs = RenameJobs.Where((TimedRenameJob j) => j != null && !string.IsNullOrWhiteSpace(j.Root)).ToList();
		if (RenameJobs.Count > 0)
		{
			RenameRoots = RenameJobs.Select((TimedRenameJob j) => j.Root).Distinct().ToArray();
			RenameTimes = (from j in RenameJobs
				select j.Time into t
				where !string.IsNullOrWhiteSpace(t)
				select t).Distinct().ToArray();
		}
		if (RenameTimes == null)
		{
			string[] array = (RenameTimes = Array.Empty<string>());
		}
		if (RenameDoneMap == null)
		{
			Dictionary<string, string> dictionary = (RenameDoneMap = new Dictionary<string, string>());
		}
		if (SearchSites == null)
		{
			List<SiteConfig> list9 = (SearchSites = new List<SiteConfig>());
		}
		if (RecentKeywords == null)
		{
			List<string> list11 = (RecentKeywords = new List<string>());
		}
		if (TmdbKindCache == null)
		{
			Dictionary<string, string> dictionary = (TmdbKindCache = new Dictionary<string, string>());
		}
		if (TitleRename == null)
		{
			Dictionary<string, string> dictionary = (TitleRename = new Dictionary<string, string>());
		}
		if (LastShareUrl == null)
		{
			Dictionary<string, string> dictionary = (LastShareUrl = new Dictionary<string, string>());
		}
		if (string.IsNullOrWhiteSpace(TvRootFolder))
		{
			TvRootFolder = "剧集";
		}
		if (string.IsNullOrWhiteSpace(MovieRootFolder))
		{
			MovieRootFolder = "电影";
		}
		if (string.IsNullOrWhiteSpace(SelectedKernel))
		{
			SelectedKernel = "openlist";
		}
		if (string.IsNullOrWhiteSpace(LastKnownAdminUsername) && !string.IsNullOrWhiteSpace(AdminUser))
		{
			LastKnownAdminUsername = AdminUser;
		}
		if (string.IsNullOrWhiteSpace(LastKnownAdminPassword) && !string.IsNullOrWhiteSpace(AdminPass) && !string.Equals(AdminPass, "admin", StringComparison.OrdinalIgnoreCase))
		{
			LastKnownAdminPassword = AdminPass;
		}
		AdminUser = "";
		AdminPass = "";
		foreach (WatchItem watch in Watches)
		{
			watch.Folder = MediaFolder.FromStored(watch.Folder ?? "").RawValue;
		}
		foreach (ManualShare manualShare in ManualShares)
		{
			manualShare.FolderRaw = MediaFolder.FromStored(manualShare.FolderRaw ?? "").RawValue;
		}
	}

	public string Serialize()
	{
		return JsonSerializer.Serialize(this, Options);
	}

	public static AppSettings LoadFrom(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return new AppSettings();
			}
			AppSettings appSettings = Deserialize(File.ReadAllText(path));
			appSettings.Normalize();
			return appSettings;
		}
		catch (Exception ex)
		{
			Log.Warn("读取配置文件失败：" + ex.Message);
			return new AppSettings();
		}
	}

	public void SaveTo(string path)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.WriteAllText(path, Serialize());
		}
		catch (Exception ex)
		{
			Log.Warn("写配置文件失败：" + ex.Message);
		}
	}

	public void Save()
	{
		try
		{
			string text = Serialize();
			string text2 = FilePath + ".tmp";
			File.WriteAllText(text2, text);
			string text3 = FilePath + ".bak";
			if (File.Exists(FilePath))
			{
				try
				{
					string text4 = text3 + ".new";
					File.WriteAllText(text4, File.ReadAllText(FilePath));
					File.Move(text4, text3, overwrite: true);
				}
				catch (Exception ex)
				{
					Log.Warn("保存配置前备份失败：" + ex.Message);
				}
			}
			File.Move(text2, FilePath, overwrite: true);
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
			Snapshot = text;
			Dirty = false;
		}
		catch (Exception ex2)
		{
			Log.Warn("保存配置失败：" + ex2.Message);
		}
	}
}
