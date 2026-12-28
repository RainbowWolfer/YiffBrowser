using System.Windows;
using System.Windows.Input;
using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Controls;

namespace YiffBrowser.E621.Tests;

public class ShortcutSystemTests {
#pragma warning disable CS0067
	private sealed class InMemorySettingsService : IAppSettingsService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppSettingsModel Model { get; set; } = new();
		public bool SaveCalled { get; private set; }
		public AppSettingsModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() => SaveCalled = true;
		public Task SaveSettingsAsync() {
			SaveCalled = true;
			return Task.CompletedTask;
		}
		public void ResetSettings() => Model = new();
	}

	private sealed class InMemoryProfileService : IAppProfileService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppProfileModel Model { get; set; } = new();
		public bool SaveCalled { get; private set; }
		public AppProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() => SaveCalled = true;
		public Task SaveSettingsAsync() {
			SaveCalled = true;
			return Task.CompletedTask;
		}
		public void ResetSettings() => Model = new();
		public void ScheduleSave() { }
		public void FlushSave() { }
	}

	private sealed class InMemoryVideoControlsService : IVideoControlsService {
		public VideoControlsParameters Parameters { get; } = new();
	}

	[Fact]
	public void DefaultKeymap_HasUniqueIdsAndZeroConflicts() {
		HashSet<string> ids = new(StringComparer.Ordinal);
		foreach (ShortcutActionDefinition def in ShortcutRegistry.All) {
			Assert.True(ids.Add(def.Id), $"Duplicate action ID: {def.Id}");
			Assert.False(string.IsNullOrWhiteSpace(def.Title));
			Assert.False(string.IsNullOrWhiteSpace(def.Description));
		}

		Dictionary<string, ShortcutBindingPair> effective = ShortcutService.BuildEffectiveMap(null);
		IReadOnlyList<ShortcutConflict> conflicts = ShortcutService.FindConflicts(effective);
		Assert.Empty(conflicts);
	}

	[Fact]
	public void ShortcutGesture_KeyAndMouseMatchingAndDisplay() {
		ShortcutGesture bareModifier = ShortcutGesture.FromKey(Key.LeftCtrl, ModifierKeys.Control);
		Assert.True(bareModifier.IsEmpty);

		ShortcutGesture chord = ShortcutGesture.FromKey(Key.B, ModifierKeys.Control | ModifierKeys.Shift);
		Assert.False(chord.IsEmpty);
		Assert.Equal("Ctrl+Shift+B", chord.ToDisplayString());
		Assert.True(chord.MatchesKey(Key.B, ModifierKeys.Control | ModifierKeys.Shift));
		Assert.False(chord.MatchesKey(Key.B, ModifierKeys.Control));

		ShortcutGesture mouseFwd = ShortcutGesture.FromMouse(ShortcutMouseButton.XButton2);
		Assert.Equal("Mouse Forward", mouseFwd.ToDisplayString());
		Assert.True(mouseFwd.MatchesMouse(MouseButton.XButton2, ModifierKeys.None));
		Assert.False(mouseFwd.MatchesMouse(MouseButton.XButton1, ModifierKeys.None));
		Assert.False(mouseFwd.MatchesMouse(MouseButton.Left, ModifierKeys.None));
	}

	[Fact]
	public void ShortcutService_RebindClearConflictAndReset() {
		InMemorySettingsService settings = new();
		ShortcutService svc = new(settings);

		// Default NavUp is W / Up and supports repeat
		Assert.True(svc.MatchesKey(ShortcutActions.NavUp, Key.W, ModifierKeys.None, isRepeat: true));
		Assert.True(svc.MatchesKey(ShortcutActions.NavUp, Key.Up, ModifierKeys.None, isRepeat: true));
		// Default NavBack supports Q and Mouse Back (XButton1); NavCancel supports Esc; NavForward supports Mouse Forward (XButton2)
		Assert.True(svc.MatchesKey(ShortcutActions.NavBack, Key.Q, ModifierKeys.None));
		Assert.True(svc.MatchesMouse(ShortcutActions.NavBack, MouseButton.XButton1, ModifierKeys.None));
		Assert.True(svc.MatchesKey(ShortcutActions.NavCancel, Key.Escape, ModifierKeys.None));
		Assert.True(svc.MatchesMouse(ShortcutActions.NavForward, MouseButton.XButton2, ModifierKeys.None));
		// Confirm does NOT support repeat
		Assert.True(svc.MatchesKey(ShortcutActions.NavConfirm, Key.E, ModifierKeys.None, isRepeat: false));
		Assert.False(svc.MatchesKey(ShortcutActions.NavConfirm, Key.E, ModifierKeys.None, isRepeat: true));

		// Explicitly clear Secondary on NavUp and rebind Primary to I
		Dictionary<string, ShortcutBindingPair> map = new(svc.CreateEffectiveSnapshot(), StringComparer.Ordinal);
		map[ShortcutActions.NavUp] = new ShortcutBindingPair(ShortcutGesture.FromKey(Key.I), null);
		ShortcutSettingsModel overrides = ShortcutService.ExtractOverrides(map);
		svc.ApplyOverrides(overrides, saveSettings: true);

		Assert.True(settings.SaveCalled);
		Assert.True(svc.MatchesKey(ShortcutActions.NavUp, Key.I, ModifierKeys.None));
		Assert.False(svc.MatchesKey(ShortcutActions.NavUp, Key.W, ModifierKeys.None));
		Assert.False(svc.MatchesKey(ShortcutActions.NavUp, Key.Up, ModifierKeys.None));

		// Introduce a conflict in overlapping scopes (PostDetail vs ImageViewer)
		map[ShortcutActions.DetailToggleNotes] = new ShortcutBindingPair(ShortcutGesture.FromKey(Key.Z));
		IReadOnlyList<ShortcutConflict> conflicts = ShortcutService.FindConflicts(map);
		Assert.Contains(conflicts, c => c.ActionId == ShortcutActions.DetailToggleNotes && c.ConflictingActionId == ShortcutActions.ImageRotateLeft);

		// Reset restores defaults and clears overrides
		svc.ResetAll(saveSettings: true);
		Assert.Empty(settings.Model.Shortcuts.Bindings);
		Assert.True(svc.MatchesKey(ShortcutActions.NavUp, Key.W, ModifierKeys.None));
	}

	[Fact]
	public void SpatialNeighbor_NavigatesMasonryGridAccurately() {
		// 3-column masonry layout:
		// Col 0: [0] (0,0,100,120), [3] (0,130,100,100)
		// Col 1: [1] (110,0,100,80), [4] (110,90,100,140)
		// Col 2: [2] (220,0,100,150), [5] (220,160,100,80)
		Rect[] cards = [
			new(0, 0, 100, 120),
			new(110, 0, 100, 80),
			new(220, 0, 100, 150),
			new(0, 130, 100, 100),
			new(110, 90, 100, 140),
			new(220, 160, 100, 80),
		];

		Assert.Equal(3, LeftHandNavigationHelper.FindSpatialNeighbor(cards, 0, NavDirection.Down));
		Assert.Equal(0, LeftHandNavigationHelper.FindSpatialNeighbor(cards, 3, NavDirection.Up));
		Assert.Equal(1, LeftHandNavigationHelper.FindSpatialNeighbor(cards, 0, NavDirection.Right));
		Assert.Equal(2, LeftHandNavigationHelper.FindSpatialNeighbor(cards, 1, NavDirection.Right));
		Assert.Equal(0, LeftHandNavigationHelper.FindSpatialNeighbor(cards, 1, NavDirection.Left));
		// Row edge Right on index 2 wraps linearly to index 3
		Assert.Equal(3, LeftHandNavigationHelper.FindSpatialNeighbor(cards, 2, NavDirection.Right));
	}

	[Fact]
	public void SettingsPackage_ExportExcludesCredentials_AndImportMergeVsReplaceWorks() {
		InMemorySettingsService srcSettings = new();
		srcSettings.Model.ThemeMode = AppThemeMode.Dark;
		srcSettings.Model.ProxyUsername = "secret-user";
		srcSettings.Model.ProxyPassword = "secret-password";
		InMemoryProfileService srcProfile = new();
		srcProfile.Model.QuickSearchPresets = [
			new() { Name = "Hot", Tags = "order:rank" },
			new() { Name = "Custom", Tags = "wolf score:>=50" },
		];
		srcProfile.Model.ModuleBookmarks = [
			new() {
				Module = "E621",
				Roots = [new() { Name = "Wolves", Tags = ["wolf"], Page = 1 }],
			},
		];
		srcProfile.Model.ModuleTagLists = [
			new() {
				Module = "E621",
				SyncedUser = "my_account",
				BlockGroups = [new() { Name = "Local", Rules = ["gore", "scat"] }],
			},
		];
		InMemoryVideoControlsService srcVideo = new();
		srcVideo.Parameters.Volume = 42;
		srcVideo.Parameters.AllowSimultaneousPlayback = true;
		ShortcutService srcShortcuts = new(srcSettings);
		srcShortcuts.ApplyOverrides(new ShortcutSettingsModel {
			Bindings = { [ShortcutActions.GlobalBossKey] = new ShortcutBindingPair(ShortcutGesture.FromKey(Key.F10)) },
		}, saveSettings: false);

		SettingsPackageService exporter = new(srcSettings, srcProfile, srcVideo, srcShortcuts);
		SettingsPackageModel exported = exporter.CreatePackage(SettingsPackageSections.All);
		string json = exporter.SerializePackage(exported);

		// Sensitive fields must never leak
		Assert.DoesNotContain("secret-password", json);
		Assert.DoesNotContain("secret-user", json);
		Assert.DoesNotContain("my_account", json);

		// Import into destination with existing data using MergeDeduplicate
		InMemorySettingsService dstSettings = new();
		dstSettings.Model.ProxyPassword = "keep-my-password";
		InMemoryProfileService dstProfile = new();
		dstProfile.Model.QuickSearchPresets = [
			new() { Name = "Hot", Tags = "order:rank" },
			new() { Name = "Existing", Tags = "fox" },
		];
		dstProfile.Model.ModuleBookmarks = [
			new() {
				Module = "E621",
				Roots = [new() { Name = "Foxes", Tags = ["fox"], Page = 1 }],
			},
		];
		dstProfile.Model.ModuleTagLists = [
			new() {
				Module = "E621",
				SyncedUser = "dest_user",
				BlockGroups = [new() { Name = "Local", Rules = ["gore", "vore"] }],
			},
		];
		InMemoryVideoControlsService dstVideo = new();
		ShortcutService dstShortcuts = new(dstSettings);

		SettingsPackageService importer = new(dstSettings, dstProfile, dstVideo, dstShortcuts);
		SettingsPackageModel parsed = importer.DeserializePackage(json);
		SettingsImportSummary summary = importer.ImportPackage(parsed, SettingsPackageSections.All, ListImportMode.MergeDeduplicate);

		Assert.Equal(SettingsPackageSections.All, summary.ImportedSections);
		Assert.Equal(AppThemeMode.Dark, dstSettings.Model.ThemeMode);
		Assert.Equal("keep-my-password", dstSettings.Model.ProxyPassword);
		Assert.True(dstShortcuts.MatchesKey(ShortcutActions.GlobalBossKey, Key.F10, ModifierKeys.None));
		Assert.Equal(42, dstVideo.Parameters.Volume);
		Assert.True(dstVideo.Parameters.AllowSimultaneousPlayback);

		// Merged presets: Hot (deduped), Existing, Custom => 3 total
		Assert.Equal(3, dstProfile.Model.QuickSearchPresets!.Count);
		// Merged bookmarks: Foxes + Wolves => 2 roots
		Assert.Equal(2, dstProfile.Model.ModuleBookmarks[0].Roots.Count);
		// Merged block rules: gore (deduped), vore, scat => 3 rules, preserving SyncedUser
		Assert.Equal("dest_user", dstProfile.Model.ModuleTagLists[0].SyncedUser);
		Assert.Equal(3, dstProfile.Model.ModuleTagLists[0].BlockGroups[0].Rules.Count);

		// Now test Replace mode preserves SyncedUser but replaces lists
		importer.ImportPackage(parsed, SettingsPackageSections.TagLists | SettingsPackageSections.QuickSearchPresets, ListImportMode.Replace);
		Assert.Equal(2, dstProfile.Model.QuickSearchPresets!.Count);
		Assert.Equal("dest_user", dstProfile.Model.ModuleTagLists[0].SyncedUser);
		Assert.Equal(2, dstProfile.Model.ModuleTagLists[0].BlockGroups[0].Rules.Count);
	}

	[Fact]
	public void CacheLoadingModel_FormatsStagesAndByteSizes() {
		Assert.Equal("512 B", CacheLoadingModel.FormatBytes(512));
		Assert.Equal("48.5 KB", CacheLoadingModel.FormatBytes(49664));
		Assert.Equal("2.5 MB", CacheLoadingModel.FormatBytes(2621440));

		CacheLoadingModel queued = new(false, false, false, 0, null, CacheLoadingStage.Queued);
		Assert.Equal("Preview · Queued", queued.FormatStageText("Preview"));

		CacheLoadingModel connecting = new(false, false, false, 0, null, CacheLoadingStage.Connecting);
		Assert.Equal("Sample · Initializing...", connecting.FormatStageText("Sample"));

		CacheLoadingModel downloading = new(true, false, false, 40, null, CacheLoadingStage.Downloading, 49152, 122880);
		Assert.Equal("Preview · 48 KB / 120 KB (40%)", downloading.FormatStageText("Preview"));

		CacheLoadingModel decoding = new(true, false, false, 100, null, CacheLoadingStage.Decoding, 245760, 245760);
		Assert.Equal("Sample · Decoding (240 KB)...", decoding.FormatStageText("Sample"));
	}

	[Fact]
	public void GlobalToggleFullscreen_DefaultsToF11_WithNoConflicts() {
		InMemorySettingsService settings = new();
		ShortcutService service = new(settings);

		Assert.True(service.MatchesKey(ShortcutActions.GlobalToggleFullscreen, Key.F11, ModifierKeys.None));
		Assert.Equal("F11", service.GetDisplayText(ShortcutActions.GlobalToggleFullscreen));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalToggleImmersiveFullscreen, Key.F12, ModifierKeys.None));
		Assert.Equal("F12", service.GetDisplayText(ShortcutActions.GlobalToggleImmersiveFullscreen));
		Assert.Empty(service.FindConflicts());
	}

	[Fact]
	public void TabSwitcherAndDirectJumpShortcuts_HaveExpectedDefaultsAndZeroConflicts() {
		InMemorySettingsService settings = new();
		ShortcutService service = new(settings);

		// MRU Tab Switcher
		Assert.True(service.MatchesKey(ShortcutActions.GlobalTabSwitcherNext, Key.Tab, ModifierKeys.Control, isRepeat: true));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalTabSwitcherPrevious, Key.Tab, ModifierKeys.Control | ModifierKeys.Shift, isRepeat: true));
		Assert.Equal("Ctrl+Tab", service.GetDisplayText(ShortcutActions.GlobalTabSwitcherNext));
		Assert.Equal("Ctrl+Shift+Tab", service.GetDisplayText(ShortcutActions.GlobalTabSwitcherPrevious));

		// Instant visual-order tab switching remains on Ctrl+E / Ctrl+Q without conflicting with Ctrl+Tab
		Assert.True(service.MatchesKey(ShortcutActions.GlobalNextTab, Key.E, ModifierKeys.Control));
		Assert.False(service.MatchesKey(ShortcutActions.GlobalNextTab, Key.Tab, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalPreviousTab, Key.Q, ModifierKeys.Control));
		Assert.False(service.MatchesKey(ShortcutActions.GlobalPreviousTab, Key.Tab, ModifierKeys.Control | ModifierKeys.Shift));

		// Direct tab jump Ctrl+1..8 and Ctrl+9 -> Last Tab
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToTab1, Key.D1, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToTab2, Key.D2, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToTab3, Key.D3, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToTab4, Key.D4, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToTab5, Key.D5, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToTab6, Key.D6, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToTab7, Key.D7, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToTab8, Key.D8, ModifierKeys.Control));
		Assert.True(service.MatchesKey(ShortcutActions.GlobalSwitchToLastTab, Key.D9, ModifierKeys.Control));
		Assert.Equal("Ctrl+9", service.GetDisplayText(ShortcutActions.GlobalSwitchToLastTab));

		Assert.Empty(service.FindConflicts());
	}

	[Fact]
	public void DetailRightPanelTabShortcuts_HaveExpectedDefaultsAndZeroConflicts() {
		InMemorySettingsService settings = new();
		ShortcutService service = new(settings);

		Assert.True(service.MatchesKey(ShortcutActions.DetailRightTabDescription, Key.D4, ModifierKeys.None));
		Assert.True(service.MatchesKey(ShortcutActions.DetailRightTabComments, Key.D5, ModifierKeys.None));
		Assert.True(service.MatchesKey(ShortcutActions.DetailRightTabRelations, Key.D6, ModifierKeys.None));
		Assert.True(service.MatchesKey(ShortcutActions.DetailPreviousRightTab, Key.Q, ModifierKeys.Shift));
		Assert.True(service.MatchesKey(ShortcutActions.DetailNextRightTab, Key.E, ModifierKeys.Shift));
		Assert.Empty(service.FindConflicts());
	}

	[Fact]
	public void TagListCursorHelper_NavigatesGroupsAndTagsWithLeftHandRules() {
		// [0] Group Artists (expanded)
		//   [1] Tag artist_a (parent=0)
		// [2] Group Species (collapsed)
		// [3] Group General (expanded)
		//   [4] Tag fox (parent=3)
		//   [5] Tag wolf (parent=3)
		TagNavEntry[] entries = [
			new(IsGroup: true, IsExpanded: true, ParentGroupRowIndex: -1),
			new(IsGroup: false, IsExpanded: true, ParentGroupRowIndex: 0),
			new(IsGroup: true, IsExpanded: false, ParentGroupRowIndex: -1),
			new(IsGroup: true, IsExpanded: true, ParentGroupRowIndex: -1),
			new(IsGroup: false, IsExpanded: true, ParentGroupRowIndex: 3),
			new(IsGroup: false, IsExpanded: true, ParentGroupRowIndex: 3),
		];

		// Vertical step clamps at bounds and initializes cleanly
		Assert.Equal(0, TagListCursorHelper.StepVertical(entries, -1, +1));
		Assert.Equal(5, TagListCursorHelper.StepVertical(entries, -1, -1));
		Assert.Equal(2, TagListCursorHelper.StepVertical(entries, 1, +1));
		Assert.Equal(0, TagListCursorHelper.StepVertical(entries, 0, -1));
		Assert.Equal(5, TagListCursorHelper.StepVertical(entries, 5, +1));

		// Left on a tag jumps to its parent group header
		Assert.Equal(new TagNavTransition(TagNavTransitionKind.MoveToIndex, 3), TagListCursorHelper.StepLeft(entries, 5));
		// Left on an expanded group collapses it
		Assert.Equal(new TagNavTransition(TagNavTransitionKind.CollapseGroup, 3), TagListCursorHelper.StepLeft(entries, 3));
		// Left on a collapsed group is a no-op
		Assert.Equal(new TagNavTransition(TagNavTransitionKind.None), TagListCursorHelper.StepLeft(entries, 2));

		// Right on a collapsed group expands it
		Assert.Equal(new TagNavTransition(TagNavTransitionKind.ExpandGroup, 2), TagListCursorHelper.StepRight(entries, 2));
		// Right on an expanded group moves into its first child tag
		Assert.Equal(new TagNavTransition(TagNavTransitionKind.MoveToIndex, 4), TagListCursorHelper.StepRight(entries, 3));
		// Right on a tag leaf is a no-op
		Assert.Equal(new TagNavTransition(TagNavTransitionKind.None), TagListCursorHelper.StepRight(entries, 4));
	}
}
