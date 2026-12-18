using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class JudgeService
{
	private readonly AppSettings _cfg;

	public string? LastFailure => SemanticJudge.LastChatFailure ?? SemanticJudge.LastModelsFailure;

	public bool IsCoolingDown => SemanticJudge.IsCoolingDown;

	public JudgeService(AppSettings cfg)
	{
		_cfg = cfg;
	}

	public async Task<List<string>> ListModelsAsync(string baseUrl, string key)
	{
		List<string> models = await SemanticJudge.ListModelsAsync(baseUrl, key).ConfigureAwait(continueOnCapturedContext: false);
		if (models != null)
		{
			return models;
		}
		Log.Warn("读取模型列表失败：" + SemanticJudge.LastModelsFailure);
		return new List<string>();
	}

	public async Task<string> TestAsync()
	{
		SemanticJudge.Config cfg = SemanticJudge.Config.Load();
		if (cfg == null)
		{
			return "❌ AI 判定没开启，或接口地址 / 模型名 / 密钥没填完整";
		}
		try
		{
			(bool Ok, string Message) r = await SemanticJudge.VerifyAsync(cfg).ConfigureAwait(continueOnCapturedContext: false);
			return r.Ok ? ("✅ " + r.Message) : ("❌ 测试失败：" + r.Message);
		}
		catch (Exception ex)
		{
			return "❌ 测试失败：" + ex.Message;
		}
	}
}
