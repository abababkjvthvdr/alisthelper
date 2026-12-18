using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class QuarkQrLogin
{
	public sealed class Session
	{
		public string Token { get; init; } = "";

		public string QrContent { get; init; } = "";

		public DateTime CreatedAt { get; init; } = DateTime.Now;

		public string ClientId { get; init; } = "532";
	}

	public const string ClientId = "532";

	public const string CasBase = "https://uop.quark.cn/cas/ajax";

	public const string AccountInfoBase = "https://pan.quark.cn/account/info";

	public static readonly string[] AllowedHosts = new string[3] { "pan.quark.cn", "quark.cn", "uop.quark.cn" };

	public const int CasOk = 2000000;

	public static async Task<Session> RequestTokenAsync(CancellationToken ct = default(CancellationToken))
	{
		string rid = Guid.NewGuid().ToString();
		using HttpRequestMessage req = new HttpRequestMessage(requestUri: "https://uop.quark.cn/cas/ajax/getTokenForQrcodeLogin?" + $"client_id={"532"}&v=1.2&request_id={rid}&uc_param_str=", method: HttpMethod.Get);
		req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124 Safari/537.36");
		req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
		req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
		using HttpResponseMessage resp = await Quark.SharedHttp.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
		string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		JsonElement root;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(text);
			root = doc.RootElement.Clone();
		}
		catch
		{
			throw new InvalidOperationException("登录地址返回了无法识别的内容，稍后重试");
		}
		string token = "";
		if (root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("members", out var members) && members.ValueKind == JsonValueKind.Object && members.TryGetProperty("token", out var tk))
		{
			token = ((tk.ValueKind == JsonValueKind.String) ? (tk.GetString() ?? "") : "");
		}
		if (string.IsNullOrEmpty(token))
		{
			throw new InvalidOperationException("没拿到登录 token，稍后重试");
		}
		string content = "https://su.quark.cn/4_eMHBJ?token=" + Uri.EscapeDataString(token) + "&client_id=532&v=1.2&uc_param_str=";
		return new Session
		{
			Token = token,
			QrContent = content
		};
	}

	public static async Task<(QuarkQrStatus Status, string Ticket)> PollAsync(string token, CancellationToken ct = default(CancellationToken))
	{
		string rid = Guid.NewGuid().ToString();
		using HttpRequestMessage req = new HttpRequestMessage(requestUri: "https://uop.quark.cn/cas/ajax/getServiceTicketByQrcodeToken?" + $"client_id={"532"}&v=1.2&request_id={rid}&token={Uri.EscapeDataString(token)}&uc_param_str=", method: HttpMethod.Get);
		req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124 Safari/537.36");
		req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
		req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
		using HttpResponseMessage resp = await Quark.SharedHttp.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
		string text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
		JsonElement root;
		try
		{
			using JsonDocument doc = JsonDocument.Parse(text);
			root = doc.RootElement.Clone();
		}
		catch
		{
			return (Status: QuarkQrStatus.Waiting, Ticket: "");
		}
		int status = ((root.TryGetProperty("status", out var st) && st.TryGetInt32(out var si)) ? si : 0);
		string ticket = "";
		if (root.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object && d.TryGetProperty("members", out var members) && members.ValueKind == JsonValueKind.Object && members.TryGetProperty("service_ticket", out var stk) && stk.ValueKind == JsonValueKind.String)
		{
			ticket = stk.GetString() ?? "";
		}
		if (status == 2000000 && !string.IsNullOrEmpty(ticket))
		{
			return (Status: QuarkQrStatus.Confirmed, Ticket: ticket);
		}
		string msg = ((root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String) ? (m.GetString() ?? "") : "");
		if (status == 50004002 || Regex.IsMatch(msg, "expire|invalid|过期|失效", RegexOptions.IgnoreCase))
		{
			return (Status: QuarkQrStatus.Expired, Ticket: "");
		}
		return (Status: QuarkQrStatus.Waiting, Ticket: "");
	}

	private static HttpClient CreateNoRedirectClient()
	{
		HttpClientHandler handler = new HttpClientHandler
		{
			AllowAutoRedirect = false,
			UseCookies = false
		};
		return new HttpClient(handler)
		{
			Timeout = TimeSpan.FromSeconds(30L)
		};
	}

	public static async Task<(string Cookie, string Uid)> ExchangeCookieAsync(string ticket, CancellationToken ct = default(CancellationToken))
	{
		Dictionary<string, string> jar = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string current = "https://pan.quark.cn/account/info?st=" + Uri.EscapeDataString(ticket) + "&fr=pc&platform=pc";
		using HttpClient http = CreateNoRedirectClient();
		for (int hop = 0; hop < 6; hop++)
		{
			if (string.IsNullOrEmpty(current))
			{
				break;
			}
			if (!Uri.TryCreate(current, UriKind.Absolute, out Uri url))
			{
				break;
			}
			string host = url.Host;
			if (!AllowedHosts.Any((string h) => host == h || host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase)))
			{
				throw new InvalidOperationException("登录跳转到了非夸克域名（" + host + "），已中止");
			}
			IEnumerable<string> values;
			using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
			{
				req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124 Safari/537.36");
				req.Headers.TryAddWithoutValidation("Referer", "https://pan.quark.cn/");
				req.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");
				if (jar.Count > 0)
				{
					req.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", jar.Select((KeyValuePair<string, string> kv) => kv.Key + "=" + kv.Value)));
				}
				using HttpResponseMessage resp = await http.SendAsync(req, ct).ConfigureAwait(continueOnCapturedContext: false);
				if (resp.Headers.TryGetValues("Set-Cookie", out values))
				{
					foreach (string item in values)
					{
						Absorb(raw: item, jar: jar);
					}
				}
				else
				{
					if (resp.Headers.NonValidated.TryGetValues("Set-Cookie", out var raw))
					{
						foreach (string item2 in raw)
						{
							Absorb(raw: item2.ToString(), jar: jar);
						}
					}
					raw = default;
				}
				int code = (int)resp.StatusCode;
				current = ((code < 300 || code >= 400 || !(resp.Headers.Location != null)) ? null : new Uri(url, resp.Headers.Location).AbsoluteUri);
			}
			url = null;
			values = null;
		}
		string cookie = string.Join("; ", from k in Quark.CookieKeys
			where jar.TryGetValue(k, out string value) && !string.IsNullOrEmpty(value)
			select k + "=" + jar[k]);
		if (!jar.TryGetValue("__pus", out string pus) || string.IsNullOrEmpty(pus))
		{
			throw new InvalidOperationException("登录未返回有效 Cookie，请重新扫码");
		}
		string uid = QuarkClient.AccountUid(cookie);
		if (string.IsNullOrEmpty(uid))
		{
			throw new InvalidOperationException("登录未返回有效 Cookie，请重新扫码");
		}
		return (Cookie: cookie, Uid: uid);
	}

	private static void Absorb(Dictionary<string, string> jar, string raw)
	{
		List<string> list = (from p in raw.Split(';')
			select p.Trim()).ToList();
		if (list.Count == 0)
		{
			return;
		}
		string text = list[0];
		int num = text.IndexOf('=');
		if (num <= 0)
		{
			return;
		}
		string text2 = text.Substring(0, num).Trim();
		string text3 = text.Substring(num + 1).Trim();
		if (text2.Length == 0)
		{
			return;
		}
		if (text3.Length > 0)
		{
			jar[text2] = text3;
			return;
		}
		foreach (string item in list.Skip(1))
		{
			string[] array = item.Split('=', 2);
			if (array.Length == 2 && array[1].Length != 0)
			{
				string text4 = array[0].Trim().ToLowerInvariant();
				string text5 = array[1].Trim();
				if (text4 == "max-age" && int.TryParse(text5, out var result) && result <= 0)
				{
					jar.Remove(text2);
					break;
				}
				if (text4 == "expires" && DateTimeOffset.TryParse(text5, out var result2) && result2 <= DateTimeOffset.UtcNow)
				{
					jar.Remove(text2);
					break;
				}
			}
		}
	}

	public static async Task<QuarkLoginResult> LoginAsync(Action<string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			Session session = await RequestTokenAsync(ct).ConfigureAwait(continueOnCapturedContext: false);
			progress?.Invoke("请用夸克 App 扫码：" + session.QrContent);
			DateTime deadline = DateTime.UtcNow.AddMinutes(3.0);
			while (DateTime.UtcNow < deadline)
			{
				ct.ThrowIfCancellationRequested();
				var (status, ticket) = await PollAsync(session.Token, ct).ConfigureAwait(continueOnCapturedContext: false);
				switch (status)
				{
				case QuarkQrStatus.Expired:
					return new QuarkLoginResult
					{
						Ok = false,
						Message = "二维码已过期，请重新获取"
					};
				case QuarkQrStatus.Confirmed:
					var (cookie, uid) = await ExchangeCookieAsync(ticket, ct).ConfigureAwait(continueOnCapturedContext: false);
					return new QuarkLoginResult
					{
						Ok = true,
						Cookie = cookie,
						Uid = uid,
						Message = "登录成功"
					};
				default:
					await Task.Delay(2000, ct).ConfigureAwait(continueOnCapturedContext: false);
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

	public static async Task<QrLoginSession> StartAsync(CancellationToken ct = default(CancellationToken))
	{
		return new QrLoginSession(await RequestTokenAsync(ct).ConfigureAwait(continueOnCapturedContext: false));
	}
}
