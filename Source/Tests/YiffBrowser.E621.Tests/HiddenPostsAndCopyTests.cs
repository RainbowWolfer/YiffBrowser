using System.Windows.Input;
using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views.DockPanels;

namespace YiffBrowser.E621.Tests;

public class HiddenPostsAndCopyTests {
#pragma warning disable CS0067
	private sealed class InMemoryProfileService : IAppProfileService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppProfileModel Model { get; set; } = new();
		public int ScheduleSaveCount { get; private set; }
		public int FlushSaveCount { get; private set; }
		public AppProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
		public void ScheduleSave() => ScheduleSaveCount++;
		public void FlushSave() => FlushSaveCount++;
	}

	private sealed class InMemorySettingsService : IAppSettingsService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppSettingsModel Model { get; set; } = new();
		public AppSettingsModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
	}

	private sealed class InMemoryVideoControlsService : IVideoControlsService {
		public VideoControlsParameters Parameters { get; } = new();
	}
#pragma warning restore CS0067

	private static E621Post MakePost(int id, string? fileExt = "png", string? fileUrl = null, string? sampleUrl = null, string? previewUrl = null) => new() {
		ID = id,
		File = new File {
			Ext = fileExt,
			URL = fileUrl,
		},
		Sample = new Sample {
			URL = sampleUrl,
		},
		Preview = new Preview {
			URL = previewUrl,
		},
	};

	[Fact]
	public void HiddenPostsService_HideUnhideUpdateClear_AndPerSiteIsolation() {
		InMemoryProfileService profile = new();
		HiddenPostsService e621 = new(ModuleType.E621, profile);
		HiddenPostsService blep = new(ModuleType.BlepArt, profile);

		int changeEvents = 0;
		e621.Changed += (_, _) => changeEvents++;

		E621Post post1 = MakePost(101, previewUrl: "https://static1.e621.net/p101.jpg");
		E621Post post2 = MakePost(202, sampleUrl: "https://static1.e621.net/s202.jpg");
		E621Post post3 = MakePost(303, previewUrl: "https://static1.e621.net/p303.jpg");

		Assert.True(e621.Hide(post1, "duplicate"));
		Assert.False(e621.Hide(post1, "duplicate")); // duplicate no-op
		Assert.True(e621.IsHidden(101));
		Assert.False(blep.IsHidden(101)); // per-site isolation

		// HideMany skips already hidden and inserts newest first
		int added = e621.HideMany([post1, post2, post3]);
		Assert.Equal(2, added);
		Assert.Equal(3, e621.Count);
		Assert.Equal([303, 202, 101], e621.GetEntries().Select(e => e.PostId).ToArray());

		// Preview fallback to sample URL when preview URL is missing
		Assert.Equal("https://static1.e621.net/s202.jpg", e621.GetEntries().First(e => e.PostId == 202).PreviewUrl);

		// UpdateNote trims and persists
		Assert.True(e621.UpdateNote(202, "  low res  "));
		Assert.False(e621.UpdateNote(202, "low res")); // unchanged no-op
		Assert.Equal("low res", e621.GetEntries().First(e => e.PostId == 202).Note);

		// Flush and verify reload from profile in a fresh instance
		e621.FlushPendingSave();
		HiddenPostsService reloaded = new(ModuleType.E621, profile);
		Assert.Equal(3, reloaded.Count);
		Assert.True(reloaded.IsHidden(101));
		Assert.True(reloaded.IsHidden(202));
		Assert.True(reloaded.IsHidden(303));
		Assert.Equal("low res", reloaded.GetEntries().First(e => e.PostId == 202).Note);

		// Unhide single + UnhideMany + ClearAll
		Assert.True(reloaded.Unhide(202));
		Assert.False(reloaded.IsHidden(202));
		Assert.Equal(1, reloaded.UnhideMany([101, 999]));
		Assert.Equal(1, reloaded.Count);
		Assert.Equal(1, reloaded.ClearAll());
		Assert.Equal(0, reloaded.Count);
		System.Windows.Application.Current?.Dispatcher.Invoke(static () => { }, System.Windows.Threading.DispatcherPriority.Background);
		Assert.True(changeEvents >= 3);
	}

	[Fact]
	public void ShouldBypassHiddenFilter_OnlyForCollectionRelationsOrExactSingleIdSearch() {
		Assert.True(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Collection, null));
		Assert.True(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Relations, null));

		Assert.True(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Search, ["id:12345"]));
		Assert.True(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Search, [" ID:67890 "]));

		Assert.False(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Search, null));
		Assert.False(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Search, []));
		Assert.False(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Search, ["fox", "rating:s"]));
		Assert.False(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Search, ["id:12345", "fox"]));
		Assert.False(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Search, ["id:>12345"]));
		Assert.False(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Pool, ["pool:42"]));
		Assert.False(HiddenPostsService.ShouldBypassHiddenFilter(PostTabKind.Set, ["set:99"]));
	}

	[Fact]
	public void TryParsePostIdInput_HandlesRawHashAndIdPrefix() {
		Assert.True(TagsManagementPanelViewModel.TryParsePostIdInput("12345", out int id1));
		Assert.Equal(12345, id1);

		Assert.True(TagsManagementPanelViewModel.TryParsePostIdInput("#67890", out int id2));
		Assert.Equal(67890, id2);

		Assert.True(TagsManagementPanelViewModel.TryParsePostIdInput("  ID: 42  ", out int id3));
		Assert.Equal(42, id3);

		Assert.False(TagsManagementPanelViewModel.TryParsePostIdInput("", out _));
		Assert.False(TagsManagementPanelViewModel.TryParsePostIdInput("0", out _));
		Assert.False(TagsManagementPanelViewModel.TryParsePostIdInput("-10", out _));
		Assert.False(TagsManagementPanelViewModel.TryParsePostIdInput("fox", out _));
	}

	[Fact]
	public void SettingsPackageService_ExportsAndImportsHiddenPosts_MergeAndReplace() {
		InMemorySettingsService srcSettings = new();
		InMemoryProfileService srcProfile = new();
		srcProfile.Model.ModuleHiddenPosts = [
			new() {
				Module = "E621",
				Posts = [
					new() { PostId = 100, PreviewUrl = "https://img/100.jpg", Note = "imported note", HiddenAt = new DateTime(2026, 1, 2) },
					new() { PostId = 200, PreviewUrl = "https://img/200.jpg", Note = "second", HiddenAt = new DateTime(2026, 1, 3) },
				],
			},
		];
		InMemoryVideoControlsService srcVideo = new();
		ShortcutService srcShortcuts = new(srcSettings);

		SettingsPackageService exporter = new(srcSettings, srcProfile, srcVideo, srcShortcuts);
		SettingsPackageModel pkg = exporter.CreatePackage(SettingsPackageSections.TagLists);
		string json = exporter.SerializePackage(pkg);

		// Destination already has post 100 (without preview URL, with local note) and post 300
		InMemorySettingsService dstSettings = new();
		InMemoryProfileService dstProfile = new();
		dstProfile.Model.ModuleHiddenPosts = [
			new() {
				Module = "E621",
				Posts = [
					new() { PostId = 100, PreviewUrl = null, Note = "keep local note", HiddenAt = new DateTime(2026, 1, 1) },
					new() { PostId = 300, PreviewUrl = "https://img/300.jpg", Note = "existing", HiddenAt = new DateTime(2026, 1, 4) },
				],
			},
		];
		InMemoryVideoControlsService dstVideo = new();
		ShortcutService dstShortcuts = new(dstSettings);

		SettingsPackageService importer = new(dstSettings, dstProfile, dstVideo, dstShortcuts);
		SettingsPackageModel parsed = importer.DeserializePackage(json);

		// MergeDeduplicate: keeps 100's local note, backfills 100's preview URL, adds 200, keeps 300
		importer.ImportPackage(parsed, SettingsPackageSections.TagLists, ListImportMode.MergeDeduplicate);
		List<HiddenPostEntryState> merged = dstProfile.Model.ModuleHiddenPosts.Single(m => m.Module == "E621").Posts;
		Assert.Equal(3, merged.Count);
		HiddenPostEntryState merged100 = merged.Single(e => e.PostId == 100);
		Assert.Equal("keep local note", merged100.Note);
		Assert.Equal("https://img/100.jpg", merged100.PreviewUrl);
		Assert.Contains(merged, e => e.PostId == 200);
		Assert.Contains(merged, e => e.PostId == 300);

		// Replace: only imported entries remain
		importer.ImportPackage(parsed, SettingsPackageSections.TagLists, ListImportMode.Replace);
		List<HiddenPostEntryState> replaced = dstProfile.Model.ModuleHiddenPosts.Single(m => m.Module == "E621").Posts;
		Assert.Equal([100, 200], replaced.Select(e => e.PostId).OrderBy(id => id).ToArray());
		Assert.Equal("imported note", replaced.Single(e => e.PostId == 100).Note);
	}

	[Fact]
	public void ResolveBestCopySource_PrefersOriginalForImagesAndPosterForVideos() {
		E621Post imagePost = MakePost(
			1,
			fileExt: "png",
			fileUrl: "https://cdn/full.png",
			sampleUrl: "https://cdn/sample.jpg",
			previewUrl: "https://cdn/preview.jpg");
		(string? imgUrl, string imgVariant, bool imgIsVideo) = PostImageClipboardHelper.ResolveBestCopySource(imagePost);
		Assert.Equal("https://cdn/full.png", imgUrl);
		Assert.Equal(E621MediaCacheKeys.File, imgVariant);
		Assert.False(imgIsVideo);

		E621Post fallbackImagePost = MakePost(
			2,
			fileExt: "jpg",
			fileUrl: null,
			sampleUrl: "https://cdn/sample2.jpg",
			previewUrl: "https://cdn/preview2.jpg");
		(string? fbUrl, string fbVariant, bool fbIsVideo) = PostImageClipboardHelper.ResolveBestCopySource(fallbackImagePost);
		Assert.Equal("https://cdn/sample2.jpg", fbUrl);
		Assert.Equal(E621MediaCacheKeys.Sample, fbVariant);
		Assert.False(fbIsVideo);

		E621Post videoPost = MakePost(
			3,
			fileExt: "webm",
			fileUrl: "https://cdn/movie.webm",
			sampleUrl: "https://cdn/poster.jpg",
			previewUrl: "https://cdn/thumb.jpg");
		(string? vidUrl, string vidVariant, bool vidIsVideo) = PostImageClipboardHelper.ResolveBestCopySource(videoPost);
		Assert.Equal("https://cdn/poster.jpg", vidUrl);
		Assert.Equal(E621MediaCacheKeys.Sample, vidVariant);
		Assert.True(vidIsVideo);

		E621Post videoNoSamplePost = MakePost(
			4,
			fileExt: "mp4",
			fileUrl: "https://cdn/movie.mp4",
			sampleUrl: null,
			previewUrl: "https://cdn/thumb4.jpg");
		(string? vidThumbUrl, string vid4Variant, bool vid4IsVideo) = PostImageClipboardHelper.ResolveBestCopySource(videoNoSamplePost);
		Assert.Equal("https://cdn/thumb4.jpg", vidThumbUrl);
		Assert.Equal(E621MediaCacheKeys.Preview, vid4Variant);
		Assert.True(vid4IsVideo);
	}

	[Fact]
	public void CopyImageAndCopyFrameShortcuts_HaveExpectedDefaultsAndZeroConflicts() {
		InMemorySettingsService settings = new();
		ShortcutService service = new(settings);

		Assert.True(service.MatchesKey(ShortcutActions.PostsCopyImage, Key.C, ModifierKeys.Control | ModifierKeys.Shift));
		Assert.Equal("Ctrl+Shift+C", service.GetDisplayText(ShortcutActions.PostsCopyImage));

		Assert.True(service.MatchesKey(ShortcutActions.VideoCopyFrame, Key.C, ModifierKeys.Control | ModifierKeys.Shift));
		Assert.Equal("Ctrl+Shift+C", service.GetDisplayText(ShortcutActions.VideoCopyFrame));

		Assert.Empty(service.FindConflicts());
	}
}
