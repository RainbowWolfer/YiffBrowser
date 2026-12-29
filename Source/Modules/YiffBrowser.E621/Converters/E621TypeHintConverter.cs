using RW.Common.Helpers;
using System.Globalization;
using System.Windows.Data;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Converters;

internal class E621TypeHintConverter : IValueConverter {
	private static readonly HashSet<string> sourceArray = new(["gif", "webm", "swf"], StringComparer.OrdinalIgnoreCase);

	public object Convert(object value, Type targetType, object parameter, CultureInfo culture) {
		if (value is E621Post post) {
			int mode = NumberHelper.ConvertInt(parameter);
			return FormatPostHint(post, mode);
		}
		return string.Empty;
	}

	internal static string FormatCardTypeBadge(
		E621Post? post,
		E621FileType fileType,
		PostCardTypeBadgeMode mode,
		out bool isVisible,
		out bool showVideoIcon
	) {
		if (post == null || fileType == E621FileType.Unknown) {
			isVisible = false;
			showVideoIcon = false;
			return string.Empty;
		}

		bool isVideo = fileType.IsVideo();
		bool isAnimated = isVideo || fileType is E621FileType.GIF or E621FileType.SWF;
		int width = post.File?.Width ?? 0;
		int height = post.File?.Height ?? 0;
		int longEdge = Math.Max(width, height);
		string? hiResTag = longEdge >= 7680 ? "8K" : longEdge >= 3840 ? "4K" : null;

		double duration = 0;
		bool hasDuration = isVideo && NumberHelper.ConvertDouble(post.Duration, out duration) && duration > 0;
		string durationText = hasDuration ? $"{Math.Max(1, (int)Math.Round(duration))}s" : $"{fileType}";

		switch (mode) {
			case PostCardTypeBadgeMode.AnimatedAndHiRes: {
				if (!isAnimated && hiResTag == null) {
					isVisible = false;
					showVideoIcon = false;
					return string.Empty;
				}
				isVisible = true;
				showVideoIcon = isVideo;
				if (isVideo) {
					return hiResTag != null ? $"{durationText} · {hiResTag}" : durationText;
				}
				return hiResTag != null ? $"{fileType} · {hiResTag}" : $"{fileType}";
			}
			case PostCardTypeBadgeMode.AllFormats: {
				isVisible = true;
				showVideoIcon = isVideo;
				return isVideo && hasDuration ? $"{fileType} · {durationText}" : $"{fileType}";
			}
			case PostCardTypeBadgeMode.AllFormatsAndResolution: {
				isVisible = true;
				showVideoIcon = isVideo;
				string baseLabel = isVideo && hasDuration ? $"{fileType} · {durationText}" : $"{fileType}";
				return width > 0 && height > 0 ? $"{baseLabel} · {width}×{height}" : baseLabel;
			}
			case PostCardTypeBadgeMode.AnimatedOnly:
			default: {
				if (!isAnimated) {
					isVisible = false;
					showVideoIcon = false;
					return string.Empty;
				}
				isVisible = true;
				showVideoIcon = isVideo;
				return isVideo ? durationText : $"{fileType}";
			}
		}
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
