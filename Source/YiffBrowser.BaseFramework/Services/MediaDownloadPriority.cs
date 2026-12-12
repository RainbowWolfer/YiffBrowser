namespace YiffBrowser.BaseFramework.Services;

/// <summary>
/// Lower numeric value runs first. Detail media should always beat grid cards and avatars.
/// </summary>
public enum MediaDownloadPriority {
	Critical = 0,
	Visible = 1,
	Background = 2,
	Deferred = 3,
}
