using Newtonsoft.Json;
using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Services;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Services;

public interface IAppProfileService : ISettingsServiceBase<AppProfileModel> {
	void ScheduleSave();
	void FlushSave();
}

public class AppProfileService : JsonSettingsServiceBase<AppProfileModel>, INoDependency, IAppProfileService {
	private readonly AppFolderConfig appFolderConfig;
	private readonly DebouncedAction debouncedSave;

	public AppProfileService(AppFolderConfig appFolderConfig) {
		this.appFolderConfig = appFolderConfig;
		debouncedSave = new DebouncedAction(TimeSpan.FromMilliseconds(500), EnqueueBackgroundSave);
	}

	public override string FilePath => appFolderConfig.AppProfileFilePath;
	public override AppProfileModel GetDefaultModel() => new();

	public void ScheduleSave() => debouncedSave.Schedule();

	public void FlushSave() {
		try {
			debouncedSave.Cancel();
			WriteSnapshotSynchronously();
		} catch {
			// Best-effort persistence; ignore IO failures.
		}
	}

	public override void SaveSettings() {
		debouncedSave.Cancel();
		WriteSnapshotSynchronously();
	}

	private void EnqueueBackgroundSave() {
		try {
			string json = JsonConvert.SerializeObject(Model, Formatting.Indented);
			BackgroundJsonFileWriter.EnqueueWrite(FilePath, json);
		} catch {
			// Best-effort persistence; ignore serialization/IO failures.
		}
	}

	private void WriteSnapshotSynchronously() {
		string json = JsonConvert.SerializeObject(Model, Formatting.Indented);
		BackgroundJsonFileWriter.WriteSynchronously(FilePath, json);
	}
}

/// <summary> map to self </summary>
[JsonObject]
public class AppProfileModel {
	/// <summary>Module name of the last focused window (e.g. "E621", "E6AI", "E926").</summary>
	public string? LastFocusedModule { get; set; }

	public List<ModuleWindowState> Windows { get; set; } = [];

	public List<ModuleSessionState> Modules { get; set; } = [];

	/// <summary>Per-module tab bookmark trees (tags + page favorites).</summary>
	public List<ModuleBookmarksState> ModuleBookmarks { get; set; } = [];

	/// <summary>Per-module recently closed tab batches.</summary>
	public List<ModuleClosedTabsState> ModuleClosedTabs { get; set; } = [];

	/// <summary>Per-module dock panel open/selected/collapsed state.</summary>
	public List<ModuleDockLayoutState> ModuleDockLayouts { get; set; } = [];

	/// <summary>Per-module block / highlight / tag-bookmark lists.</summary>
	public List<ModuleTagListsState> ModuleTagLists { get; set; } = [];

	/// <summary>Per-module explicitly hidden posts (persisted independently of tag blacklist display mode).</summary>
	public List<ModuleHiddenPostsState> ModuleHiddenPosts { get; set; } = [];

	/// <summary>Per-module posts exempted from tag blacklist rules.</summary>
	public List<ModuleExemptPostsState> ModuleExemptPosts { get; set; } = [];

	/// <summary>Per-module local post collections.</summary>
	public List<ModuleCollectionsState> ModuleCollections { get; set; } = [];

	/// <summary>Per-module recently viewed post history (bounded LRU per site).</summary>
	public List<ModuleViewedPostsState> ModuleViewedPosts { get; set; } = [];

	/// <summary>Per-module tag/query/pool subscriptions, 1-level groups, unseen IDs, and recent timeline snapshots.</summary>
	public List<ModuleSubscriptionsState> ModuleSubscriptions { get; set; } = [];

	/// <summary>Customizable quick search presets shown in the search popup. Null triggers built-in defaults.</summary>
	public List<QuickSearchPresetState>? QuickSearchPresets { get; set; }

	/// <summary>Layout and visibility of the video playback controls.</summary>
	public VideoControlsState VideoControls { get; set; } = new();

	/// <summary>Main tab strip dock side (0=Left, 1=Top, 2=Right, 3=Bottom).</summary>
	public int TabDock { get; set; } = (int)System.Windows.Controls.Dock.Top;

	/// <summary>Last used layout settings for the post detail view.</summary>
	public PostDetailLayoutState PostDetailLayout { get; set; } = new();
}

[JsonObject]
public class QuickSearchPresetState {
	public string Id { get; set; } = Guid.NewGuid().ToString("N");
	public string Name { get; set; } = string.Empty;
	public string Tags { get; set; } = string.Empty;
}

[JsonObject]
public class VideoControlsState {
	public bool AlwaysShowControls { get; set; }
	public VerticalPlacement ControlLocation { get; set; } = VerticalPlacement.Top;

	public bool ShowScrubberBar { get; set; } = true;
	public VerticalPlacement ScrubberBarLocation { get; set; } = VerticalPlacement.Top;
	public ScrubberBarHeight ScrubberBarHeight { get; set; } = ScrubberBarHeight.Px1;

	public TimeProgressFormat TimeProgressFormat { get; set; } = TimeProgressFormat.Time_Total;

	public bool ShowTimeDisplay { get; set; } = true;
	public bool NextPreviousFrameButton { get; set; } = true;
	public bool LoopButton { get; set; } = true;
	public bool ReversePlaybackButton { get; set; } = true;
	public bool SpeedButton { get; set; } = true;
	public bool VolumeButton { get; set; } = true;

	public int Volume { get; set; } = 100;
	public bool IsMuted { get; set; }
	public bool LoopPlayback { get; set; } = true;
	public double PlaybackSpeed { get; set; } = 1.0;
	public bool AllowSimultaneousPlayback { get; set; }
}

[JsonObject]
public class ModuleWindowState {
	public string Module { get; set; } = string.Empty;
	public bool IsOpen { get; set; }
	public double Left { get; set; }
	public double Top { get; set; }
	public double Width { get; set; } = 1270;
	public double Height { get; set; } = 800;
	/// <summary>Normal or Maximized (Minimized is never persisted as a launch target).</summary>
	public string WindowState { get; set; } = nameof(System.Windows.WindowState.Normal);
	public bool IsFullScreen { get; set; }
	public bool IsImmersiveFullScreen { get; set; }
	public double RestoreLeft { get; set; }
	public double RestoreTop { get; set; }
	public double RestoreWidth { get; set; } = 1270;
	public double RestoreHeight { get; set; } = 800;
}

[JsonObject]
public class ModuleSessionState {
	public string Module { get; set; } = string.Empty;
	public int SelectedTabIndex { get; set; }
	public bool? IsTabOverviewVisible { get; set; }
	public List<TabGroupState> TabGroups { get; set; } = [];
	public List<TabSessionState> Tabs { get; set; } = [];
}

[JsonObject]
public class TabGroupState {
	public string Id { get; set; } = Guid.NewGuid().ToString("N");
	public string Name { get; set; } = string.Empty;
	public string ColorHex { get; set; } = "#3B82F6";
	public bool IsCollapsed { get; set; }
}

[JsonObject]
public class TabSessionState {
	public string[] Tags { get; set; } = [];
	public int CurrentPage { get; set; } = 1;
	/// <summary>Optional e621ng ID cursor (e.g. <c>b1948201</c> or <c>a42000</c>) when <see cref="CurrentPage"/> exceeds numbered pagination (750).</summary>
	public string? PageCursor { get; set; }
	/// <summary>0=Search, 1=Pool, 2=Relations, 3=Set, 4=Collection. Missing/unknown deserializes as Search.</summary>
	public int Kind { get; set; }
	public int? PoolId { get; set; }
	public int? SetId { get; set; }
	public int? RelationsRootPostId { get; set; }
	/// <summary>Optional layout orientation for Relations graph tabs: 0=TopDown, 1=LeftRight.</summary>
	public int? RelationsLayout { get; set; }
	public string? CollectionId { get; set; }
	public string? CustomTitle { get; set; }
	public int[]? PinnedPostIds { get; set; }
	/// <summary>Optional owning tab group id matching <see cref="ModuleSessionState.TabGroups"/>.</summary>
	public string? GroupId { get; set; }
	/// <summary>Vertical scroll offset of the posts grid in this tab.</summary>
	public double? ListScrollOffset { get; set; }
	/// <summary>Non-null when this tab had a post detail open when the session was saved.</summary>
	public PostDetailSessionState? OpenPostDetail { get; set; }
}

[JsonObject]
public class PostDetailSessionState {
	public int PostId { get; set; }
	/// <summary>Video playback position in milliseconds; restored paused at this position.</summary>
	public long? VideoPositionMs { get; set; }
	/// <summary>Non-null when the user zoomed, panned, or rotated away from default Fit.</summary>
	public ImageViewportState? ImageViewport { get; set; }
	/// <summary>Per-tab detail layout snapshot.</summary>
	public PostDetailLayoutState? Layout { get; set; }
}

[JsonObject]
public class ImageViewportState {
	/// <summary>Zoom multiplier relative to FitScale (1.0 = fit to viewport).</summary>
	public double RelativeScale { get; set; } = 1;
	/// <summary>Normalized viewport center X in [0..1] of displayed image width.</summary>
	public double NormalizedX { get; set; } = 0.5;
	/// <summary>Normalized viewport center Y in [0..1] of displayed image height.</summary>
	public double NormalizedY { get; set; } = 0.5;
	/// <summary>Rotation angle in degrees (0, 90, 180, 270).</summary>
	public double Rotation { get; set; }
	public bool FlipHorizontal { get; set; }
	public bool FlipVertical { get; set; }
}

[JsonObject]
public class PostDetailLayoutState {
	public bool LeftSideExpanded { get; set; } = true;
	public double LeftSideWidth { get; set; } = 220;
	public bool RightSideExpanded { get; set; }
	public double RightSideWidth { get; set; } = 300;
	public bool ShowSlidePanel { get; set; }
	public int RightDockTabIndex { get; set; }
	public double SlideshowIntervalSeconds { get; set; } = 5;
	public bool SlideshowShuffle { get; set; }
	public ImageFitMode ImageFitMode { get; set; } = ImageFitMode.FitWindow;

	public PostDetailLayoutState Clone() => new() {
		LeftSideExpanded = LeftSideExpanded,
		LeftSideWidth = LeftSideWidth,
		RightSideExpanded = RightSideExpanded,
		RightSideWidth = RightSideWidth,
		ShowSlidePanel = ShowSlidePanel,
		RightDockTabIndex = RightDockTabIndex,
		SlideshowIntervalSeconds = SlideshowIntervalSeconds,
		SlideshowShuffle = SlideshowShuffle,
		ImageFitMode = ImageFitMode,
	};
}

[JsonObject]
public class ModuleBookmarksState {
	public string Module { get; set; } = string.Empty;
	public List<BookmarkNodeState> Roots { get; set; } = [];
}

[JsonObject]
public class BookmarkNodeState {
	public string Name { get; set; } = string.Empty;
	/// <summary>Null/empty (when <see cref="PoolId"/> is also null) means this node is a folder.</summary>
	public string[]? Tags { get; set; }
	public int? PoolId { get; set; }
	public int Page { get; set; } = 1;
	public int? LastSeenMaxPostId { get; set; }
	public int? LastSeenPostCount { get; set; }
	public int UnreadNewCount { get; set; }
	public List<BookmarkNodeState> Children { get; set; } = [];
}

[JsonObject]
public class ModuleClosedTabsState {
	public string Module { get; set; } = string.Empty;
	public List<ClosedTabBatchState> Batches { get; set; } = [];
}

[JsonObject]
public class ClosedTabBatchState {
	public Guid Id { get; set; }
	public DateTime ClosedAt { get; set; }
	public List<ClosedTabRecordState> Tabs { get; set; } = [];
}

[JsonObject]
public class ModuleDockLayoutState {
	public string Module { get; set; } = string.Empty;
	public List<string> OpenPanelIds { get; set; } = [];
	public string? SelectedPanelId { get; set; }
	public bool IsCollapsed { get; set; }
	public double Height { get; set; } = 300;
}

[JsonObject]
public class ClosedTabRecordState {
	public Guid Id { get; set; }
	public string[] Tags { get; set; } = [];
	public int Page { get; set; } = 1;
	public string? PageCursor { get; set; }
	public int Kind { get; set; }
	public int? PoolId { get; set; }
	public int? SetId { get; set; }
	public int? RelationsRootPostId { get; set; }
	public string? CollectionId { get; set; }
	public string? CustomTitle { get; set; }
	public int[]? PinnedPostIds { get; set; }
	public string? GroupId { get; set; }
}

[JsonObject]
public class ModuleCollectionsState {
	public string Module { get; set; } = string.Empty;
	public List<LocalCollectionState> Collections { get; set; } = [];
}

[JsonObject]
public class LocalCollectionState {
	public string Id { get; set; } = Guid.NewGuid().ToString("N");
	public string Name { get; set; } = string.Empty;
	public string Description { get; set; } = string.Empty;
	public List<int> PostIds { get; set; } = [];
	public DateTime CreatedAt { get; set; } = DateTime.Now;
	public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

[JsonObject]
public class ModuleHiddenPostsState {
	public string Module { get; set; } = string.Empty;
	public List<HiddenPostEntryState> Posts { get; set; } = [];
}

[JsonObject]
public class HiddenPostEntryState {
	public int PostId { get; set; }
	public string? PreviewUrl { get; set; }
	public string? Note { get; set; }
	public DateTime HiddenAt { get; set; } = DateTime.Now;
}

[JsonObject]
public class ModuleExemptPostsState {
	public string Module { get; set; } = string.Empty;
	public List<ExemptPostEntryState> Posts { get; set; } = [];
}

[JsonObject]
public class ExemptPostEntryState {
	public int PostId { get; set; }
	public string? PreviewUrl { get; set; }
	public string? Note { get; set; }
	public DateTime ExemptedAt { get; set; } = DateTime.Now;
}

[JsonObject]
public class ModuleViewedPostsState {
	public string Module { get; set; } = string.Empty;
	public List<ViewedPostEntryState> Posts { get; set; } = [];
}

[JsonObject]
public class ViewedPostEntryState {
	public int PostId { get; set; }
	public string? PreviewUrl { get; set; }
	public string? Artists { get; set; }
	public string? FileExt { get; set; }
	public int Rating { get; set; }
	public DateTime ViewedAt { get; set; } = DateTime.Now;
	public int ViewCount { get; set; } = 1;
}

[JsonObject]
public class ModuleSubscriptionsState {
	public string Module { get; set; } = string.Empty;
	public List<SubscriptionGroupState> Groups { get; set; } = [];
	public List<SubscriptionItemState> Items { get; set; } = [];
}

[JsonObject]
public class SubscriptionGroupState {
	public string Name { get; set; } = string.Empty;
	public bool IsCollapsed { get; set; }
}

[JsonObject]
public class SubscriptionItemState {
	public string Id { get; set; } = Guid.NewGuid().ToString("N");
	public string Tags { get; set; } = string.Empty;
	public int? PoolId { get; set; }
	public string? CustomTitle { get; set; }
	public string? ResolvedPoolTitle { get; set; }
	public string? ResolvedAlias { get; set; }
	public string? GroupName { get; set; }
	public bool NotifyOnUpdate { get; set; }
	public bool AutoDownload { get; set; }
	public string? CustomSubFolder { get; set; }
	public bool IgnoreBlacklist { get; set; }
	public bool IsPaused { get; set; }
	public bool IsPoolMissing { get; set; }
	public int BaselinePostId { get; set; }
	public int ZeroHitStreak { get; set; }
	public List<int> UnseenPostIds { get; set; } = [];
	public string? CoverThumbnailUrl { get; set; }
	public DateTime CreatedAt { get; set; } = DateTime.Now;
	public DateTime? LastCheckedAt { get; set; }
	public DateTime? LastUpdatedAt { get; set; }
	public List<DownloadedPostSnapshot> CachedPosts { get; set; } = [];
}
