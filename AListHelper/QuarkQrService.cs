using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AListHelper;

public sealed class QuarkQrService
{
	private QuarkQrLogin.Session? _latest;

	public async Task<QrSessionInfo> RequestAsync(CancellationToken ct = default(CancellationToken))
	{
		QuarkQrLogin.Session s = (_latest = await QuarkQrLogin.RequestTokenAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
		return new QrSessionInfo
		{
			QrContent = s.QrContent
		};
	}

	public async Task<QrPollInfo> PollAsync(QrSessionInfo session, CancellationToken ct = default(CancellationToken))
	{
		string token = _latest?.Token ?? "";
		if (string.IsNullOrEmpty(token) || (session != null && session.QrContent != _latest.QrContent && session.QrContent.Length > 0))
		{
			token = ExtractToken(session?.QrContent ?? _latest?.QrContent ?? "");
		}
		if (string.IsNullOrEmpty(token))
		{
			return new QrPollInfo
			{
				State = QrState.Expired
			};
		}
		var (status, ticket) = await QuarkQrLogin.PollAsync(token, ct).ConfigureAwait(continueOnCapturedContext: false);
		return new QrPollInfo
		{
			State = status switch
			{
				QuarkQrStatus.Expired => QrState.Expired, 
				QuarkQrStatus.Confirmed => QrState.Confirmed, 
				_ => QrState.Waiting, 
			},
			Ticket = (ticket ?? "")
		};
	}

	private static string ExtractToken(string content)
	{
		int num = content.IndexOf("token=", StringComparison.Ordinal);
		if (num < 0)
		{
			return "";
		}
		string text = content.Substring(num + 6);
		int num2 = text.IndexOf('&');
		return Uri.UnescapeDataString((num2 >= 0) ? text.Substring(0, num2) : text);
	}

	public async Task<QrCookieInfo> ExchangeAsync(string ticket, CancellationToken ct = default(CancellationToken))
	{
		var (cookie, uid) = await QuarkQrLogin.ExchangeCookieAsync(ticket, ct).ConfigureAwait(continueOnCapturedContext: false);
		return new QrCookieInfo
		{
			Cookie = cookie,
			Uid = uid
		};
	}

	public BitmapSource RenderQr(string content, int size)
	{
		size = Math.Max(120, size);
		QrMatrix qrMatrix = QrEncode(content ?? "");
		int size2 = qrMatrix.Size;
		int num = 4;
		int num2 = size2 + num * 2;
		int num3 = Math.Max(1, size / num2);
		int num4 = num2 * num3;
		int num5 = (num4 + 7) / 8 * 8 * 4;
		byte[] array = new byte[num5 * num4];
		for (int i = 0; i < array.Length; i += 4)
		{
			array[i] = byte.MaxValue;
			array[i + 1] = byte.MaxValue;
			array[i + 2] = byte.MaxValue;
			array[i + 3] = byte.MaxValue;
		}
		for (int j = 0; j < size2; j++)
		{
			for (int k = 0; k < size2; k++)
			{
				if (!qrMatrix[k, j])
				{
					continue;
				}
				for (int l = 0; l < num3; l++)
				{
					int num6 = (j + num) * num3 + l;
					for (int m = 0; m < num3; m++)
					{
						int num7 = ((k + num) * num3 + m) * 4;
						int num8 = num6 * num5 + num7;
						array[num8] = 17;
						array[num8 + 1] = 17;
						array[num8 + 2] = 17;
						array[num8 + 3] = byte.MaxValue;
					}
				}
			}
		}
		BitmapSource bitmapSource = BitmapSource.Create(num4, num4, 96.0, 96.0, PixelFormats.Bgra32, null, array, num5);
		bitmapSource.Freeze();
		return bitmapSource;
		static QrMatrix QrEncode(string text)
		{
			return QrCodec.Encode(text);
		}
	}
}
