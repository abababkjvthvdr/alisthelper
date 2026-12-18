using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AListHelper.Views;

public sealed class PosterBox : Border
{
	private static readonly HashSet<string> _logged = new HashSet<string>();

	private static readonly HttpClient PosterHttp = CreatePosterHttp();

	public PosterBox(double w, double h, string? url, string icon = "tv")
	{
		Width = w;
		Height = h;
		CornerRadius = new CornerRadius(6.0);
		Background = Ui.AppBrush("CardAltBrush");
		ClipToBounds = true;
		IconGlyph child = new IconGlyph
		{
			Kind = icon,
			Size = Math.Min(w, h) * 0.45,
			Color = Ui.AppBrush("BorderStrong")
		};
		Child = child;
		Set(url);
	}

	private static HttpClient CreatePosterHttp()
	{
		HttpClientHandler handler = new HttpClientHandler
		{
			AutomaticDecompression = DecompressionMethods.All,
			UseProxy = true
		};
		HttpClient httpClient = new HttpClient(handler)
		{
			Timeout = TimeSpan.FromSeconds(12L)
		};
		httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "AListHelper-Windows/1.3");
		return httpClient;
	}

	private static async Task<byte[]?> FetchAsync(string url)
	{
		try
		{
			byte[] bytes = await PosterHttp.GetByteArrayAsync(url).ConfigureAwait(continueOnCapturedContext: false);
			return (bytes != null && bytes.Length >= 200) ? bytes : null;
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			if (_logged.Add(url))
			{
				Log.Warn($"海报加载失败：{url}｜{ex2.GetType().Name}：{ex2.Message}");
			}
			return null;
		}
	}

	private static bool TryDecode(byte[] bytes, out Image image)
	{
		image = new Image
		{
			Stretch = Stretch.UniformToFill
		};
		try
		{
			using MemoryStream streamSource = new MemoryStream(bytes);
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.StreamSource = streamSource;
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.DecodePixelWidth = 200;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			image.Source = bitmapImage;
			return true;
		}
		catch (Exception ex)
		{
			if (_logged.Add("decode:" + ex.Message))
			{
				Log.Warn("海报解码失败：" + ex.Message);
			}
			return false;
		}
	}

	private static string? AlternateHost(string url)
	{
		string text = TmdbClient.ProxyUrl.TrimEnd('/');
		if (url.StartsWith(text + "/img", StringComparison.OrdinalIgnoreCase))
		{
			string text2 = url.Substring(text.Length + 4);
			return "https://image.tmdb.org" + text2;
		}
		if (url.StartsWith("https://image.tmdb.org", StringComparison.OrdinalIgnoreCase))
		{
			return text + "/img" + url.Substring("https://image.tmdb.org".Length);
		}
		return null;
	}

	public void Set(string? url)
	{
		if (string.IsNullOrWhiteSpace(url))
		{
			Child = Placeholder();
			return;
		}
		string target = url;
		Child = Placeholder();
		Task.Run(async () =>
		{
			byte[] bytes = await FetchAsync(target).ConfigureAwait(continueOnCapturedContext: false);
			if (bytes == null)
			{
				string alt = AlternateHost(target);
				if (alt != null)
				{
					bytes = await FetchAsync(alt).ConfigureAwait(continueOnCapturedContext: false);
				}
			}
			if (bytes != null)
			{
				byte[] data = bytes;
				AppServices.OnUi(() =>
				{
					if (TryDecode(data, out Image image))
					{
						Child = image;
					}
				});
			}
		});
	}

	private UIElement Placeholder()
	{
		double num = Math.Min(Width, Height) * 0.45;
		return new IconGlyph
		{
			Kind = "movie",
			Size = ((num <= 0.0 || double.IsNaN(num)) ? 16.0 : num),
			Color = Ui.AppBrush("BorderStrong")
		};
	}
}
