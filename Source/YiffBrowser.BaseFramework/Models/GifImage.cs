using System.IO;
using System.Windows.Media.Imaging;

namespace YiffBrowser.BaseFramework.Models;

/// <summary>
/// Holds the raw bytes of an animated gif plus its dimensions. Downloading is done by
/// <see cref="Services.MediaDownloadService"/>, this type only decodes and hands out the stream.
/// </summary>
public class GifImage(Uri uri) : IDisposable {
	private bool disposedValue;
	private byte[]? bytes;
	private BitmapImage? previewBitmap;

	public Uri Uri { get; } = uri;

	/// <summary>
	/// A new stream positioned at the start, over the same bytes. Callers do not share a cursor,
	/// so a thumbnail and the detail view can decode the same gif at the same time.
	/// </summary>
	public MemoryStream? GetMemoryStream() {
		byte[]? data = bytes;
		if (data == null) {
			return null;
		}
		return new MemoryStream(data, writable: false);
	}

	/// <summary>
	/// Returns a frozen static first-frame <see cref="BitmapImage"/> for thumbnail/avatar callers
	/// that bind to <see cref="System.Windows.Controls.Image.Source"/> rather than animated GIF playback.
	/// </summary>
	public BitmapImage? GetPreviewBitmap() {
		if (previewBitmap != null) {
			return previewBitmap;
		}

		byte[]? data = bytes;
		if (data == null || data.Length == 0) {
			return null;
		}

		try {
			using MemoryStream stream = new(data, writable: false);
			BitmapImage bitmap = new();
			bitmap.BeginInit();
			bitmap.CacheOption = BitmapCacheOption.OnLoad;
			bitmap.StreamSource = stream;
			bitmap.EndInit();
			bitmap.Freeze();
			previewBitmap = bitmap;
			return bitmap;
		} catch {
			return null;
		}
	}

	public int Width { get; private set; }
	public int Height { get; private set; }
	public int ByteLength => bytes?.Length ?? 0;

	public bool IsInitialized { get; private set; } = false;

	/// <summary>Parses logical dimensions from the GIF header without decoding all frames.</summary>
	public static bool TryReadHeaderDimensions(ReadOnlySpan<byte> data, out int width, out int height) {
		// GIF87a / GIF89a header: 6-byte signature + uint16 LE logical screen width + uint16 LE height.
		if (data.Length >= 10
			&& data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F'
			&& data[3] == (byte)'8' && (data[4] == (byte)'7' || data[4] == (byte)'9') && data[5] == (byte)'a') {
			width = data[6] | (data[7] << 8);
			height = data[8] | (data[9] << 8);
			if (width > 0 && height > 0) {
				return true;
			}
		}

		width = 0;
		height = 0;
		return false;
	}

	/// <summary>Decodes downloaded bytes. Safe to call from a background thread.</summary>
	public void Load(byte[] data) {
		if (TryReadHeaderDimensions(data, out int width, out int height)) {
			Width = width;
			Height = height;
		} else {
			using MemoryStream decodeStream = new(data, writable: false);
			GifBitmapDecoder decoder = new(decodeStream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
			if (decoder.Frames.Count > 0) {
				Width = decoder.Frames[0].PixelWidth;
				Height = decoder.Frames[0].PixelHeight;
			} else {
				Width = 0;
				Height = 0;
			}
		}

		bytes = data;
		previewBitmap = null;
		IsInitialized = true;
	}

	protected virtual void Dispose(bool disposing) {
		if (!disposedValue) {
			if (disposing) {
				bytes = null;
				previewBitmap = null;
			}

			disposedValue = true;
		}
	}

	void IDisposable.Dispose() => Dispose(disposing: true);

}
