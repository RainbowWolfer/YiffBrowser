namespace YiffBrowser.FurAffinity.Models;

public enum FaSectionKind {
	Unknown = 0,
	Gallery = 1,
	Scraps = 2,
	Folder = 3,
}

public enum FaArchiveLayout {
	ArtistAndSection = 0,
	ArtistOnly = 1,
	Flat = 2,
}

public enum FaFileNameFormat {
	IdAndOriginal = 0,
	OriginalOnly = 1,
	IdOnly = 2,
}

public enum FaQueueItemState {
	Pending = 0,
	Downloading = 1,
	Completed = 2,
	Skipped = 3,
	Failed = 4,
	Cancelled = 5,
}

public enum FaWorkerState {
	Initializing = 0,
	Idle = 1,
	Running = 2,
	Paused = 3,
	NeedsVerification = 4,
	Error = 5,
}
