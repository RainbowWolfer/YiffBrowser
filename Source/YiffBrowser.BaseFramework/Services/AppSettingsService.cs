using Newtonsoft.Json;
using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Services;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Shortcuts;

namespace YiffBrowser.BaseFramework.Services;


public interface IAppSettingsService : ISettingsServiceBase<AppSettingsModel> {

}

public class AppSettingsService : JsonSettingsServiceBase<AppSettingsModel>, INoDependency, IAppSettingsService {
	public static AppSettingsService Instance { get => field!; private set; }

	private readonly AppFolderConfig appFolderConfig;

	public AppSettingsService(AppFolderConfig appFolderConfig) {
		Instance = this;
		this.appFolderConfig = appFolderConfig;
	}

	public override string FilePath => appFolderConfig.AppSettingsFilePath;
	public override AppSettingsModel GetDefaultModel() => new();
}



/// <summary> map to self </summary>
[JsonObject]
public class AppSettingsModel {
	public const int DefaultPostsPerPage = 75;
	public const int MinPostsPerPage = 1;
	public const int MaxPostsPerPage = 320;
	public static double MinPostsPerPageDouble => MinPostsPerPage;
	public static double MaxPostsPerPageDouble => MaxPostsPerPage;

	public const int DefaultCommentsPerPage = 25;
	public const int MinCommentsPerPage = 10;
	public const int MaxCommentsPerPage = 320;
	public static double MinCommentsPerPageDouble => MinCommentsPerPage;
	public static double MaxCommentsPerPageDouble => MaxCommentsPerPage;

	public static int NormalizePostsPerPage(int value) =>
		value <= 0 ? DefaultPostsPerPage : Math.Clamp(value, MinPostsPerPage, MaxPostsPerPage);

	public static int NormalizeCommentsPerPage(int value) =>
		value <= 0 ? DefaultCommentsPerPage : Math.Clamp(value, MinCommentsPerPage, MaxCommentsPerPage);

	public bool EnableTrayIcon { get; set; } = true;

	public AppThemeMode ThemeMode { get; set; } = AppThemeMode.FollowSystem;

	public string Language { get; set; } = AppLanguageCodes.Auto;

	public ListPaginationMode PostsPaginationMode { get; set; } = ListPaginationMode.Paginator;

	public int PostsPerPage { get; set; } = DefaultPostsPerPage;

	public ListPaginationMode CommentsPaginationMode { get; set; } = ListPaginationMode.Paginator;

	public int CommentsPerPage { get; set; } = DefaultCommentsPerPage;

	public double PostItemWidth { get; set; } = 396;

	public bool ShowImageNotes { get; set; } = true;

	public string DownloadFolderPath { get; set; } = string.Empty;

	public int MaxConcurrentDownloads { get; set; } = 3;

	public FileCollisionBehaviorType FileCollisionBehavior { get; set; } = FileCollisionBehaviorType.SkipIfSameSize;

	public bool IsGroupBySearchedTags { get; set; }
	public bool IsGroupByAuthorTagOnly { get; set; }

	public string FileNameTemplate { get; set; } = "<id>";

	public bool ExportTagSidecar { get; set; }

	public PreviewQuality PreviewQuality { get; set; } = PreviewQuality.Sample;

	public DetailPrefetchMode DetailPrefetchMode { get; set; } = DetailPrefetchMode.ImagesAndVideos;

	/// <summary>Off by default. When on, preview/sample/file bytes are kept under <see cref="MediaCacheFolder"/>.</summary>
	public bool EnableMediaCache { get; set; }

	/// <summary>Empty uses <c>%LocalAppData%\YiffBrowser\MediaCache</c>.</summary>
	public string MediaCacheFolder { get; set; } = string.Empty;

	/// <summary>0 means the built-in default (32 GiB).</summary>
	public long MediaCacheMaxBytes { get; set; } = MediaDiskCache.DefaultMaxBytes;

	/// <summary>RAM for decoded images and in-memory videos that nothing shows any more. 0 means unlimited.</summary>
	public int MediaMemoryLimitMegabytes { get; set; } = MediaMemoryCache.DefaultLimitMegabytes;

	public GifAutoPlayType GifAutoPlayType { get; set; } = GifAutoPlayType.WhenMouseOver;

	public PostCardTypeBadgeMode PostCardTypeBadgeMode { get; set; } = PostCardTypeBadgeMode.AnimatedOnly;

	public MediaCursorAutoHideMode MediaCursorAutoHideMode { get; set; } = MediaCursorAutoHideMode.Always;

	public BlacklistDisplayMode BlacklistDisplayMode { get; set; } = BlacklistDisplayMode.Overlay;

	public bool ShowViewedPostBadge { get; set; } = true;

	public SubscriptionSyncInterval SubscriptionSyncInterval { get; set; } = SubscriptionSyncInterval.Every60Minutes;

	/// <summary>Off: group all site windows under AppIcon with site badge overlay. On: separate taskbar icon per site.</summary>
	public bool SeparateTaskbarIcons { get; set; }

	public ProxyMode ProxyMode { get; set; } = ProxyMode.System;
	public string ProxyHost { get; set; } = "127.0.0.1";
	public int ProxyPort { get; set; } = 7890;
	public string ProxyUsername { get; set; } = string.Empty;
	public string ProxyPassword { get; set; } = string.Empty;

	public ShortcutSettingsModel Shortcuts { get; set; } = new();
}

