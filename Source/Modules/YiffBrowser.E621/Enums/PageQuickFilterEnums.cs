using System.ComponentModel;

namespace YiffBrowser.E621.Enums;

public enum PageMediaFilter {
	[Description("All media")] All = 0,
	[Description("Static images")] StaticImages = 1,
	[Description("Animated (GIF & video)")] Animated = 2,
	[Description("Videos only")] VideosOnly = 3,
	[Description("GIFs only")] GifsOnly = 4,
}

public enum PageDownloadFilter {
	[Description("All")] All = 0,
	[Description("Not downloaded")] NotDownloaded = 1,
	[Description("Downloaded")] Downloaded = 2,
}

public enum PageQuickSort {
	[Description("Default order")] Default = 0,
	[Description("Score (high to low)")] ScoreDesc = 1,
	[Description("Favorites (high to low)")] FavoritesDesc = 2,
	[Description("Resolution (high to low)")] ResolutionDesc = 3,
	[Description("File size (largest first)")] FileSizeDesc = 4,
	[Description("Newest first (ID)")] NewestFirst = 5,
}
