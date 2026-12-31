using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Helpers;

namespace YiffBrowser.BaseFramework.Converters;

/// <summary>
/// ImageSourceConverter cannot convert null/empty, which floods the output with Data Error 23.
/// Return UnsetValue so the target (Image.Source / ImageBrush.ImageSource) stays empty.
/// For <c>file://</c> URIs, decodes into memory (<see cref="BitmapCacheOption.OnLoad"/>) so WPF never locks local files on disk.
/// </summary>
public class NullImageSourceConverter : IValueConverter {
	public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) {
		if (value is ImageSource) {
			return value;
		}

		if (value is string url && !string.IsNullOrWhiteSpace(url)) {
			if (Uri.TryCreate(url, UriKind.Absolute, out Uri? parsedUri) && parsedUri.IsFile) {
				string localPath = parsedUri.LocalPath;
				if (!File.Exists(localPath)) {
					return DependencyProperty.UnsetValue;
				}
				BitmapSource? decoded = DownloadThumbnailHelper.TryDecodeLocalImageDownscaled(localPath, DownloadThumbnailHelper.MaxThumbnailPixelWidth);
				return decoded != null ? decoded : DependencyProperty.UnsetValue;
			}
			return url;
		}

		if (value is Uri uriValue) {
			if (uriValue.IsFile) {
				string localPath = uriValue.LocalPath;
				if (!File.Exists(localPath)) {
					return DependencyProperty.UnsetValue;
				}
				BitmapSource? decoded = DownloadThumbnailHelper.TryDecodeLocalImageDownscaled(localPath, DownloadThumbnailHelper.MaxThumbnailPixelWidth);
				return decoded != null ? decoded : DependencyProperty.UnsetValue;
			}
			return uriValue;
		}

		return DependencyProperty.UnsetValue;
	}

	public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
