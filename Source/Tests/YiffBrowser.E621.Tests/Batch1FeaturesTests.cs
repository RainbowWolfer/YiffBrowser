using System.Windows.Input;
using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class Batch1FeaturesTests {
#pragma warning disable CS0067
	private sealed class InMemoryProfileService : IAppProfileService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => string.Empty;
		public AppProfileModel Model { get; set; } = new();
		public int ScheduleSaveCount { get; private set; }
		public AppProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
		public void ScheduleSave() => ScheduleSaveCount++;
		public void FlushSave() { }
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

	private static E621Post MakePost(int id, string? previewUrl = null, string? sampleUrl = null, params string[] generalTags) => new() {
		ID = id,
		Rating = E621Rating.Safe,
		Preview = new Preview { URL = previewUrl },
		Sample = new Sample { URL = sampleUrl },
		Tags = new Tags { General = [.. generalTags] },
	};

	[Fact]
	public void ExemptPostsService_ExemptUnexemptUpdateClear_AndPerSiteIsolation() {
		InMemoryProfileService profile = new();
		ExemptPostsService e621 = new(ModuleType.E621, profile);
		ExemptPostsService e926 = new(ModuleType.E926, profile);

		int changeEvents = 0;
		e621.Changed += (_, _) => changeEvents++;

		E621Post post1 = MakePost(1001, previewUrl: "https://static1.e621.net/p1001.jpg");
		E621Post post2 = MakePost(2002, sampleUrl: "https://static1.e621.net/s2002.jpg");
		E621Post post3 = MakePost(3003, previewUrl: "https://static1.e621.net/p3003.jpg");

		Assert.True(e621.Exempt(post1, "keep visible"));
		Assert.False(e621.Exempt(post1, "keep visible"));
		Assert.True(e621.IsExempt(1001));
		Assert.False(e926.IsExempt(1001));

		int added = e621.ExemptMany([post1, post2, post3]);
		Assert.Equal(2, added);
		Assert.Equal(3, e621.Count);
		Assert.Equal([3003, 2002, 1001], e621.GetEntries().Select(e => e.PostId).ToArray());
		Assert.Equal("https://static1.e621.net/s2002.jpg", e621.GetEntries().First(e => e.PostId == 2002).PreviewUrl);

		Assert.True(e621.UpdateNote(2002, "  favorite exception  "));
		Assert.False(e621.UpdateNote(2002, "favorite exception"));
		Assert.Equal("favorite exception", e621.GetEntries().First(e => e.PostId == 2002).Note);

		e621.FlushPendingSave();
		ExemptPostsService reloaded = new(ModuleType.E621, profile);
		Assert.Equal(3, reloaded.Count);
		Assert.True(reloaded.IsExempt(1001));
		Assert.True(reloaded.IsExempt(2002));
		Assert.True(reloaded.IsExempt(3003));
		Assert.Equal("favorite exception", reloaded.GetEntries().First(e => e.PostId == 2002).Note);

		Assert.True(reloaded.Unexempt(2002));
		Assert.False(reloaded.IsExempt(2002));
		Assert.Equal(1, reloaded.UnexemptMany([1001, 9999]));
		Assert.Equal(1, reloaded.Count);
		Assert.Equal(1, reloaded.ClearAll());
		Assert.Equal(0, reloaded.Count);
		System.Windows.Application.Current?.Dispatcher.Invoke(static () => { }, System.Windows.Threading.DispatcherPriority.Background);
		Assert.True(changeEvents >= 3);
	}

	[Fact]
	public void SettingsPackageService_ExportsAndImportsExemptPosts_MergeAndReplace() {
		InMemorySettingsService srcSettings = new();
		InMemoryProfileService srcProfile = new();
		srcProfile.Model.ModuleExemptPosts = [
			new() {
				Module = "E926",
				Posts = [
					new() { PostId = 110, PreviewUrl = "https://img/110.jpg", Note = "imported exempt", ExemptedAt = new DateTime(2026, 2, 1) },
					new() { PostId = 220, PreviewUrl = "https://img/220.jpg", Note = "second", ExemptedAt = new DateTime(2026, 2, 2) },
				],
			},
		];
		SettingsPackageService exporter = new(srcSettings, srcProfile, new InMemoryVideoControlsService(), new ShortcutService(srcSettings));
		SettingsPackageModel pkg = exporter.CreatePackage(SettingsPackageSections.TagLists);
		string json = exporter.SerializePackage(pkg);

		InMemorySettingsService dstSettings = new();
		InMemoryProfileService dstProfile = new();
		dstProfile.Model.ModuleExemptPosts = [
			new() {
				Module = "E926",
				Posts = [
					new() { PostId = 110, PreviewUrl = null, Note = "local note", ExemptedAt = new DateTime(2026, 1, 1) },
					new() { PostId = 330, PreviewUrl = "https://img/330.jpg", Note = "existing", ExemptedAt = new DateTime(2026, 2, 3) },
				],
			},
		];
		SettingsPackageService importer = new(dstSettings, dstProfile, new InMemoryVideoControlsService(), new ShortcutService(dstSettings));
		SettingsPackageModel parsed = importer.DeserializePackage(json);

		importer.ImportPackage(parsed, SettingsPackageSections.TagLists, ListImportMode.MergeDeduplicate);
		List<ExemptPostEntryState> merged = dstProfile.Model.ModuleExemptPosts.Single(m => m.Module == "E926").Posts;
		Assert.Equal(3, merged.Count);
		ExemptPostEntryState merged110 = merged.Single(e => e.PostId == 110);
		Assert.Equal("local note", merged110.Note);
		Assert.Equal("https://img/110.jpg", merged110.PreviewUrl);
		Assert.Contains(merged, e => e.PostId == 220);
		Assert.Contains(merged, e => e.PostId == 330);

		importer.ImportPackage(parsed, SettingsPackageSections.TagLists, ListImportMode.Replace);
		List<ExemptPostEntryState> replaced = dstProfile.Model.ModuleExemptPosts.Single(m => m.Module == "E926").Posts;
		Assert.Equal([110, 220], replaced.Select(e => e.PostId).OrderBy(id => id).ToArray());
		Assert.Equal("imported exempt", replaced.Single(e => e.PostId == 110).Note);
	}

	[Fact]
	public void TagListsEvaluator_ExemptPostBypassesCombinedBlacklistWhilePreservingHighlights() {
		ModuleTagListsState state = new() {
			BlockGroups = [
				new TagBlockGroupState {
					IsEnabled = true,
					Rules = ["wolf snow"],
				},
			],
			HighlightGroups = [
				new HighlightGroupState {
					IsEnabled = true,
					Name = "Favorites",
					Rules = [
						new HighlightRuleState {
							Name = "Winter Wolf",
							Tags = ["wolf"],
							Color = "#3B82F6",
							Glyph = "Star_Regular",
						},
					],
				},
			],
		};

		E621Post singleTagPost = MakePost(10, generalTags: ["wolf"]);
		PostTagAppearance singleEval = TagListsEvaluator.Evaluate(state, singleTagPost);
		Assert.False(singleEval.IsBlacklisted);
		Assert.Single(singleEval.Highlights);

		E621Post bothTagsPost = MakePost(20, generalTags: ["wolf", "snow"]);
		PostTagAppearance normalEval = TagListsEvaluator.Evaluate(state, bothTagsPost, isExempt: false);
		Assert.True(normalEval.IsBlacklisted);
		Assert.Equal("wolf snow", normalEval.Hint);
		Assert.Single(normalEval.Highlights);

		PostTagAppearance exemptEval = TagListsEvaluator.Evaluate(state, bothTagsPost, isExempt: true);
		Assert.False(exemptEval.IsBlacklisted);
		Assert.Equal(string.Empty, exemptEval.Hint);
		Assert.Empty(exemptEval.MatchedBlockLines);
		Assert.Single(exemptEval.Highlights);
		Assert.Equal("Winter Wolf", exemptEval.Highlights[0].Name);
	}

	[Fact]
	public void EditTabTagsAndDetailReloadShortcuts_HaveExpectedDefaultsAndZeroConflicts() {
		InMemorySettingsService settings = new();
		ShortcutService service = new(settings);

		Assert.True(service.MatchesKey(ShortcutActions.GlobalEditTabTags, Key.F2, ModifierKeys.None));
		Assert.Equal("F2", service.GetDisplayText(ShortcutActions.GlobalEditTabTags));

		Assert.True(service.MatchesKey(ShortcutActions.DetailReload, Key.F5, ModifierKeys.None));
		Assert.True(service.MatchesKey(ShortcutActions.DetailReload, Key.R, ModifierKeys.Control));

		Assert.Empty(service.FindConflicts());
	}

	[Fact]
	public void E621Post_ApplyRefreshedFrom_UpdatesMetadataInPlaceAndRaisesPropertyChanged() {
		Score originalScore = new() { Up = 5, Down = -1, Total = 4 };
		E621Post target = new() {
			ID = 4242,
			Rating = E621Rating.Safe,
			Score = originalScore,
			FavCount = 10,
			CommentCount = 2,
			Description = "Old description",
			HasNotes = false,
			Tags = new Tags { General = ["fox"] },
		};

		HashSet<string> changedProps = [];
		target.PropertyChanged += (_, e) => {
			if (e.PropertyName != null) {
				changedProps.Add(e.PropertyName);
			}
		};
		int scoreChangedCount = 0;
		originalScore.PropertyChanged += (_, _) => scoreChangedCount++;

		E621Post fresh = new() {
			ID = 4242,
			Rating = E621Rating.Safe,
			Score = new Score { Up = 18, Down = -2, Total = 16 },
			FavCount = 35,
			CommentCount = 9,
			Description = "Updated description",
			HasNotes = true,
			IsFavorited = true,
			Vote = 1,
			Pools = [77],
			Relationships = new Relationships { ParentId = 100, Children = [201, 202] },
			Tags = new Tags { General = ["fox", "snow"] },
		};

		target.ApplyRefreshedFrom(fresh);

		Assert.Same(originalScore, target.Score);
		Assert.Equal(18, target.Score!.Up);
		Assert.Equal(16, target.Score.Total);
		Assert.True(scoreChangedCount > 0);
		Assert.Equal(35, target.FavCount);
		Assert.Equal(9, target.CommentCount);
		Assert.Equal("Updated description", target.Description);
		Assert.True(target.HasNotes);
		Assert.True(target.IsFavorited);
		Assert.True(target.HasVotedUp);
		Assert.Equal([77], target.Pools);
		Assert.Equal(100, target.Relationships?.ParentId);
		Assert.Contains("snow", target.Tags!.GetAllTags());
		Assert.Contains(nameof(E621Post.Description), changedProps);
		Assert.Contains(nameof(E621Post.Tags), changedProps);
		Assert.Contains(nameof(E621Post.CommentCount), changedProps);
		Assert.Contains(nameof(E621Post.HasNotes), changedProps);
		Assert.Contains(nameof(E621Post.FavCount), changedProps);
	}
}
