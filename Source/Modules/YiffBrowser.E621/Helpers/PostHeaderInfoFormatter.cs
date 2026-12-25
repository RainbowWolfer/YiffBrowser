using RW.Common.Helpers;
using System.Globalization;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

public static class PostHeaderInfoFormatter {
	public static string FormatExtensionBadge(E621Post? post) {
		if (post == null) {
			return string.Empty;
		}

		string? ext = post.File?.Ext;
		if (ext.IsNotBlank()) {
			return ext!.Trim().TrimStart('.').ToUpperInvariant();
		}

		E621FileType type = post.GetFileType();
		return type == E621FileType.Unknown ? string.Empty : type.ToString().ToUpperInvariant();
	}

	public static string FormatFileSummary(E621Post? post) {
		File? file = post?.File;
		if (file == null) {
			return LocalizationService.Instance.GetString(LocKeys.E621_Header_Unknown);
		}

		string dims = file.Width > 0 && file.Height > 0 ? $"{file.Width} × {file.Height}" : string.Empty;
		string size = file.Size > 0 ? NetworkTrafficService.FormatBytes(file.Size) : string.Empty;

		if (dims.Length > 0 && size.Length > 0) {
			return $"{dims} · {size}";
		}

		if (dims.Length > 0) {
			return dims;
		}

		return size.Length > 0 ? size : LocalizationService.Instance.GetString(LocKeys.E621_Header_Unknown);
	}

	public static string FormatFileToolTip(E621Post? post) {
		LocalizationService loc = LocalizationService.Instance;
		File? file = post?.File;
		if (file == null) {
			return loc.GetString(LocKeys.E621_Header_FileUnavailable);
		}

		List<string> lines = [];
		string ext = FormatExtensionBadge(post);
		if (ext.Length > 0) {
			lines.Add(loc.Format(LocKeys.E621_Header_FileFormatLine, ext));
		}

		if (file.Width > 0 && file.Height > 0) {
			int divisor = GreatestCommonDivisor(file.Width, file.Height);
			string ratio = divisor > 0 ? $"{file.Width / divisor}:{file.Height / divisor}" : string.Empty;
			lines.Add(ratio.Length > 0
				? loc.Format(LocKeys.E621_Header_FileDimensionsRatioLine, file.Width, file.Height, ratio)
				: loc.Format(LocKeys.E621_Header_FileDimensionsLine, file.Width, file.Height));
		}

		if (file.Size > 0) {
			lines.Add(loc.Format(LocKeys.E621_Header_FileSizeLine, NetworkTrafficService.FormatBytes(file.Size), file.Size));
		}

		return lines.Count > 0 ? string.Join(Environment.NewLine, lines) : loc.GetString(LocKeys.E621_Header_FileUnavailable);
	}

	public static string FormatTimestamp(DateTime? value) {
		if (!value.HasValue) {
			return LocalizationService.Instance.GetString(LocKeys.E621_Header_Unknown);
		}

		DateTime local = ToDisplayLocalTime(value.Value);
		return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
	}

	public static string FormatTimestampToolTip(DateTime? value, DateTime nowLocal) {
		if (!value.HasValue) {
			return LocalizationService.Instance.GetString(LocKeys.E621_Header_TimestampUnavailable);
		}

		DateTime local = ToDisplayLocalTime(value.Value);
		string exact = local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
		string relative = FormatRelativeAge(local, nowLocal);
		return relative.Length > 0 ? $"{exact} ({relative})" : exact;
	}

	public static bool ShouldShowUpdatedAt(DateTime? createdAt, DateTime? updatedAt) {
		if (!updatedAt.HasValue) {
			return false;
		}

		if (!createdAt.HasValue) {
			return true;
		}

		return Math.Abs((updatedAt.Value - createdAt.Value).TotalSeconds) >= 60;
	}

	public static string TruncateMd5(string? md5) {
		if (md5.IsBlank()) {
			return string.Empty;
		}

		string trimmed = md5!.Trim();
		if (trimmed.Length <= 16) {
			return trimmed;
		}

		return $"{trimmed[..8]}…{trimmed[^6..]}";
	}

	public static string FormatUploaderDisplay(E621Post? post) {
		if (post == null) {
			return string.Empty;
		}

		if (post.UploaderName.IsNotBlank()) {
			return post.UploaderName!.Trim();
		}

		return post.UploaderId > 0 ? $"#{post.UploaderId}" : string.Empty;
	}

	public static string? BuildUploaderSearchTag(E621Post? post) =>
		post == null ? null : BuildUserSearchTag(post.UploaderName, post.UploaderId);

	public static string? BuildUserSearchTag(string? username, int userId) {
		if (username.IsNotBlank()) {
			return $"user:{username!.Trim()}";
		}

		return userId > 0 ? $"user:!{userId}" : null;
	}

	public static string? BuildUserFavoritesSearchTag(string? username, int userId) {
		if (username.IsNotBlank()) {
			return $"fav:{username!.Trim()}";
		}

		return userId > 0 ? $"fav:!{userId}" : null;
	}

	public static string? BuildApproverSearchTag(string? approverId) {
		if (approverId.IsBlank()) {
			return null;
		}

		string trimmed = approverId!.Trim();
		if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0) {
			return $"approver:!{id}";
		}

		return $"approver:{trimmed}";
	}

	private static DateTime ToDisplayLocalTime(DateTime value) =>
		value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;

	private static string FormatRelativeAge(DateTime timestamp, DateTime nowLocal) {
		TimeSpan elapsed = nowLocal - timestamp;
		if (elapsed.TotalSeconds < 0) {
			return string.Empty;
		}

		LocalizationService loc = LocalizationService.Instance;
		if (elapsed.TotalSeconds < 60) {
			return loc.GetString(LocKeys.E621_Header_JustNow);
		}

		if (elapsed.TotalMinutes < 60) {
			return loc.Format(LocKeys.E621_Header_MinutesAgo, (int)elapsed.TotalMinutes);
		}

		if (elapsed.TotalHours < 24) {
			return loc.Format(LocKeys.E621_Header_HoursAgo, (int)elapsed.TotalHours);
		}

		if (elapsed.TotalDays < 30) {
			return loc.Format(LocKeys.E621_Header_DaysAgo, (int)elapsed.TotalDays);
		}

		if (elapsed.TotalDays < 365) {
			return loc.Format(LocKeys.E621_Header_MonthsAgo, (int)(elapsed.TotalDays / 30));
		}

		return loc.Format(LocKeys.E621_Header_YearsAgo, (int)(elapsed.TotalDays / 365));
	}

	private static int GreatestCommonDivisor(int a, int b) {
		a = Math.Abs(a);
		b = Math.Abs(b);
		while (b != 0) {
			int temp = a % b;
			a = b;
			b = temp;
		}

		return a;
	}
}
