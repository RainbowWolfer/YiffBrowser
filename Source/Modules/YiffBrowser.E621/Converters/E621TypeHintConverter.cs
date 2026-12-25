using RW.Common.Helpers;
using System.Globalization;
using System.Windows.Data;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Converters;

internal class E621TypeHintConverter : IValueConverter {
	private static readonly HashSet<string> sourceArray = new(["gif", "webm", "swf"], StringComparer.OrdinalIgnoreCase);

	// todo: option: 
	// show duration
	// show all types
	// show image resolution

	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) {
		if (value is E621Post post) {
			int mode = NumberHelper.ConvertInt(parameter);
			return FormatPostHint(post, mode);
		}
		return string.Empty;
	}

	internal static string FormatPostHint(E621Post post, int mode) {
		if (post.File?.Ext is not { } rawExt || string.IsNullOrWhiteSpace(rawExt)) {
			return string.Empty;
		}

		string ext = rawExt.ToLowerInvariant();
		switch (mode) {
			case 1: {
				if (sourceArray.Contains(ext) || ext == "mp4") {
					if (ext is "webm" or "mp4" && NumberHelper.ConvertDouble(post.Duration, out double duration) && duration > 0) {
						return $"{Math.Max(1, (int)Math.Round(duration))}s";
					}
				}
				return string.Empty;
			}
			case 2: {
				string upper = rawExt.ToUpperInvariant();
				string typePart = ext is "webm" or "mp4" && NumberHelper.ConvertDouble(post.Duration, out double duration) && duration > 0
					? $"{upper} ({Math.Max(1, (int)Math.Round(duration))}s)"
					: upper;
				if (post.File.Width > 0 && post.File.Height > 0) {
					return $"{typePart} · {post.File.Width} × {post.File.Height}";
				}
				return typePart;
			}
			default:
				return string.Empty;
		}
	}

	public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
}
