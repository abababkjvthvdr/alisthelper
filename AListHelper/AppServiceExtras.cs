using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class AppServiceExtras
{
	private static QuarkQrService? _qr;

	public static QuarkQrService QuarkQr => _qr ?? (_qr = new QuarkQrService());

	public static void RestartServer()
	{
		Task.Run(async () =>
		{
			try
			{
				AppServices.ToastMessage((await AppServices.AList.RestartAsync().ConfigureAwait(continueOnCapturedContext: false)) ? "内核已重启" : ("内核重启失败：" + (AppServices.AList.LastError ?? "未知原因")));
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				Log.Error("重启内核失败：" + ex2);
				AppServices.ToastMessage("内核重启失败：" + ex2.Message);
			}
		});
	}

	public static async Task<(int Count, string Message)> TestSiteAsync(SiteConfig site, string keyword = "仙逆", CancellationToken ct = default(CancellationToken))
	{
		try
		{
			List<SearchResult> list = await ResourceSearch.SearchSiteAsync(site, keyword, ct).ConfigureAwait(continueOnCapturedContext: false);
			int quark = Enumerable.Count(list, (SearchResult r) => r.IsQuark);
			return (Count: quark, Message: (quark > 0) ? $"可用：{keyword} 搜到 {quark} 条夸克链接" : $"接口能连上，但没搜到夸克链接（共 {list.Count} 条其它网盘）");
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			return (Count: 0, Message: "失败：" + ex2.Message);
		}
	}

	public static Task<List<HotItem>> BilibiliRankAsync(int page = 1, CancellationToken ct = default(CancellationToken))
	{
		return RecommendationsFetcher.BilibiliGuochuangAsync(page, ct);
	}

	public static async Task<string> CheckRankHealthAsync(CancellationToken ct = default(CancellationToken))
	{
		List<RankHealth.Report> reports = await RankHealth.CheckAllAsync(announce: false, ct).ConfigureAwait(continueOnCapturedContext: false);
		if (reports.Count == 0)
		{
			return "没有可检测的数据源";
		}
		return string.Join("\n", reports.Select((RankHealth.Report r) => r.Ok ? $"✅ {r.Name}：{r.Count} 条" : ("❌ " + r.Name + "：" + r.Message)));
	}

	public static async Task<string> PushDailyReportAsync()
	{
		string text = DailyReport.Summary();
		try
		{
			await DailyReport.PushSummaryAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			return "推送失败：" + ex2.Message;
		}
		return "已推送：\n" + text;
	}

	public static async Task<TransferOutcome> QuickImportAsync(string title, string url, MediaFolder folder, IProgress<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		var (item, error) = AppServices.Store.AddManualShare(title, url, folder);
		if (item == null)
		{
			return new TransferOutcome
			{
				Ok = false,
				Message = (error ?? "添加失败")
			};
		}
		return await AppServices.Transfer.ImportManualAsync(item, null, progress, ct).ConfigureAwait(continueOnCapturedContext: false);
	}
}
