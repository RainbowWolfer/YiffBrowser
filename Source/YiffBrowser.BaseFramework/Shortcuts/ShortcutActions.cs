using System.Windows.Input;
using YiffBrowser.BaseFramework.Localization;

namespace YiffBrowser.BaseFramework.Shortcuts;

public static class ShortcutActions {
	// Global
	public const string GlobalBossKey = "Global.BossKey";
	public const string GlobalToggleFullscreen = "Global.ToggleFullscreen";
	public const string GlobalToggleImmersiveFullscreen = "Global.ToggleImmersiveFullscreen";
	public const string GlobalCheatSheet = "Global.CheatSheet";
	public const string GlobalSearch = "Global.Search";
	public const string GlobalEditTabTags = "Global.EditTabTags";
	public const string GlobalNewTab = "Global.NewTab";
	public const string GlobalPasteQuickOpen = "Global.PasteQuickOpen";
	public const string GlobalCloseTab = "Global.CloseTab";
	public const string GlobalReopenClosedTab = "Global.ReopenClosedTab";
	public const string GlobalNextTab = "Global.NextTab";
	public const string GlobalPreviousTab = "Global.PreviousTab";
	public const string GlobalTabSwitcherNext = "Global.TabSwitcherNext";
	public const string GlobalTabSwitcherPrevious = "Global.TabSwitcherPrevious";
	public const string GlobalSwitchToTab1 = "Global.SwitchToTab1";
	public const string GlobalSwitchToTab2 = "Global.SwitchToTab2";
	public const string GlobalSwitchToTab3 = "Global.SwitchToTab3";
	public const string GlobalSwitchToTab4 = "Global.SwitchToTab4";
	public const string GlobalSwitchToTab5 = "Global.SwitchToTab5";
	public const string GlobalSwitchToTab6 = "Global.SwitchToTab6";
	public const string GlobalSwitchToTab7 = "Global.SwitchToTab7";
	public const string GlobalSwitchToTab8 = "Global.SwitchToTab8";
	public const string GlobalSwitchToLastTab = "Global.SwitchToLastTab";
	public const string GlobalTabOverview = "Global.TabOverview";
	public const string GlobalOpenDownloads = "Global.OpenDownloads";
	public const string GlobalOpenDownloadsLibrary = "Global.OpenDownloadsLibrary";
	public const string GlobalOpenSubscriptions = "Global.OpenSubscriptions";
	public const string GlobalOpenSettings = "Global.OpenSettings";
	public const string GlobalSwitchTheme = "Global.SwitchTheme";
	public const string GlobalOpenTagsPanel = "Global.OpenTagsPanel";
	public const string GlobalOpenPoolsPanel = "Global.OpenPoolsPanel";
	public const string GlobalOpenSearchHistoryPanel = "Global.OpenSearchHistoryPanel";
	public const string GlobalOpenClosedTabsPanel = "Global.OpenClosedTabsPanel";
	public const string GlobalOpenCollectionsPanel = "Global.OpenCollectionsPanel";
	public const string GlobalOpenViewedHistoryPanel = "Global.OpenViewedHistoryPanel";
	public const string GlobalToggleDockCollapse = "Global.ToggleDockCollapse";

	// Navigation & Scroll (Left-hand core)
	public const string NavUp = "Nav.Up";
	public const string NavDown = "Nav.Down";
	public const string NavLeft = "Nav.Left";
	public const string NavRight = "Nav.Right";
	public const string NavConfirm = "Nav.Confirm";
	public const string NavBack = "Nav.Back";
	public const string NavCancel = "Nav.Cancel";
	public const string NavForward = "Nav.Forward";
	public const string NavContextMenu = "Nav.ContextMenu";
	public const string NavScrollUp = "Nav.ScrollUp";
	public const string NavScrollDown = "Nav.ScrollDown";
	public const string NavScrollLeft = "Nav.ScrollLeft";
	public const string NavScrollRight = "Nav.ScrollRight";
	public const string NavScrollTop = "Nav.ScrollTop";
	public const string NavScrollBottom = "Nav.ScrollBottom";
	public const string NavNextRegion = "Nav.NextRegion";
	public const string NavPreviousRegion = "Nav.PreviousRegion";

	// Posts Grid
	public const string PostsToggleSelectCard = "Posts.ToggleSelectCard";
	public const string PostsToggleMultiSelect = "Posts.ToggleMultiSelect";
	public const string PostsSelectAll = "Posts.SelectAll";
	public const string PostsInvertSelection = "Posts.InvertSelection";
	public const string PostsClearSelection = "Posts.ClearSelection";
	public const string PostsPreviousPage = "Posts.PreviousPage";
	public const string PostsNextPage = "Posts.NextPage";
	public const string PostsJumpPage = "Posts.JumpPage";
	public const string PostsQuickFilter = "Posts.QuickFilter";
	public const string PostsRefresh = "Posts.Refresh";
	public const string PostsDownload = "Posts.Download";
	public const string PostsLocateLastViewed = "Posts.LocateLastViewed";
	public const string PostsCopyLink = "Posts.CopyLink";
	public const string PostsCopyImage = "Posts.CopyImage";
	public const string PostsOpenInBrowser = "Posts.OpenInBrowser";

	// Post Detail
	public const string DetailPreviousPost = "Detail.PreviousPost";
	public const string DetailNextPost = "Detail.NextPost";
	public const string DetailToggleLeftPanel = "Detail.ToggleLeftPanel";
	public const string DetailToggleRightPanel = "Detail.ToggleRightPanel";
	public const string DetailRightTabDescription = "Detail.RightTabDescription";
	public const string DetailRightTabComments = "Detail.RightTabComments";
	public const string DetailRightTabRelations = "Detail.RightTabRelations";
	public const string DetailPreviousRightTab = "Detail.PreviousRightTab";
	public const string DetailNextRightTab = "Detail.NextRightTab";
	public const string DetailToggleSlidePanel = "Detail.ToggleSlidePanel";
	public const string DetailToggleSlideshow = "Detail.ToggleSlideshow";
	public const string DetailToggleNotes = "Detail.ToggleNotes";
	public const string DetailToggleFavorite = "Detail.ToggleFavorite";
	public const string DetailVoteUp = "Detail.VoteUp";
	public const string DetailVoteDown = "Detail.VoteDown";
	public const string DetailDownload = "Detail.Download";
	public const string DetailToggleSelect = "Detail.ToggleSelect";
	public const string DetailCopyUrl = "Detail.CopyUrl";
	public const string DetailOpenInBrowser = "Detail.OpenInBrowser";
	public const string DetailReload = "Detail.Reload";

	// Image Viewer
	public const string ImageZoomIn = "Image.ZoomIn";
	public const string ImageZoomOut = "Image.ZoomOut";
	public const string ImagePanUp = "Image.PanUp";
	public const string ImagePanDown = "Image.PanDown";
	public const string ImagePanLeft = "Image.PanLeft";
	public const string ImagePanRight = "Image.PanRight";
	public const string ImageToggleFitActual = "Image.ToggleFitActual";
	public const string ImageFitToWindow = "Image.FitToWindow";
	public const string ImageFitWidth = "Image.FitWidth";
	public const string ImageActualSize = "Image.ActualSize";
	public const string ImageRotateLeft = "Image.RotateLeft";
	public const string ImageRotateRight = "Image.RotateRight";
	public const string ImageFlipHorizontal = "Image.FlipHorizontal";
	public const string ImageFlipVertical = "Image.FlipVertical";
	public const string ImageCopyImage = "Image.CopyImage";

	// Video Player
	public const string VideoPlayPause = "Video.PlayPause";
	public const string VideoSeekBackward = "Video.SeekBackward";
	public const string VideoSeekForward = "Video.SeekForward";
	public const string VideoPreviousFrame = "Video.PreviousFrame";
	public const string VideoNextFrame = "Video.NextFrame";
	public const string VideoVolumeUp = "Video.VolumeUp";
	public const string VideoVolumeDown = "Video.VolumeDown";
	public const string VideoToggleMute = "Video.ToggleMute";
	public const string VideoToggleLoop = "Video.ToggleLoop";
	public const string VideoToggleReverse = "Video.ToggleReverse";
	public const string VideoSpeedDown = "Video.SpeedDown";
	public const string VideoSpeedUp = "Video.SpeedUp";
	public const string VideoSpeedReset = "Video.SpeedReset";
	public const string VideoToggleAbLoop = "Video.ToggleAbLoop";
	public const string VideoToggleControls = "Video.ToggleControls";
	public const string VideoCopyFrame = "Video.CopyFrame";

	// Relations Graph
	public const string RelationsFitView = "Relations.FitView";
	public const string RelationsResetZoom = "Relations.ResetZoom";
	public const string RelationsToggleLayout = "Relations.ToggleLayout";
	public const string RelationsDownloadFocused = "Relations.DownloadFocused";
	public const string RelationsCopyLink = "Relations.CopyLink";
	public const string RelationsCopyImage = "Relations.CopyImage";
	public const string RelationsOpenInBrowser = "Relations.OpenInBrowser";
	public const string RelationsRefresh = "Relations.Refresh";
	public const string RelationsZoomIn = "Relations.ZoomIn";
	public const string RelationsZoomOut = "Relations.ZoomOut";
}

public static class ShortcutRegistry {
	private static ShortcutGesture K(Key key, ModifierKeys mods = ModifierKeys.None) => ShortcutGesture.FromKey(key, mods);
	private static ShortcutGesture M(ShortcutMouseButton btn, ModifierKeys mods = ModifierKeys.None) => ShortcutGesture.FromMouse(btn, mods);

	public static IReadOnlyList<ShortcutActionDefinition> All { get; } = [
		// ==================== NAVIGATION & SCROLL ====================
		new(ShortcutActions.NavUp, ShortcutScope.Navigation, "Move Up / Scroll Up", "Move selection cursor up in grids, lists, and menus, or scroll up in scrollable panels.", K(Key.W), K(Key.Up), SupportsRepeat: true),
		new(ShortcutActions.NavDown, ShortcutScope.Navigation, "Move Down / Scroll Down", "Move selection cursor down in grids, lists, and menus, or scroll down in scrollable panels.", K(Key.S), K(Key.Down), SupportsRepeat: true),
		new(ShortcutActions.NavLeft, ShortcutScope.Navigation, "Move Left / Collapse", "Move selection cursor left, close submenu, or scroll left.", K(Key.A), K(Key.Left), SupportsRepeat: true),
		new(ShortcutActions.NavRight, ShortcutScope.Navigation, "Move Right / Expand", "Move selection cursor right, open submenu, or scroll right.", K(Key.D), K(Key.Right), SupportsRepeat: true),
		new(ShortcutActions.NavConfirm, ShortcutScope.Navigation, "Confirm / Open", "Open focused post, execute focused menu item, or activate focused control.", K(Key.E), K(Key.Return)),
		new(ShortcutActions.NavBack, ShortcutScope.Navigation, "Back", "Navigate back one level: close context menu, exit post detail, exit tab overview, or return focus to main content.", K(Key.Q), M(ShortcutMouseButton.XButton1)),
		new(ShortcutActions.NavCancel, ShortcutScope.Navigation, "Cancel / Dismiss", "Dismiss menus, popups, overlays, selection, text focus, or exit the current view.", K(Key.Escape)),
		new(ShortcutActions.NavForward, ShortcutScope.Navigation, "Forward (Reopen Last Post)", "Reopen the last viewed post when browsing the posts grid.", K(Key.E, ModifierKeys.Alt), M(ShortcutMouseButton.XButton2)),
		new(ShortcutActions.NavContextMenu, ShortcutScope.Navigation, "Open Context Menu", "Open the context menu for the currently focused post, tag, or viewer.", K(Key.F), K(Key.Apps)),
		new(ShortcutActions.NavScrollUp, ShortcutScope.Navigation, "Scroll Up", "Scroll the active ScrollViewer up without changing selection.", K(Key.W, ModifierKeys.Shift), K(Key.PageUp), SupportsRepeat: true),
		new(ShortcutActions.NavScrollDown, ShortcutScope.Navigation, "Scroll Down", "Scroll the active ScrollViewer down without changing selection.", K(Key.S, ModifierKeys.Shift), K(Key.PageDown), SupportsRepeat: true),
		new(ShortcutActions.NavScrollLeft, ShortcutScope.Navigation, "Scroll Left", "Scroll the active ScrollViewer left without changing selection.", K(Key.A, ModifierKeys.Shift), null, SupportsRepeat: true),
		new(ShortcutActions.NavScrollRight, ShortcutScope.Navigation, "Scroll Right", "Scroll the active ScrollViewer right without changing selection.", K(Key.D, ModifierKeys.Shift), null, SupportsRepeat: true),
		new(ShortcutActions.NavScrollTop, ShortcutScope.Navigation, "Scroll to Top", "Jump to the top of the active ScrollViewer.", K(Key.W, ModifierKeys.Alt), K(Key.Home)),
		new(ShortcutActions.NavScrollBottom, ShortcutScope.Navigation, "Scroll to Bottom", "Jump to the bottom of the active ScrollViewer.", K(Key.S, ModifierKeys.Alt), K(Key.End)),
		new(ShortcutActions.NavNextRegion, ShortcutScope.Navigation, "Next Focus Region", "Cycle keyboard focus across Main Content, Left Tags, Right Details, and Bottom Dock.", K(Key.Tab)),
		new(ShortcutActions.NavPreviousRegion, ShortcutScope.Navigation, "Previous Focus Region", "Cycle keyboard focus backward across UI regions.", K(Key.Tab, ModifierKeys.Shift)),

		// ==================== GLOBAL ====================
		new(ShortcutActions.GlobalBossKey, ShortcutScope.Global, "Quick Blur / Boss Key", "Instantly blur and hide the current window.", K(Key.F9), K(Key.Oem3)),
		new(ShortcutActions.GlobalToggleFullscreen, ShortcutScope.Global, "Toggle Fullscreen", "Enter or exit borderless fullscreen mode for the current window.", K(Key.F11)),
		new(ShortcutActions.GlobalToggleImmersiveFullscreen, ShortcutScope.Global, "Toggle Immersive Fullscreen", "Enter or exit distraction-free fullscreen showing only the main media or content area.", K(Key.F12)),
		new(ShortcutActions.GlobalCheatSheet, ShortcutScope.Global, "Shortcut Cheat Sheet", "Show or hide the live keyboard shortcut reference overlay.", K(Key.F1), K(Key.OemQuestion, ModifierKeys.Shift)),
		new(ShortcutActions.GlobalSearch, ShortcutScope.Global, "Open Search", "Open and focus the tag search popup.", K(Key.F, ModifierKeys.Control), K(Key.OemQuestion)),
		new(ShortcutActions.GlobalEditTabTags, ShortcutScope.Global, "Edit Current Tab Tags", "Open the inline tag editor popup for the active search tab.", K(Key.F2)),
		new(ShortcutActions.GlobalNewTab, ShortcutScope.Global, "New Tab", "Open a new browsing tab.", K(Key.T, ModifierKeys.Control)),
		new(ShortcutActions.GlobalPasteQuickOpen, ShortcutScope.Global, "Paste & Quick Open", "Open a post, pool, set, or tag search from a URL or ID in the clipboard.", K(Key.V, ModifierKeys.Control)),
		new(ShortcutActions.GlobalCloseTab, ShortcutScope.Global, "Close Current Tab", "Close the currently active tab.", K(Key.W, ModifierKeys.Control)),
		new(ShortcutActions.GlobalReopenClosedTab, ShortcutScope.Global, "Reopen Closed Tab", "Restore the most recently closed tab batch.", K(Key.T, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.GlobalNextTab, ShortcutScope.Global, "Next Tab", "Immediately switch to the next tab in the tab bar.", K(Key.E, ModifierKeys.Control)),
		new(ShortcutActions.GlobalPreviousTab, ShortcutScope.Global, "Previous Tab", "Immediately switch to the previous tab in the tab bar.", K(Key.Q, ModifierKeys.Control)),
		new(ShortcutActions.GlobalTabSwitcherNext, ShortcutScope.Global, "Recent Tab Switcher (Next)", "Open the MRU tab switcher overlay and step to the next recently used tab (release Ctrl to switch).", K(Key.Tab, ModifierKeys.Control), SupportsRepeat: true),
		new(ShortcutActions.GlobalTabSwitcherPrevious, ShortcutScope.Global, "Recent Tab Switcher (Previous)", "Open the MRU tab switcher overlay and step backward through recently used tabs.", K(Key.Tab, ModifierKeys.Control | ModifierKeys.Shift), SupportsRepeat: true),
		new(ShortcutActions.GlobalSwitchToTab1, ShortcutScope.Global, "Switch to Tab 1", "Jump directly to the 1st tab.", K(Key.D1, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchToTab2, ShortcutScope.Global, "Switch to Tab 2", "Jump directly to the 2nd tab.", K(Key.D2, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchToTab3, ShortcutScope.Global, "Switch to Tab 3", "Jump directly to the 3rd tab.", K(Key.D3, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchToTab4, ShortcutScope.Global, "Switch to Tab 4", "Jump directly to the 4th tab.", K(Key.D4, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchToTab5, ShortcutScope.Global, "Switch to Tab 5", "Jump directly to the 5th tab.", K(Key.D5, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchToTab6, ShortcutScope.Global, "Switch to Tab 6", "Jump directly to the 6th tab.", K(Key.D6, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchToTab7, ShortcutScope.Global, "Switch to Tab 7", "Jump directly to the 7th tab.", K(Key.D7, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchToTab8, ShortcutScope.Global, "Switch to Tab 8", "Jump directly to the 8th tab.", K(Key.D8, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchToLastTab, ShortcutScope.Global, "Switch to Last Tab", "Jump directly to the last open tab.", K(Key.D9, ModifierKeys.Control)),
		new(ShortcutActions.GlobalTabOverview, ShortcutScope.Global, "Toggle Tab Overview", "Switch between the active tab and Tab Overview.", K(Key.O, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.GlobalOpenDownloads, ShortcutScope.Global, "Open Downloads", "Open the download manager window.", K(Key.J, ModifierKeys.Control)),
		new(ShortcutActions.GlobalOpenDownloadsLibrary, ShortcutScope.Global, "Open Local Downloads Library", "Open or focus the local downloaded media library tab.", K(Key.J, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.GlobalOpenSubscriptions, ShortcutScope.Global, "Open Subscriptions", "Open or focus the subscriptions timeline and management tab.", K(Key.S, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.GlobalOpenSettings, ShortcutScope.Global, "Open Settings", "Open the application settings dialog.", K(Key.OemComma, ModifierKeys.Control)),
		new(ShortcutActions.GlobalSwitchTheme, ShortcutScope.Global, "Switch Theme", "Toggle between Dark and Light theme.", K(Key.L, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.GlobalOpenTagsPanel, ShortcutScope.Global, "Tags Management Panel", "Open and focus the Tags Management dock panel.", K(Key.D1, ModifierKeys.Alt)),
		new(ShortcutActions.GlobalOpenPoolsPanel, ShortcutScope.Global, "Pools & Sets Panel", "Open and focus the Pools & Sets dock panel.", K(Key.D2, ModifierKeys.Alt)),
		new(ShortcutActions.GlobalOpenSearchHistoryPanel, ShortcutScope.Global, "Search History Panel", "Open and focus the Search History dock panel.", K(Key.D3, ModifierKeys.Alt)),
		new(ShortcutActions.GlobalOpenClosedTabsPanel, ShortcutScope.Global, "Closed Tabs Panel", "Open and focus the Closed Tabs dock panel.", K(Key.D4, ModifierKeys.Alt)),
		new(ShortcutActions.GlobalOpenCollectionsPanel, ShortcutScope.Global, "Collections Panel", "Open and focus the Local Collections dock panel.", K(Key.D5, ModifierKeys.Alt)),
		new(ShortcutActions.GlobalOpenViewedHistoryPanel, ShortcutScope.Global, "Viewed Posts Panel", "Open and focus the Recently Viewed Posts dock panel.", K(Key.D6, ModifierKeys.Alt)),
		new(ShortcutActions.GlobalToggleDockCollapse, ShortcutScope.Global, "Collapse / Expand Bottom Dock", "Toggle the collapsed state of the bottom dock area.", K(Key.Oem3, ModifierKeys.Alt)),

		// ==================== POSTS GRID ====================
		new(ShortcutActions.PostsToggleSelectCard, ShortcutScope.PostsGrid, "Toggle Card Selection", "Check or uncheck the focused post card (automatically enters multi-select mode).", K(Key.Space)),
		new(ShortcutActions.PostsToggleMultiSelect, ShortcutScope.PostsGrid, "Toggle Multi-Select Mode", "Enter or exit multi-select mode in the posts grid.", K(Key.V)),
		new(ShortcutActions.PostsSelectAll, ShortcutScope.PostsGrid, "Select All Posts", "Select all posts on the current page.", K(Key.A, ModifierKeys.Control)),
		new(ShortcutActions.PostsInvertSelection, ShortcutScope.PostsGrid, "Invert Selection", "Invert the current multi-selection on this page.", K(Key.I, ModifierKeys.Control)),
		new(ShortcutActions.PostsClearSelection, ShortcutScope.PostsGrid, "Clear Selection", "Clear all selected posts on this page.", K(Key.D, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.PostsPreviousPage, ShortcutScope.PostsGrid, "Previous Page", "Navigate to the previous page of results.", K(Key.Z), K(Key.Left, ModifierKeys.Alt)),
		new(ShortcutActions.PostsNextPage, ShortcutScope.PostsGrid, "Next Page", "Navigate to the next page of results.", K(Key.X), K(Key.Right, ModifierKeys.Alt)),
		new(ShortcutActions.PostsJumpPage, ShortcutScope.PostsGrid, "Jump to Page", "Open the page number jump popup.", K(Key.G, ModifierKeys.Control)),
		new(ShortcutActions.PostsQuickFilter, ShortcutScope.PostsGrid, "Filter Current Page", "Open and focus the in-page quick filter and local sort popup.", K(Key.F, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.PostsRefresh, ShortcutScope.PostsGrid, "Refresh Posts", "Reload posts on the current page.", K(Key.R), K(Key.F5)),
		new(ShortcutActions.PostsDownload, ShortcutScope.PostsGrid, "Download Focused / Selected", "Download selected posts (if any) or the currently focused post.", K(Key.C)),
		new(ShortcutActions.PostsLocateLastViewed, ShortcutScope.PostsGrid, "Locate Last Viewed Post", "Scroll to and focus the last viewed post in the grid.", K(Key.G)),
		new(ShortcutActions.PostsCopyLink, ShortcutScope.PostsGrid, "Copy Focused Post Link", "Copy the URL of the currently focused post.", K(Key.C, ModifierKeys.Control)),
		new(ShortcutActions.PostsCopyImage, ShortcutScope.PostsGrid, "Copy Focused Post Image", "Copy the full image (or video preview) of the currently focused post to the clipboard.", K(Key.C, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.PostsOpenInBrowser, ShortcutScope.PostsGrid, "Open Focused Post in Browser", "Open the currently focused post in the default web browser.", K(Key.O, ModifierKeys.Control)),

		// ==================== POST DETAIL ====================
		new(ShortcutActions.DetailPreviousPost, ShortcutScope.PostDetail, "Previous Post", "Switch to the previous post in the current list.", K(Key.A), K(Key.Left), SupportsRepeat: true),
		new(ShortcutActions.DetailNextPost, ShortcutScope.PostDetail, "Next Post", "Switch to the next post in the current list.", K(Key.D), K(Key.Right), SupportsRepeat: true),
		new(ShortcutActions.DetailToggleLeftPanel, ShortcutScope.PostDetail, "Toggle Left Panel (Tags / Bookmarks)", "Show or hide the tags side panel (or bookmarks in Tab Overview).", K(Key.B, ModifierKeys.Control)),
		new(ShortcutActions.DetailToggleRightPanel, ShortcutScope.PostDetail, "Toggle Right Panel (Details)", "Show or hide the description, comments, and relations panel.", K(Key.B, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.DetailRightTabDescription, ShortcutScope.PostDetail, "Right Panel: Description Tab", "Open the right panel and switch to the Description tab.", K(Key.D4)),
		new(ShortcutActions.DetailRightTabComments, ShortcutScope.PostDetail, "Right Panel: Comments Tab", "Open the right panel and switch to the Comments tab.", K(Key.D5)),
		new(ShortcutActions.DetailRightTabRelations, ShortcutScope.PostDetail, "Right Panel: Relations Tab", "Open the right panel and switch to the Relations tab.", K(Key.D6)),
		new(ShortcutActions.DetailPreviousRightTab, ShortcutScope.PostDetail, "Right Panel: Previous Tab", "Open the right panel and switch to the previous details tab.", K(Key.Q, ModifierKeys.Shift)),
		new(ShortcutActions.DetailNextRightTab, ShortcutScope.PostDetail, "Right Panel: Next Tab", "Open the right panel and switch to the next details tab.", K(Key.E, ModifierKeys.Shift)),
		new(ShortcutActions.DetailToggleSlidePanel, ShortcutScope.PostDetail, "Toggle Slide Filmstrip", "Show or hide the top post thumbnail strip.", K(Key.B)),
		new(ShortcutActions.DetailToggleSlideshow, ShortcutScope.PostDetail, "Toggle Slideshow", "Start or stop automatic slideshow playback.", K(Key.T)),
		new(ShortcutActions.DetailToggleNotes, ShortcutScope.PostDetail, "Toggle Image Notes", "Show or hide translation notes on images.", K(Key.N)),
		new(ShortcutActions.DetailToggleFavorite, ShortcutScope.PostDetail, "Toggle Favorite", "Favorite or unfavorite the current post.", K(Key.D1)),
		new(ShortcutActions.DetailVoteUp, ShortcutScope.PostDetail, "Vote Up", "Upvote the current post.", K(Key.D2)),
		new(ShortcutActions.DetailVoteDown, ShortcutScope.PostDetail, "Vote Down", "Downvote the current post.", K(Key.D3)),
		new(ShortcutActions.DetailDownload, ShortcutScope.PostDetail, "Quick Download Post", "Download the current post.", K(Key.C)),
		new(ShortcutActions.DetailToggleSelect, ShortcutScope.PostDetail, "Toggle Post Selection", "Mark or unmark the current post in multi-selection.", K(Key.V)),
		new(ShortcutActions.DetailCopyUrl, ShortcutScope.PostDetail, "Copy Post URL", "Copy the current post URL to the clipboard.", K(Key.C, ModifierKeys.Control)),
		new(ShortcutActions.DetailOpenInBrowser, ShortcutScope.PostDetail, "Open Post in Browser", "Open the current post in the default web browser.", K(Key.O, ModifierKeys.Control)),
		new(ShortcutActions.DetailReload, ShortcutScope.PostDetail, "Reload Post Detail", "Re-fetch current post metadata, tags, comments, relations, and reload media.", K(Key.F5), K(Key.R, ModifierKeys.Control)),

		// ==================== IMAGE VIEWER ====================
		new(ShortcutActions.ImageZoomIn, ShortcutScope.ImageViewer, "Zoom In", "Zoom into the image.", K(Key.W), K(Key.Up), SupportsRepeat: true),
		new(ShortcutActions.ImageZoomOut, ShortcutScope.ImageViewer, "Zoom Out", "Zoom out of the image.", K(Key.S), K(Key.Down), SupportsRepeat: true),
		new(ShortcutActions.ImagePanUp, ShortcutScope.ImageViewer, "Pan Up", "Pan upward while zoomed into an image.", K(Key.W, ModifierKeys.Shift), K(Key.Up, ModifierKeys.Shift), SupportsRepeat: true),
		new(ShortcutActions.ImagePanDown, ShortcutScope.ImageViewer, "Pan Down", "Pan downward while zoomed into an image.", K(Key.S, ModifierKeys.Shift), K(Key.Down, ModifierKeys.Shift), SupportsRepeat: true),
		new(ShortcutActions.ImagePanLeft, ShortcutScope.ImageViewer, "Pan Left", "Pan left while zoomed into an image.", K(Key.A, ModifierKeys.Shift), K(Key.Left, ModifierKeys.Shift), SupportsRepeat: true),
		new(ShortcutActions.ImagePanRight, ShortcutScope.ImageViewer, "Pan Right", "Pan right while zoomed into an image.", K(Key.D, ModifierKeys.Shift), K(Key.Right, ModifierKeys.Shift), SupportsRepeat: true),
		new(ShortcutActions.ImageToggleFitActual, ShortcutScope.ImageViewer, "Toggle Fit / Actual Size", "Switch between Fit to Window and 100% Actual Size.", K(Key.R), K(Key.D0)),
		new(ShortcutActions.ImageFitToWindow, ShortcutScope.ImageViewer, "Fit to Window", "Reset zoom and center the image to fit the viewport.", K(Key.R, ModifierKeys.Alt)),
		new(ShortcutActions.ImageFitWidth, ShortcutScope.ImageViewer, "Toggle Fit Width (Comic Mode)", "Fit image to viewport width aligned to the top across posts.", K(Key.R, ModifierKeys.Shift)),
		new(ShortcutActions.ImageActualSize, ShortcutScope.ImageViewer, "Actual Size (100%)", "Zoom image to 1:1 native pixel size.", K(Key.D0, ModifierKeys.Control)),
		new(ShortcutActions.ImageRotateLeft, ShortcutScope.ImageViewer, "Rotate Left 90°", "Rotate the image counter-clockwise by 90 degrees.", K(Key.Z)),
		new(ShortcutActions.ImageRotateRight, ShortcutScope.ImageViewer, "Rotate Right 90°", "Rotate the image clockwise by 90 degrees.", K(Key.X)),
		new(ShortcutActions.ImageFlipHorizontal, ShortcutScope.ImageViewer, "Flip Horizontally", "Mirror the current image left to right.", K(Key.H)),
		new(ShortcutActions.ImageFlipVertical, ShortcutScope.ImageViewer, "Flip Vertically", "Mirror the current image top to bottom.", K(Key.H, ModifierKeys.Shift)),
		new(ShortcutActions.ImageCopyImage, ShortcutScope.ImageViewer, "Copy Image", "Copy the current image bitmap to the clipboard.", K(Key.C, ModifierKeys.Control | ModifierKeys.Shift)),

		// ==================== VIDEO PLAYER ====================
		new(ShortcutActions.VideoPlayPause, ShortcutScope.VideoPlayer, "Play / Pause", "Toggle video playback.", K(Key.Space), K(Key.E)),
		new(ShortcutActions.VideoSeekBackward, ShortcutScope.VideoPlayer, "Seek Backward (5s)", "Jump backward 5 seconds.", K(Key.Z), K(Key.A, ModifierKeys.Shift), SupportsRepeat: true),
		new(ShortcutActions.VideoSeekForward, ShortcutScope.VideoPlayer, "Seek Forward (5s)", "Jump forward 5 seconds.", K(Key.X), K(Key.D, ModifierKeys.Shift), SupportsRepeat: true),
		new(ShortcutActions.VideoPreviousFrame, ShortcutScope.VideoPlayer, "Previous Frame", "Step backward by one video frame.", K(Key.A, ModifierKeys.Control), K(Key.OemComma), SupportsRepeat: true),
		new(ShortcutActions.VideoNextFrame, ShortcutScope.VideoPlayer, "Next Frame", "Step forward by one video frame.", K(Key.D, ModifierKeys.Control), K(Key.OemPeriod), SupportsRepeat: true),
		new(ShortcutActions.VideoVolumeUp, ShortcutScope.VideoPlayer, "Volume Up", "Increase playback volume by 5%.", K(Key.W), K(Key.Up), SupportsRepeat: true),
		new(ShortcutActions.VideoVolumeDown, ShortcutScope.VideoPlayer, "Volume Down", "Decrease playback volume by 5%.", K(Key.S), K(Key.Down), SupportsRepeat: true),
		new(ShortcutActions.VideoToggleMute, ShortcutScope.VideoPlayer, "Toggle Mute", "Mute or unmute video audio.", K(Key.M)),
		new(ShortcutActions.VideoToggleLoop, ShortcutScope.VideoPlayer, "Toggle Loop", "Enable or disable video loop playback.", K(Key.L)),
		new(ShortcutActions.VideoToggleReverse, ShortcutScope.VideoPlayer, "Toggle Reverse Playback", "Play the video in reverse or normal direction.", K(Key.R, ModifierKeys.Shift)),
		new(ShortcutActions.VideoSpeedDown, ShortcutScope.VideoPlayer, "Decrease Playback Speed", "Slow down video playback to the previous speed step.", K(Key.OemOpenBrackets)),
		new(ShortcutActions.VideoSpeedUp, ShortcutScope.VideoPlayer, "Increase Playback Speed", "Speed up video playback to the next speed step.", K(Key.OemCloseBrackets)),
		new(ShortcutActions.VideoSpeedReset, ShortcutScope.VideoPlayer, "Reset Playback Speed (1x)", "Reset video playback speed back to normal 1x.", K(Key.Back)),
		new(ShortcutActions.VideoToggleAbLoop, ShortcutScope.VideoPlayer, "Cycle A-B Segment Loop", "Set loop point A, set point B to loop the segment, or clear A-B loop.", K(Key.G), K(Key.L, ModifierKeys.Shift)),
		new(ShortcutActions.VideoToggleControls, ShortcutScope.VideoPlayer, "Toggle Playback Bar", "Show or hide the video playback controls.", K(Key.H)),
		new(ShortcutActions.VideoCopyFrame, ShortcutScope.VideoPlayer, "Copy Current Video Frame", "Capture the current video frame (or poster preview) to the clipboard.", K(Key.C, ModifierKeys.Control | ModifierKeys.Shift)),

		// ==================== RELATIONS GRAPH ====================
		new(ShortcutActions.RelationsFitView, ShortcutScope.RelationsGraph, "Fit Graph to View", "Center and fit the entire relations graph into view.", K(Key.R), K(Key.Home)),
		new(ShortcutActions.RelationsResetZoom, ShortcutScope.RelationsGraph, "Reset Graph Zoom", "Reset graph zoom to 100%.", K(Key.D0), K(Key.D0, ModifierKeys.Control)),
		new(ShortcutActions.RelationsToggleLayout, ShortcutScope.RelationsGraph, "Toggle Graph Layout Direction", "Switch the relations graph between Top-Down and Left-Right layout.", K(Key.L)),
		new(ShortcutActions.RelationsDownloadFocused, ShortcutScope.RelationsGraph, "Download Focused Node", "Download the currently focused post node in the relations graph.", K(Key.C)),
		new(ShortcutActions.RelationsCopyLink, ShortcutScope.RelationsGraph, "Copy Focused Node Link", "Copy the post URL of the currently focused node.", K(Key.C, ModifierKeys.Control)),
		new(ShortcutActions.RelationsCopyImage, ShortcutScope.RelationsGraph, "Copy Focused Node Image", "Copy the image of the currently focused node to the clipboard.", K(Key.C, ModifierKeys.Control | ModifierKeys.Shift)),
		new(ShortcutActions.RelationsOpenInBrowser, ShortcutScope.RelationsGraph, "Open Focused Node in Browser", "Open the currently focused node in the default web browser.", K(Key.O, ModifierKeys.Control)),
		new(ShortcutActions.RelationsRefresh, ShortcutScope.RelationsGraph, "Refresh Relations Graph", "Reload the relationship tree from the server.", K(Key.F5)),
		new(ShortcutActions.RelationsZoomIn, ShortcutScope.RelationsGraph, "Zoom In Graph", "Zoom into the relations graph canvas.", K(Key.OemPlus), K(Key.Add), SupportsRepeat: true),
		new(ShortcutActions.RelationsZoomOut, ShortcutScope.RelationsGraph, "Zoom Out Graph", "Zoom out of the relations graph canvas.", K(Key.OemMinus), K(Key.Subtract), SupportsRepeat: true),
	];

	private static readonly Dictionary<string, ShortcutActionDefinition> ById =
		All.ToDictionary(d => d.Id, StringComparer.Ordinal);

	public static ShortcutActionDefinition? Find(string actionId) =>
		ById.TryGetValue(actionId, out ShortcutActionDefinition? def) ? def : null;

	public static string GetScopeDisplayName(ShortcutScope scope) => scope switch {
		ShortcutScope.Navigation => "Navigation & Scroll",
		ShortcutScope.Global => "Global & Tabs",
		ShortcutScope.PostsGrid => "Posts Grid",
		ShortcutScope.PostDetail => "Post Detail",
		ShortcutScope.ImageViewer => "Image Viewer",
		ShortcutScope.VideoPlayer => "Video Player",
		ShortcutScope.RelationsGraph => "Relations Graph",
		_ => scope.ToString(),
	};

	public static string GetLocalizedScopeDisplayName(ShortcutScope scope) {
		string key = $"Shortcut.Scope.{scope}";
		string value = LocalizationService.Instance.GetString(key);
		return string.Equals(value, key, StringComparison.Ordinal) ? GetScopeDisplayName(scope) : value;
	}

	/// <summary>
	/// Returns true when two scopes can be active simultaneously and therefore share a conflict domain.
	/// Navigation is a generic baseline layer that viewer-specific scopes (PostDetail, ImageViewer,
	/// VideoPlayer, RelationsGraph) intentionally override when the viewer has focus.
	/// </summary>
	public static bool ScopesConflict(ShortcutScope a, ShortcutScope b) {
		if (a == b) {
			return true;
		}
		if (a == ShortcutScope.Global || b == ShortcutScope.Global) {
			return true;
		}
		if ((a == ShortcutScope.Navigation && b == ShortcutScope.PostsGrid)
			|| (b == ShortcutScope.Navigation && a == ShortcutScope.PostsGrid)) {
			return true;
		}
		if ((a == ShortcutScope.PostDetail && b is ShortcutScope.ImageViewer or ShortcutScope.VideoPlayer)
			|| (b == ShortcutScope.PostDetail && a is ShortcutScope.ImageViewer or ShortcutScope.VideoPlayer)) {
			return true;
		}
		return false;
	}
}
