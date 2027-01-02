using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Models;

public enum CacheLoadingStage {
	Pending,
	Queued,
	Connecting,
	ReadingCache,
	Downloading,
	Decoding,
	Completed,
	Error,
}

public readonly record struct CacheLoadingModel(
	bool HasStarted,
	bool HasError,
	bool HasCompleted,
	int Progress,
	Exception? Exception = null,
	CacheLoadingStage Stage = CacheLoadingStage.Pending,
	long BytesReceived = 0,
	long TotalBytes = 0
) {
	public static string FormatBytes(long bytes) {
		if (bytes <= 0) {
			return "0 B";
		}
		if (bytes < 1024) {
			return $"{bytes} B";
		}
		double kb = bytes / 1024.0;
		if (kb < 1024) {
			return kb < 100 ? $"{kb:0.#} KB" : $"{kb:0} KB";
		}
		double mb = kb / 1024.0;
		return mb < 100 ? $"{mb:0.##} MB" : $"{mb:0.#} MB";
	}

	public string FormatStageText(string? tierLabel = null, bool includePercent = true) {
		LocalizationService loc = LocalizationService.Instance;
		string prefix = string.IsNullOrWhiteSpace(tierLabel) ? string.Empty : $"{tierLabel} · ";
		int displayPercent = TotalBytes > 0 && BytesReceived > 0
			? Math.Clamp((int)Math.Round(BytesReceived * 100.0 / TotalBytes), 0, 100)
			: Progress;
		return Stage switch {
			CacheLoadingStage.Pending => $"{prefix}{loc.GetString(LocKeys.CacheStage_Waiting)}",
			CacheLoadingStage.Queued => $"{prefix}{loc.GetString(LocKeys.CacheStage_Queued)}",
			CacheLoadingStage.Connecting => $"{prefix}{loc.GetString(LocKeys.CacheStage_Connecting)}",
			CacheLoadingStage.ReadingCache => $"{prefix}{loc.GetString(LocKeys.CacheStage_ReadingCache)}",
			CacheLoadingStage.Decoding => TotalBytes > 0
				? $"{prefix}{loc.Format(LocKeys.CacheStage_DecodingWithSize, FormatBytes(TotalBytes))}"
				: $"{prefix}{loc.GetString(LocKeys.CacheStage_Decoding)}",
			CacheLoadingStage.Downloading => TotalBytes > 0
				? (includePercent
					? $"{prefix}{FormatBytes(BytesReceived)} / {FormatBytes(TotalBytes)} ({displayPercent}%)"
					: $"{prefix}{FormatBytes(BytesReceived)} / {FormatBytes(TotalBytes)}")
				: BytesReceived > 0
					? $"{prefix}{FormatBytes(BytesReceived)}"
					: $"{prefix}{loc.GetString(LocKeys.CacheStage_Downloading)}",
			CacheLoadingStage.Completed => string.Empty,
			CacheLoadingStage.Error => $"{prefix}{loc.GetString(LocKeys.CacheStage_FailedRetry)}",
			_ => $"{prefix}{loc.GetString(LocKeys.CacheStage_Loading)}",
		};
	}
}
