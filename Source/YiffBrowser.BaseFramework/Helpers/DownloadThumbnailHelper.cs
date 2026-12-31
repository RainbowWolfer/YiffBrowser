using RW.Common.Helpers;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.BaseFramework.Helpers;

/// <summary>
/// Generates and manages lightweight offline thumbnails under <c>{downloadRoot}/.yiffbrowser/thumbs/</c>
/// so local library grids scroll with zero network traffic and zero full-resolution 8K image/video decode spikes.
/// </summary>
public static class DownloadThumbnailHelper {
	public const string IndexFolderName = ".yiffbrowser";
	public const string ThumbsFolderName = "thumbs";
	public const int MaxThumbnailPixelWidth = 360;
	private const int JpegQualityLevel = 82;

	private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase) {
		".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".tif", ".tiff",
	};

	private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) {
		".webm", ".mp4", ".mkv", ".mov", ".avi", ".m4v",
	};

	public static bool IsSupportedImageFile(string? pathOrExt) {
		if (string.IsNullOrWhiteSpace(pathOrExt)) {
			return false;
		}
		string ext = pathOrExt.StartsWith('.') ? pathOrExt : Path.GetExtension(pathOrExt);
		return !string.IsNullOrWhiteSpace(ext) && ImageExtensions.Contains(ext);
	}

	public static bool IsSupportedVideoFile(string? pathOrExt) {
		if (string.IsNullOrWhiteSpace(pathOrExt)) {
			return false;
		}
		string ext = pathOrExt.StartsWith('.') ? pathOrExt : Path.GetExtension(pathOrExt);
		return !string.IsNullOrWhiteSpace(ext) && VideoExtensions.Contains(ext);
	}

	public static bool IsSupportedMediaFile(string? pathOrExt) =>
		IsSupportedImageFile(pathOrExt) || IsSupportedVideoFile(pathOrExt);

	public static string GetThumbnailPath(string downloadRootFolder, string site, string itemId) {
		string safeSite = SanitizeToken(site);
		string safeItem = SanitizeToken(itemId);
		return Path.Combine(downloadRootFolder, IndexFolderName, ThumbsFolderName, $"{safeSite}_{safeItem}.jpg");
	}

	public static string? TryGetExistingThumbnailPath(string? downloadRootFolder, string? site, string? itemId) {
		if (downloadRootFolder.IsBlank() || site.IsBlank() || itemId.IsBlank()) {
			return null;
		}

		try {
			string path = GetThumbnailPath(downloadRootFolder, site, itemId);
			FileInfo info = new(path);
			return info.Exists && info.Length > 0 ? info.FullName : null;
		} catch {
			return null;
		}
	}

	public static void TryDeleteThumbnail(string? downloadRootFolder, string? site, string? itemId) {
		if (downloadRootFolder.IsBlank() || site.IsBlank() || itemId.IsBlank()) {
			return;
		}

		try {
			string path = GetThumbnailPath(downloadRootFolder, site, itemId);
			if (File.Exists(path)) {
				File.Delete(path);
			}
		} catch {
		}
	}

	public static async Task<string?> EnsureThumbnailAsync(
		string? downloadRootFolder,
		string? site,
		string? itemId,
		string? localMediaPath,
		string? remotePreviewUrl = null,
		CancellationToken token = default) {
		if (downloadRootFolder.IsBlank() || site.IsBlank() || itemId.IsBlank()) {
			return null;
		}

		string? existing = TryGetExistingThumbnailPath(downloadRootFolder, site, itemId);
		if (existing != null) {
			return existing;
		}

		string thumbPath;
		try {
			thumbPath = GetThumbnailPath(downloadRootFolder, site, itemId);
		} catch {
			return null;
		}

		// 1. Zero-IO fast path: check if BitmapCacheService already has the preview decoded in RAM.
		BitmapSource? memoryPreview = BitmapCacheService.TryGetDecodedBitmap(remotePreviewUrl);
		if (memoryPreview != null) {
			string? savedFromRam = await Task.Run(() => TryEncodeAndWriteThumbnail(memoryPreview, thumbPath), token).ConfigureAwait(false);
			if (savedFromRam != null) {
				return savedFromRam;
			}
		}

		// 2. Local image fast path: downscale directly from local image file with DecodePixelWidth.
		if (!string.IsNullOrWhiteSpace(localMediaPath) && IsSupportedImageFile(localMediaPath) && File.Exists(localMediaPath)) {
			string mediaPath = localMediaPath;
			string? savedFromImage = await Task.Run(() => {
				token.ThrowIfCancellationRequested();
				BitmapSource? decoded = TryDecodeLocalImageDownscaled(mediaPath, MaxThumbnailPixelWidth);
				return decoded != null ? TryEncodeAndWriteThumbnail(decoded, thumbPath) : null;
			}, token).ConfigureAwait(false);
			if (savedFromImage != null) {
				return savedFromImage;
			}
		}

		// 3. Local video fast path: extract frame via Windows Shell IShellItemImageFactory.
		if (!string.IsNullOrWhiteSpace(localMediaPath) && IsSupportedVideoFile(localMediaPath) && File.Exists(localMediaPath)) {
			string mediaPath = localMediaPath;
			string? savedFromShell = await Task.Run(() => {
				token.ThrowIfCancellationRequested();
				BitmapSource? shellThumb = TryExtractShellThumbnail(mediaPath, MaxThumbnailPixelWidth);
				return shellThumb != null ? TryEncodeAndWriteThumbnail(shellThumb, thumbPath) : null;
			}, token).ConfigureAwait(false);
			if (savedFromShell != null) {
				return savedFromShell;
			}
		}

		// 4. Remote preview fallback (primarily for WebM/VP9 videos when Windows Shell codec is absent).
		if (!string.IsNullOrWhiteSpace(remotePreviewUrl)
			&& Uri.TryCreate(remotePreviewUrl, UriKind.Absolute, out Uri? previewUri)
			&& (previewUri.Scheme == Uri.UriSchemeHttp || previewUri.Scheme == Uri.UriSchemeHttps)) {
			try {
				byte[] bytes = await MediaDownloadService.DownloadAsync(
					previewUri,
					MediaDownloadPriority.Background,
					token: token,
					category: TrafficCategory.Previews).ConfigureAwait(false);
				if (bytes.Length > 0) {
					return await Task.Run(() => {
						BitmapSource? decoded = TryDecodeImageBytesDownscaled(bytes, MaxThumbnailPixelWidth);
						return decoded != null ? TryEncodeAndWriteThumbnail(decoded, thumbPath) : null;
					}, token).ConfigureAwait(false);
				}
			} catch (OperationCanceledException) {
				throw;
			} catch {
			}
		}

		return null;
	}

	internal static BitmapSource? TryDecodeLocalImageDownscaled(string filePath, int maxPixelWidth = MaxThumbnailPixelWidth) {
		try {
			byte[] bytes = File.ReadAllBytes(filePath);
			return TryDecodeImageBytesDownscaled(bytes, maxPixelWidth);
		} catch {
			return null;
		}
	}

	internal static BitmapSource? TryDecodeImageBytesDownscaled(byte[] bytes, int maxPixelWidth = MaxThumbnailPixelWidth) {
		if (bytes.Length == 0) {
			return null;
		}

		try {
			using MemoryStream probeStream = new(bytes, writable: false);
			BitmapDecoder decoder = BitmapDecoder.Create(probeStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
			if (decoder.Frames.Count == 0) {
				return null;
			}
			int naturalWidth = decoder.Frames[0].PixelWidth;

			using MemoryStream decodeStream = new(bytes, writable: false);
			BitmapImage image = new();
			image.BeginInit();
			image.CacheOption = BitmapCacheOption.OnLoad;
			image.StreamSource = decodeStream;
			if (maxPixelWidth > 0 && naturalWidth > maxPixelWidth) {
				image.DecodePixelWidth = maxPixelWidth;
			}
			image.EndInit();
			image.Freeze();
			return image;
		} catch {
			return null;
		}
	}

	private static string? TryEncodeAndWriteThumbnail(BitmapSource source, string destinationPath) {
		try {
			BitmapSource scaled = EnsureMaxWidth(source, MaxThumbnailPixelWidth);
			BitmapSource rgbReady = EnsureOpaqueRgbForJpeg(scaled);

			string? dir = Path.GetDirectoryName(destinationPath);
			if (!string.IsNullOrEmpty(dir)) {
				Directory.CreateDirectory(dir);
			}

			string tempPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp";
			try {
				JpegBitmapEncoder encoder = new() {
					QualityLevel = JpegQualityLevel,
				};
				encoder.Frames.Add(BitmapFrame.Create(rgbReady));
				using (FileStream fs = new(tempPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
					encoder.Save(fs);
				}

				FileInfo written = new(tempPath);
				if (!written.Exists || written.Length <= 0) {
					if (written.Exists) {
						File.Delete(tempPath);
					}
					return null;
				}

				File.Move(tempPath, destinationPath, overwrite: true);
				return destinationPath;
			} catch {
				try {
					if (File.Exists(tempPath)) {
						File.Delete(tempPath);
					}
				} catch {
				}
				return null;
			}
		} catch {
			return null;
		}
	}

	private static BitmapSource EnsureMaxWidth(BitmapSource source, int maxWidth) {
		if (maxWidth <= 0 || source.PixelWidth <= maxWidth || source.PixelWidth <= 0) {
			return source;
		}

		double scale = maxWidth / (double)source.PixelWidth;
		TransformedBitmap transformed = new(source, new ScaleTransform(scale, scale));
		transformed.Freeze();
		return transformed;
	}

	private static BitmapSource EnsureOpaqueRgbForJpeg(BitmapSource source) {
		if (source.Format == PixelFormats.Bgr24) {
			return source;
		}

		int width = Math.Max(1, source.PixelWidth);
		int height = Math.Max(1, source.PixelHeight);
		BitmapSource bgraSource = source.Format == PixelFormats.Bgra32 || source.Format == PixelFormats.Pbgra32
			? source
			: new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

		bool isPremultiplied = bgraSource.Format == PixelFormats.Pbgra32;
		int srcStride = width * 4;
		byte[] srcPixels = new byte[height * srcStride];
		bgraSource.CopyPixels(srcPixels, srcStride, 0);

		int dstStride = ((width * 3) + 3) & ~3;
		byte[] dstPixels = new byte[height * dstStride];
		const int bgB = 32;
		const int bgG = 26;
		const int bgR = 24;

		for (int y = 0; y < height; y++) {
			int srcRow = y * srcStride;
			int dstRow = y * dstStride;
			for (int x = 0; x < width; x++) {
				int si = srcRow + (x * 4);
				int di = dstRow + (x * 3);
				int b = srcPixels[si];
				int g = srcPixels[si + 1];
				int r = srcPixels[si + 2];
				int a = srcPixels[si + 3];
				if (a >= 255) {
					dstPixels[di] = (byte)b;
					dstPixels[di + 1] = (byte)g;
					dstPixels[di + 2] = (byte)r;
				} else if (a <= 0) {
					dstPixels[di] = bgB;
					dstPixels[di + 1] = bgG;
					dstPixels[di + 2] = bgR;
				} else if (isPremultiplied) {
					int inv = 255 - a;
					dstPixels[di] = (byte)Math.Clamp(b + ((bgB * inv) / 255), 0, 255);
					dstPixels[di + 1] = (byte)Math.Clamp(g + ((bgG * inv) / 255), 0, 255);
					dstPixels[di + 2] = (byte)Math.Clamp(r + ((bgR * inv) / 255), 0, 255);
				} else {
					int inv = 255 - a;
					dstPixels[di] = (byte)(((b * a) + (bgB * inv)) / 255);
					dstPixels[di + 1] = (byte)(((g * a) + (bgG * inv)) / 255);
					dstPixels[di + 2] = (byte)(((r * a) + (bgR * inv)) / 255);
				}
			}
		}

		BitmapSource bgr = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, dstPixels, dstStride);
		bgr.Freeze();
		return bgr;
	}

	private static string SanitizeToken(string value) {
		Span<char> buffer = stackalloc char[Math.Min(128, value.Length)];
		int len = 0;
		for (int i = 0; i < value.Length && len < buffer.Length; i++) {
			char c = value[i];
			buffer[len++] = char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_';
		}
		return len == 0 ? "item" : new string(buffer[..len]);
	}

	#region Windows Shell IShellItemImageFactory

	private static BitmapSource? TryExtractShellThumbnail(string filePath, int targetSize) {
		IShellItemImageFactory? factory = null;
		nint hBitmap = 0;
		try {
			Guid iid = typeof(IShellItemImageFactory).GUID;
			int hr = SHCreateItemFromParsingName(filePath, 0, ref iid, out factory);
			if (hr != 0 || factory == null) {
				return null;
			}

			ShellSize size = new() { Width = targetSize, Height = targetSize };
			hr = factory.GetImage(size, ShellImageFlags.BiggerSizeOk | ShellImageFlags.ThumbnailOnly, out hBitmap);
			if (hr != 0 || hBitmap == 0) {
				hr = factory.GetImage(size, ShellImageFlags.BiggerSizeOk, out hBitmap);
			}
			if (hr != 0 || hBitmap == 0) {
				return null;
			}

			BitmapSource bmp = Imaging.CreateBitmapSourceFromHBitmap(
				hBitmap,
				0,
				Int32Rect.Empty,
				BitmapSizeOptions.FromEmptyOptions());
			bmp.Freeze();
			return bmp;
		} catch {
			return null;
		} finally {
			if (hBitmap != 0) {
				_ = DeleteObject(hBitmap);
			}
			if (factory != null && Marshal.IsComObject(factory)) {
				_ = Marshal.ReleaseComObject(factory);
			}
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct ShellSize {
		public int Width;
		public int Height;
	}

	[Flags]
	private enum ShellImageFlags {
		ResizeToFit = 0x00,
		BiggerSizeOk = 0x01,
		MemoryOnly = 0x02,
		IconOnly = 0x04,
		ThumbnailOnly = 0x08,
		InCacheOnly = 0x10,
	}

	[ComImport]
	[Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellItemImageFactory {
		[PreserveSig]
		int GetImage([In, MarshalAs(UnmanagedType.Struct)] ShellSize size, [In] ShellImageFlags flags, out nint phbm);
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
	private static extern int SHCreateItemFromParsingName(
		[MarshalAs(UnmanagedType.LPWStr)] string pszPath,
		nint pbc,
		ref Guid riid,
		[MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? ppv);

	[DllImport("gdi32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool DeleteObject(nint hObject);

	#endregion
}
