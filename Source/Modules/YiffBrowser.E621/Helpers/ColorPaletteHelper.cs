using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.Helpers;

public sealed class PaletteSwatch {
	public Color Color { get; }
	public SolidColorBrush Brush { get; }
	public SolidColorBrush ContrastBrush { get; }
	public string Hex { get; }
	public string RgbText { get; }
	public string ToolTipText { get; }

	public PaletteSwatch(Color color) {
		Color = color;
		SolidColorBrush brush = new(color);
		brush.Freeze();
		Brush = brush;

		double luminance = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
		ContrastBrush = luminance > 150 ? Brushes.Black : Brushes.White;

		Hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
		RgbText = $"rgb({color.R}, {color.G}, {color.B})";
		ToolTipText = $"{Hex} · {RgbText}\nClick to copy";
	}
}

public static class ColorPaletteHelper {
	private static readonly HttpClient httpClient = CreateClient();

	private static HttpClient CreateClient() {
		HttpClient client = new() { Timeout = TimeSpan.FromSeconds(10) };
		client.DefaultRequestHeaders.UserAgent.ParseAdd("YiffBrowser/1.0");
		return client;
	}

	public static async Task<List<PaletteSwatch>> ExtractFromUrlAsync(string url, int maxColors = 5, CancellationToken token = default) {
		if (string.IsNullOrWhiteSpace(url)) {
			return [];
		}

		NetworkTrafficService.Instance.RecordRequest(TrafficCategory.Previews, url);
		byte[] bytes = await httpClient.GetByteArrayAsync(url, token).ConfigureAwait(false);
		NetworkTrafficService.Instance.RecordDownloadBytes(TrafficCategory.Previews, url, bytes.Length);
		token.ThrowIfCancellationRequested();

		return await Task.Run(() => ExtractFromBytes(bytes, maxColors, token), token).ConfigureAwait(false);
	}

	public static List<PaletteSwatch> ExtractFromBytes(byte[] imageBytes, int maxColors = 5, CancellationToken token = default) {
		if (imageBytes.Length == 0 || maxColors <= 0) {
			return [];
		}

		using MemoryStream ms = new(imageBytes);
		BitmapImage bitmap = new();
		bitmap.BeginInit();
		bitmap.CacheOption = BitmapCacheOption.OnLoad;
		bitmap.DecodePixelWidth = 64;
		bitmap.StreamSource = ms;
		bitmap.EndInit();
		bitmap.Freeze();

		return ExtractFromBitmap(bitmap, maxColors, token);
	}

	public static List<PaletteSwatch> ExtractFromFile(string filePath, int maxColors = 5, CancellationToken token = default) {
		if (string.IsNullOrWhiteSpace(filePath) || maxColors <= 0 || !File.Exists(filePath)) {
			return [];
		}

		using FileStream fs = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		BitmapImage bitmap = new();
		bitmap.BeginInit();
		bitmap.CacheOption = BitmapCacheOption.OnLoad;
		bitmap.DecodePixelWidth = 64;
		bitmap.StreamSource = fs;
		bitmap.EndInit();
		bitmap.Freeze();

		return ExtractFromBitmap(bitmap, maxColors, token);
	}

	public static List<PaletteSwatch> ExtractFromBitmap(BitmapSource source, int maxColors = 5, CancellationToken token = default) {
		if (source.PixelWidth <= 0 || source.PixelHeight <= 0 || maxColors <= 0) {
			return [];
		}

		BitmapSource working = source;
		if (source.PixelWidth > 64) {
			double scale = 64.0 / source.PixelWidth;
			TransformedBitmap scaled = new(source, new ScaleTransform(scale, scale));
			scaled.Freeze();
			working = scaled;
		}

		FormatConvertedBitmap converted = new(working, PixelFormats.Bgra32, null, 0);
		int width = converted.PixelWidth;
		int height = converted.PixelHeight;
		if (width <= 0 || height <= 0) {
			return [];
		}

		int stride = width * 4;
		byte[] pixels = new byte[stride * height];
		converted.CopyPixels(pixels, stride, 0);

		return ExtractFromBgra32(pixels, maxColors, token);
	}

	/// <summary>Extracts up to <paramref name="maxColors"/> distinct dominant colors from a BGRA32 pixel buffer.</summary>
	public static List<PaletteSwatch> ExtractFromBgra32(byte[] bgraPixels, int maxColors = 5, CancellationToken token = default) {
		if (bgraPixels.Length < 4 || maxColors <= 0) {
			return [];
		}

		// Quantize into 5-bit per channel buckets (32x32x32) and keep exact sums for true bucket averages.
		Dictionary<int, (long R, long G, long B, int Count)> buckets = [];
		for (int i = 0; i + 3 < bgraPixels.Length; i += 4) {
			if ((i & 4095) == 0) {
				token.ThrowIfCancellationRequested();
			}

			byte a = bgraPixels[i + 3];
			if (a < 128) {
				continue;
			}

			byte b = bgraPixels[i];
			byte g = bgraPixels[i + 1];
			byte r = bgraPixels[i + 2];

			int key = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
			if (buckets.TryGetValue(key, out (long R, long G, long B, int Count) acc)) {
				buckets[key] = (acc.R + r, acc.G + g, acc.B + b, acc.Count + 1);
			} else {
				buckets[key] = (r, g, b, 1);
			}
		}

		if (buckets.Count == 0) {
			return [];
		}

		// Score buckets by frequency with a gentle saturation boost so vibrant accents aren't drowned out by flat backgrounds.
		List<(Color Color, double Score)> ranked = buckets.Values
			.Select(v => {
				byte r = (byte)(v.R / v.Count);
				byte g = (byte)(v.G / v.Count);
				byte b = (byte)(v.B / v.Count);
				double sat = ComputeSaturation(r, g, b);
				double score = v.Count * (1.0 + sat * 0.65);
				return (Color.FromRgb(r, g, b), score);
			})
			.OrderByDescending(x => x.score)
			.ToList();

		List<Color> picked = [];
		const double minDistanceSq = 46.0 * 46.0;

		foreach ((Color color, _) in ranked) {
			if (picked.Count >= maxColors) {
				break;
			}
			if (picked.All(existing => ColorDistanceSq(existing, color) >= minDistanceSq)) {
				picked.Add(color);
			}
		}

		// Fallback if image is nearly monochrome: relax distance threshold to fill requested count.
		if (picked.Count < maxColors) {
			const double relaxedDistanceSq = 18.0 * 18.0;
			foreach ((Color color, _) in ranked) {
				if (picked.Count >= maxColors) {
					break;
				}
				if (picked.All(existing => ColorDistanceSq(existing, color) >= relaxedDistanceSq)) {
					picked.Add(color);
				}
			}
		}

		return picked.Select(c => new PaletteSwatch(c)).ToList();
	}

	private static double ComputeSaturation(byte r, byte g, byte b) {
		int max = Math.Max(r, Math.Max(g, b));
		int min = Math.Min(r, Math.Min(g, b));
		return max == 0 ? 0.0 : (max - min) / (double)max;
	}

	private static double ColorDistanceSq(Color a, Color b) {
		double dr = a.R - b.R;
		double dg = a.G - b.G;
		double db = a.B - b.B;
		// Weighted Euclidean distance (redmean-inspired) for perceptual separation.
		double rMean = (a.R + b.R) * 0.5;
		return (2.0 + rMean / 256.0) * dr * dr + 4.0 * dg * dg + (2.0 + (255.0 - rMean) / 256.0) * db * db;
	}
}
