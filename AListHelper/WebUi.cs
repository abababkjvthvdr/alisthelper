using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AListHelper;

public static class WebUi
{
	private sealed class Request
	{
		public string Method = "GET";

		public string Path = "/";

		public string RawTarget = "/";

		public string Version = "HTTP/1.1";

		public readonly List<(string Key, string Value)> Headers = new List<(string, string)>();

		public byte[] Body = Array.Empty<byte>();

		public string? Header(string key)
		{
			foreach (var (a, result) in Headers)
			{
				if (string.Equals(a, key, StringComparison.OrdinalIgnoreCase))
				{
					return result;
				}
			}
			return null;
		}
	}

	private static TcpListener? _listener;

	private static int _uiPort;

	private static Func<int> _kernelPort = () => 5244;

	private static readonly ConcurrentDictionary<string, byte[]> Cache = new ConcurrentDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

	private static readonly HttpClient Proxy = new HttpClient(new HttpClientHandler
	{
		AllowAutoRedirect = false,
		UseCookies = false,
		AutomaticDecompression = DecompressionMethods.None
	})
	{
		Timeout = Timeout.InfiniteTimeSpan
	};

	public static int Port => _uiPort;

	public static string UiUrl => $"http://127.0.0.1:{_uiPort}";

	public static bool IsRunning => _listener != null;

	public static bool Start(Func<int>? kernelPort = null, Action<string>? log = null, int preferredPort = 5250)
	{
		if (kernelPort != null)
		{
			_kernelPort = kernelPort;
		}
		if (_listener != null)
		{
			return true;
		}
		try
		{
			int num = preferredPort;
			TcpListener l = null;
			for (int i = 0; i < 30; i++)
			{
				try
				{
					TcpListener tcpListener = new TcpListener(IPAddress.Loopback, num);
					tcpListener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, optionValue: false);
					tcpListener.Start();
					l = tcpListener;
				}
				catch
				{
					num++;
					continue;
				}
				break;
			}
			if (l == null)
			{
				log?.Invoke("网页界面没有可用端口（不影响内核和 Infuse）");
				return false;
			}
			_listener = l;
			_uiPort = num;
			Task.Run(() => AcceptLoopAsync(l));
			log?.Invoke($"网页界面已启动：http://127.0.0.1:{num}（用内嵌的完整前端，播放器不会再缺文件）");
			return true;
		}
		catch (Exception ex)
		{
			log?.Invoke("网页界面启动失败（不影响内核和 Infuse）：" + ex.Message);
			_listener = null;
			return false;
		}
	}

	public static void Stop()
	{
		try
		{
			_listener?.Stop();
		}
		catch
		{
		}
		_listener = null;
	}

	private static async Task AcceptLoopAsync(TcpListener listener)
	{
		while (true)
		{
			Socket sock;
			try
			{
				sock = await listener.AcceptSocketAsync().ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
				break;
			}
			Task.Run(() => ServeAsync(sock));
		}
	}

	private static async Task ServeAsync(Socket sock)
	{
		using (sock)
		{
			try
			{
				sock.NoDelay = true;
				using NetworkStream ns = new NetworkStream(sock, ownsSocket: false);
				string head = await ReadHeadAsync(ns).ConfigureAwait(continueOnCapturedContext: false);
				if (head == null)
				{
					return;
				}
				Request req = ParseRequest(head);
				if (req == null)
				{
					return;
				}
				if (req.Method == "GET" || req.Method == "HEAD")
				{
					string name = ResolveName(req.Path);
					if (name != null)
					{
						byte[] bytes = Load(name);
						if (bytes != null)
						{
							await WriteStaticAsync(ns, req, name, bytes).ConfigureAwait(continueOnCapturedContext: false);
							return;
						}
					}
				}
				await ForwardAsync(ns, req).ConfigureAwait(continueOnCapturedContext: false);
			}
			catch
			{
			}
		}
	}

	private static async Task<string?> ReadHeadAsync(NetworkStream ns)
	{
		StringBuilder sb = new StringBuilder();
		byte[] buf = new byte[1];
		DateTime deadline = DateTime.UtcNow.AddSeconds(30.0);
		while (true)
		{
			if (await ns.ReadAsync(buf, 0, 1).ConfigureAwait(continueOnCapturedContext: false) <= 0)
			{
				return (sb.Length > 0) ? sb.ToString() : null;
			}
			sb.Append((char)buf[0]);
			int num;
			if (sb.Length >= 4)
			{
				if (sb[sb.Length - 4] == '\r')
				{
					if (sb[sb.Length - 3] == '\n')
					{
						if (sb[sb.Length - 2] == '\r')
						{
							num = ((sb[sb.Length - 1] == '\n') ? 1 : 0);
							goto IL_0189;
						}
					}
				}
			}
			num = 0;
			goto IL_0189;
			IL_0189:
			if (num != 0)
			{
				break;
			}
			if (DateTime.UtcNow > deadline)
			{
				return null;
			}
			if (sb.Length > 131072)
			{
				return null;
			}
		}
		return sb.ToString();
	}

	private static Request? ParseRequest(string head)
	{
		string[] array = head.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
		if (array.Length == 0)
		{
			return null;
		}
		string[] array2 = array[0].Split(' ');
		if (array2.Length < 3)
		{
			return null;
		}
		Request request = new Request
		{
			Method = array2[0].ToUpperInvariant(),
			RawTarget = array2[1],
			Version = array2[2]
		};
		int num = request.RawTarget.IndexOf('?');
		request.Path = ((num >= 0) ? request.RawTarget.Substring(0, num) : request.RawTarget);
		for (int i = 1; i < array.Length; i++)
		{
			int num2 = array[i].IndexOf(':');
			if (num2 > 0)
			{
				request.Headers.Add((array[i].Substring(0, num2).Trim(), array[i].Substring(num2 + 1).Trim()));
			}
		}
		return request;
	}

	private static string? ResolveName(string path)
	{
		string text = (path ?? "/").Trim();
		if (text.Length == 0 || text == "/")
		{
			return "web/index.html";
		}
		string[] array = new string[4] { "/assets/", "/images/", "/static/", "/streamer/" };
		foreach (string value in array)
		{
			if (text.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				return "web" + text;
			}
		}
		if (text.Equals("/index.html", StringComparison.OrdinalIgnoreCase))
		{
			return "web/index.html";
		}
		if (text.Equals("/manifest.json", StringComparison.OrdinalIgnoreCase))
		{
			return "web/manifest.json";
		}
		if (text.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase))
		{
			return "web/favicon.ico";
		}
		if (text.Equals("/VERSION", StringComparison.OrdinalIgnoreCase))
		{
			return "web/VERSION";
		}
		string[] array2 = new string[14]
		{
			"/api", "/dav", "/p/", "/d/", "/@s/", "/s/", "/@emby", "/pi/", "/sd/", "/ae/",
			"/v2/", "/v3/", "/ws", "/assets_dev"
		};
		foreach (string value2 in array2)
		{
			if (text.StartsWith(value2, StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
		}
		if (Path.GetExtension(text).Length == 0)
		{
			return "web/index.html";
		}
		return null;
	}

	private static byte[]? Load(string name)
	{
		if (Cache.TryGetValue(name, out byte[] value))
		{
			return value;
		}
		try
		{
			Assembly executingAssembly = Assembly.GetExecutingAssembly();
			Stream stream = executingAssembly.GetManifestResourceStream(name) ?? executingAssembly.GetManifestResourceStream(name.Replace('/', '.'));
			if (stream == null)
			{
				string want = name.Replace('\\', '/');
				string text = executingAssembly.GetManifestResourceNames().FirstOrDefault((string n) => n.Replace('\\', '/').EndsWith(want, StringComparison.OrdinalIgnoreCase));
				if (text != null)
				{
					stream = executingAssembly.GetManifestResourceStream(text);
				}
			}
			if (stream == null)
			{
				return null;
			}
			using (stream)
			{
				using MemoryStream memoryStream = new MemoryStream();
				stream.CopyTo(memoryStream);
				byte[] array = memoryStream.ToArray();
				Cache[name] = array;
				return array;
			}
		}
		catch
		{
			return null;
		}
	}

	private static string MimeOf(string name)
	{
		switch (Path.GetExtension(name).ToLowerInvariant())
		{
		case ".html":
			return "text/html; charset=utf-8";
		case ".js":
		case ".mjs":
			return "text/javascript; charset=utf-8";
		case ".css":
			return "text/css; charset=utf-8";
		case ".json":
			return "application/json; charset=utf-8";
		case ".svg":
			return "image/svg+xml";
		case ".png":
			return "image/png";
		case ".jpg":
		case ".jpeg":
			return "image/jpeg";
		case ".webp":
			return "image/webp";
		case ".gif":
			return "image/gif";
		case ".ico":
			return "image/x-icon";
		case ".woff":
			return "font/woff";
		case ".woff2":
			return "font/woff2";
		case ".ttf":
			return "font/ttf";
		case ".otf":
			return "font/otf";
		case ".wasm":
			return "application/wasm";
		case ".map":
			return "application/json";
		case ".txt":
			return "text/plain; charset=utf-8";
		case ".webmanifest":
			return "application/manifest+json";
		default:
			return "application/octet-stream";
		}
	}

	private static async Task WriteStaticAsync(NetworkStream ns, Request req, string name, byte[] bytes)
	{
		StringBuilder sb = new StringBuilder();
		sb.Append("HTTP/1.1 200 OK\r\n");
		sb.Append("Content-Type: ").Append(MimeOf(name)).Append("\r\n");
		sb.Append("Content-Length: ").Append(bytes.Length).Append("\r\n");
		sb.Append(name.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ? "Cache-Control: no-store, no-cache, must-revalidate\r\n" : "Cache-Control: public, max-age=31536000, immutable\r\n");
		sb.Append("Access-Control-Allow-Origin: *\r\n");
		sb.Append("Connection: close\r\n\r\n");
		byte[] head = Encoding.ASCII.GetBytes(sb.ToString());
		await ns.WriteAsync(head, 0, head.Length).ConfigureAwait(continueOnCapturedContext: false);
		if (req.Method != "HEAD" && bytes.Length != 0)
		{
			await ns.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(continueOnCapturedContext: false);
		}
		await ns.FlushAsync().ConfigureAwait(continueOnCapturedContext: false);
	}

	private static async Task ForwardAsync(NetworkStream ns, Request req)
	{
		int kernelPort = _kernelPort();
		using HttpRequestMessage outbound = new HttpRequestMessage(requestUri: $"http://127.0.0.1:{kernelPort}{req.RawTarget}", method: new HttpMethod(req.Method));
		string lenText = req.Header("Content-Length");
		int.TryParse(lenText, out var contentLength);
		if (contentLength > 0)
		{
			byte[] body = new byte[contentLength];
			int read;
			int n;
			for (read = 0; read < contentLength; read += n)
			{
				n = await ns.ReadAsync(body, read, contentLength - read).ConfigureAwait(continueOnCapturedContext: false);
				if (n <= 0)
				{
					break;
				}
			}
			outbound.Content = new ByteArrayContent(body, 0, read);
		}
		foreach (var (key, value) in req.Headers)
		{
			if (key.Equals("Host", StringComparison.OrdinalIgnoreCase) || key.Equals("Connection", StringComparison.OrdinalIgnoreCase) || key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) || key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) || key.Equals("Accept-Encoding", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
			{
				HttpRequestMessage httpRequestMessage = outbound;
				if (httpRequestMessage.Content == null)
				{
					httpRequestMessage.Content = new ByteArrayContent(Array.Empty<byte>());
				}
				outbound.Content.Headers.TryAddWithoutValidation(key, value);
			}
			else if (key.StartsWith("Content-", StringComparison.OrdinalIgnoreCase))
			{
				HttpRequestMessage httpRequestMessage = outbound;
				if (httpRequestMessage.Content == null)
				{
					httpRequestMessage.Content = new ByteArrayContent(Array.Empty<byte>());
				}
				outbound.Content.Headers.TryAddWithoutValidation(key, value);
			}
			else
			{
				outbound.Headers.TryAddWithoutValidation(key, value);
			}
		}
		HttpResponseMessage upstream;
		try
		{
			upstream = await Proxy.SendAsync(outbound, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception ex)
		{
			byte[] msg = Encoding.UTF8.GetBytes("内核没有应答：" + ex.Message);
			string h = $"HTTP/1.1 502 Bad Gateway\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {msg.Length}\r\nConnection: close\r\n\r\n";
			byte[] hb = Encoding.ASCII.GetBytes(h);
			await ns.WriteAsync(hb, 0, hb.Length).ConfigureAwait(continueOnCapturedContext: false);
			await ns.WriteAsync(msg, 0, msg.Length).ConfigureAwait(continueOnCapturedContext: false);
			return;
		}
		using (upstream)
		{
			StringBuilder sb = new StringBuilder();
			sb.Append("HTTP/1.1 ").Append((int)upstream.StatusCode).Append(' ')
				.Append(upstream.ReasonPhrase)
				.Append("\r\n");
			foreach (KeyValuePair<string, IEnumerable<string>> h2 in upstream.Headers)
			{
				if (!h2.Key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) && !h2.Key.Equals("Connection", StringComparison.OrdinalIgnoreCase))
				{
					sb.Append(h2.Key).Append(": ").Append(string.Join(", ", h2.Value))
						.Append("\r\n");
				}
			}
			foreach (KeyValuePair<string, IEnumerable<string>> h3 in upstream.Content.Headers)
			{
				if (!h3.Key.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
				{
					sb.Append(h3.Key).Append(": ").Append(string.Join(", ", h3.Value))
						.Append("\r\n");
				}
			}
			sb.Append("Connection: close\r\n\r\n");
			byte[] headBytes = Encoding.UTF8.GetBytes(sb.ToString());
			await ns.WriteAsync(headBytes, 0, headBytes.Length).ConfigureAwait(continueOnCapturedContext: false);
			if (req.Method != "HEAD")
			{
				Stream src = await upstream.Content.ReadAsStreamAsync().ConfigureAwait(continueOnCapturedContext: false);
				byte[] buf = new byte[81920];
				while (true)
				{
					int num;
					int n2 = (num = await src.ReadAsync(buf, 0, buf.Length).ConfigureAwait(continueOnCapturedContext: false));
					if (num <= 0)
					{
						break;
					}
					await ns.WriteAsync(buf, 0, n2).ConfigureAwait(continueOnCapturedContext: false);
					await ns.FlushAsync().ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			await ns.FlushAsync().ConfigureAwait(continueOnCapturedContext: false);
		}
	}
}
