using System;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public sealed class QrLoginSession
{
	private readonly QuarkQrLogin.Session _session;

	public string Token => _session.Token;

	public string QrContent => _session.QrContent;

	public int IntervalSeconds => 2;

	public DateTime CreatedAt => _session.CreatedAt;

	internal QrLoginSession(QuarkQrLogin.Session session)
	{
		_session = session;
	}

	public Task<(QuarkQrStatus Status, string Ticket)> PollAsync(CancellationToken ct = default(CancellationToken))
	{
		return QuarkQrLogin.PollAsync(_session.Token, ct);
	}

	public async Task<QuarkLoginResult> WaitForLoginAsync(IProgress<QuarkQrStatus>? status = null, bool autoSave = true, CancellationToken ct = default(CancellationToken))
	{
		DateTime deadline = DateTime.UtcNow.AddMinutes(3.0);
		try
		{
			while (DateTime.UtcNow < deadline)
			{
				ct.ThrowIfCancellationRequested();
				var (st, ticket) = await QuarkQrLogin.PollAsync(_session.Token, ct).ConfigureAwait(continueOnCapturedContext: false);
				status?.Report((st == QuarkQrStatus.Confirmed) ? QuarkQrStatus.Confirmed : st);
				switch (st)
				{
				case QuarkQrStatus.Expired:
					return new QuarkLoginResult
					{
						Ok = false,
						Message = "二维码已过期，请重新获取"
					};
				case QuarkQrStatus.Confirmed:
					var (cookie, uid) = await QuarkQrLogin.ExchangeCookieAsync(ticket, ct).ConfigureAwait(continueOnCapturedContext: false);
					if (autoSave)
					{
						ResourceStore.Shared.SetQuark(cookie, uid);
					}
					return new QuarkLoginResult
					{
						Ok = true,
						Cookie = cookie,
						Uid = uid,
						Message = "登录成功"
					};
				default:
					await Task.Delay(TimeSpan.FromSeconds(IntervalSeconds), ct).ConfigureAwait(continueOnCapturedContext: false);
					break;
				}
			}
			return new QuarkLoginResult
			{
				Ok = false,
				Message = "扫码超时，请重试"
			};
		}
		catch (OperationCanceledException)
		{
			return new QuarkLoginResult
			{
				Ok = false,
				Message = "已取消"
			};
		}
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			Log.Warn("夸克扫码登录失败：" + ex3.Message);
			return new QuarkLoginResult
			{
				Ok = false,
				Message = ex3.Message
			};
		}
	}
}
