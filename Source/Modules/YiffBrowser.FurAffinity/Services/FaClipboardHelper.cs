using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace YiffBrowser.FurAffinity.Services;

internal static class FaClipboardHelper {
	public static bool TryCopyImageBytes(byte[] bytes) {
		if (bytes.Length == 0) {
			return false;
		}

		using MemoryStream ms = new(bytes);
		BitmapImage bitmap = new();
		bitmap.BeginInit();
		bitmap.CacheOption = BitmapCacheOption.OnLoad;
		bitmap.StreamSource = ms;
		bitmap.EndInit();
		bitmap.Freeze();

		Clipboard.SetImage(bitmap);
		return true;
	}

	public static bool TryCopyBitmap(BitmapSource? bitmap) {
		if (bitmap == null) {
			return false;
		}
		Clipboard.SetImage(bitmap);
		return true;
	}
}
