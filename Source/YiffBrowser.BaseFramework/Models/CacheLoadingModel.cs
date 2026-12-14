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

	public string FormatStageText(string? tierLabel = null) {
		string prefix = string.IsNullOrWhiteSpace(tierLabel) ? string.Empty : $"{tierLabel} · ";
		return Stage switch {
			CacheLoadingStage.Pending => $"{prefix}Waiting...",
			CacheLoadingStage.Queued => $"{prefix}Queued",
			CacheLoadingStage.Connecting => $"{prefix}Initializing...",
			CacheLoadingStage.ReadingCache => $"{prefix}Loading cache...",
			CacheLoadingStage.Decoding => TotalBytes > 0
				? $"{prefix}Decoding ({FormatBytes(TotalBytes)})..."
				: $"{prefix}Decoding...",
			CacheLoadingStage.Downloading => TotalBytes > 0
				? $"{prefix}{FormatBytes(BytesReceived)} / {FormatBytes(TotalBytes)} ({Progress}%)"
				: BytesReceived > 0
					? $"{prefix}{FormatBytes(BytesReceived)}"
					: $"{prefix}Downloading...",
			CacheLoadingStage.Completed => string.Empty,
			CacheLoadingStage.Error => $"{prefix}Failed (click to retry)",
			_ => $"{prefix}Loading...",
		};
	}
}
