using System.IO;
using System.Windows.Threading;
using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Modules;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.FurAffinity.Models;
using YiffBrowser.FurAffinity.Services;
using YiffBrowser.FurAffinity.ViewModels;

namespace YiffBrowser.E621.Tests;

public sealed class FurAffinityModuleTests {
	[Theory]
	[InlineData("https://www.furaffinity.net/gallery/kenket/", FaSectionKind.Gallery, "kenket", "Gallery", null, 1)]
	[InlineData("https://www.furaffinity.net/gallery/kenket/3/", FaSectionKind.Gallery, "kenket", "Gallery", null, 3)]
	[InlineData("https://www.furaffinity.net/scraps/kenket/2/", FaSectionKind.Scraps, "kenket", "Scraps", null, 2)]
	[InlineData("https://www.furaffinity.net/gallery/kenket/folder/91204/Sketches/4/", FaSectionKind.Folder, "kenket", "Sketches", "91204", 4)]
	[InlineData("https://www.furaffinity.net/browse/", FaSectionKind.Unknown, "", "Gallery", null, 1)]
	public void ParseSectionFromUrl_ResolvesArtistSectionFolderAndPage(
		string url,
		FaSectionKind expectedKind,
		string expectedArtist,
		string expectedFolder,
		string? expectedFolderId,
		int expectedPage) {
		FaParsedSectionInfo info = FaPathBuilder.ParseSectionFromUrl(url);
		Assert.Equal(expectedKind, info.Kind);
		Assert.Equal(expectedArtist, info.Artist);
		Assert.Equal(expectedFolder, info.SectionFolderName);
		Assert.Equal(expectedFolderId, info.FolderId);
		Assert.Equal(expectedPage, info.PageNumber);
	}

	[Fact]
	public void BuildRelativePath_UsesTwoLevelArtistAndSectionHierarchy_AndSanitizesTraversal() {
		FaSettingsModel settings = new() {
			ArchiveLayout = FaArchiveLayout.ArtistAndSection,
			FileNameFormat = FaFileNameFormat.IdAndOriginal,
		};

		string rel = FaPathBuilder.BuildRelativePath(settings, "58104811", "kenket", "My:Sketches/..\\Bad", "night*watch?", "PNG");
		Assert.Equal(Path.Combine("kenket", "My_Sketches___Bad", "58104811_night_watch_.png"), rel);

		string root = Path.Combine(Path.GetTempPath(), "fa_root_check");
		string full = FaPathBuilder.BuildFullPath(root, rel);
		Assert.StartsWith(Path.GetFullPath(root), full, StringComparison.OrdinalIgnoreCase);

		Assert.Throws<InvalidOperationException>(() => FaPathBuilder.BuildFullPath(root, "..\\outside.png"));
	}

	[Fact]
	public void BuildRelativePath_SupportsArtistOnlyAndFlatLayouts() {
		FaSettingsModel artistOnly = new() {
			ArchiveLayout = FaArchiveLayout.ArtistOnly,
			FileNameFormat = FaFileNameFormat.IdOnly,
		};
		Assert.Equal(Path.Combine("kenket", "123456.jpg"), FaPathBuilder.BuildRelativePath(artistOnly, "123456", "kenket", "Scraps", "abc", "jpg"));

		FaSettingsModel flat = new() {
			ArchiveLayout = FaArchiveLayout.Flat,
			FileNameFormat = FaFileNameFormat.OriginalOnly,
		};
		Assert.Equal("abc.gif", FaPathBuilder.BuildRelativePath(flat, "123456", "kenket", "Gallery", "abc", "gif"));
	}

	[Fact]
	public async Task FaDownloadIndexService_StoresIsolatedLiteDb_AndScansExistingFiles() {
		string tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_FaIndexTests_{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempRoot);
		try {
			string existingDir = Path.Combine(tempRoot, "kenket", "Gallery");
			Directory.CreateDirectory(existingDir);
			File.WriteAllBytes(Path.Combine(existingDir, "58104811_night_watch.png"), [1, 2, 3, 4]);
			File.WriteAllBytes(Path.Combine(existingDir, "58104812_ignored.png.part"), [1, 2]);
			File.WriteAllBytes(Path.Combine(existingDir, "not_an_id_file.txt"), [1, 2]);

			StubFaSettingsService settings = new(tempRoot);
			using FaDownloadIndexService index = new(settings);

			Assert.Equal(Path.Combine(tempRoot, ".yiffbrowser-fa", "index.db"), index.CurrentIndexFilePath);
			Assert.True(File.Exists(index.CurrentIndexFilePath));

			int added = await index.ScanExistingDirectoryAsync(tempRoot);
			Assert.Equal(1, added);
			Assert.True(index.IsDownloaded("58104811"));
			Assert.False(index.IsDownloaded("58104812"));
			Assert.NotNull(index.TryResolveExistingFilePath("58104811"));

			// Re-scanning does not duplicate entries.
			int secondAdded = await index.ScanExistingDirectoryAsync(tempRoot);
			Assert.Equal(0, secondAdded);
		} finally {
			try {
				Directory.Delete(tempRoot, recursive: true);
			} catch {
			}
		}
	}

	[Theory]
	[InlineData(ProxyMode.None, "127.0.0.1", 7890, "--no-proxy-server")]
	[InlineData(ProxyMode.System, "127.0.0.1", 7890, "")]
	[InlineData(ProxyMode.Custom, "127.0.0.1", 10808, "--proxy-server=127.0.0.1:10808")]
	public void BuildProxyBrowserArgs_MatchesGlobalProxySettings(ProxyMode mode, string host, int port, string expected) {
		AppSettingsModel model = new() {
			ProxyMode = mode,
			ProxyHost = host,
			ProxyPort = port,
		};
		Assert.Equal(expected, FaWebViewEnvironmentService.BuildProxyBrowserArgs(model));
	}

	[Fact]
	public void FaThemeCssProvider_NeverIncludesAdBlockingRules() {
		string script = FaThemeCssProvider.BuildInjectionScript(enabled: true, isDarkTheme: true);
		Assert.Contains(FaThemeCssProvider.StyleElementId, script);
		Assert.DoesNotContain("display:none", script, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("adbanner", script, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("advertisement", script, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void SiteModuleIds_IncludesFurAffinity_AndKeepsE6AIRetired() {
		Assert.Contains(SiteModuleIds.FurAffinity, SiteModuleIds.ActiveModuleIds);
		Assert.True(SiteModuleIds.IsRetired(SiteModuleIds.E6AI));
		Assert.DoesNotContain(SiteModuleIds.E6AI, SiteModuleIds.ActiveModuleIds);
	}

	[Fact]
	public void PreferDownloadUrl_RewritesArtPathToDownloadArt() {
		Assert.Equal(
			"https://d.furaffinity.net/download/art/kenket/123/123.kenket_pic.png",
			FaWorkerWebViewHost.PreferDownloadUrl("https://d.furaffinity.net/art/kenket/123/123.kenket_pic.png"));
	}

	[Fact]
	public void FaTabViewModel_DetectsSubmissionPageAndId() {
		YiffBrowser.FurAffinity.ViewModels.FaTabViewModel viewTab = new("https://www.furaffinity.net/view/58104811/");
		Assert.True(viewTab.IsSubmissionPage);
		Assert.Equal("58104811", viewTab.SubmissionId);
		Assert.False(viewTab.CanScrapeCurrentSection);

		YiffBrowser.FurAffinity.ViewModels.FaTabViewModel galleryTab = new("https://www.furaffinity.net/gallery/kenket/");
		Assert.False(galleryTab.IsSubmissionPage);
		Assert.Equal(string.Empty, galleryTab.SubmissionId);
		Assert.True(galleryTab.CanScrapeCurrentSection);
	}

	[Fact]
	public void FurAffinityEnums_AllMembersExistInEnAndZhLocales() {
		YiffBrowser.BaseFramework.Localization.ParsedLocalePack en = YiffBrowser.BaseFramework.Localization.LocaleJsonParser.Parse(
			YiffBrowser.Strings.LocaleResourceCatalog.ReadBuiltInLocaleJson(
				YiffBrowser.Strings.LocaleResourceCatalog.EnumerateBuiltInLocales()
					.Single(r => r.EndsWith(".en.json", StringComparison.OrdinalIgnoreCase))),
			fallbackCode: "en",
			strict: true);
		YiffBrowser.BaseFramework.Localization.ParsedLocalePack zh = YiffBrowser.BaseFramework.Localization.LocaleJsonParser.Parse(
			YiffBrowser.Strings.LocaleResourceCatalog.ReadBuiltInLocaleJson(
				YiffBrowser.Strings.LocaleResourceCatalog.EnumerateBuiltInLocales()
					.Single(r => r.EndsWith(".zh-Hans.json", StringComparison.OrdinalIgnoreCase))),
			fallbackCode: "zh-Hans",
			strict: true);

		Type[] faEnums = [
			typeof(FaArchiveLayout),
			typeof(FaFileNameFormat),
			typeof(FaQueueItemState),
		];

		foreach (Type enumType in faEnums) {
			foreach (string member in Enum.GetNames(enumType)) {
				string key = $"Enum.{enumType.Name}.{member}";
				Assert.True(en.Entries.TryGetValue(key, out string? enVal) && !string.IsNullOrWhiteSpace(enVal), $"Missing en.json '{key}'");
				Assert.True(zh.Entries.TryGetValue(key, out string? zhVal) && !string.IsNullOrWhiteSpace(zhVal), $"Missing zh-Hans.json '{key}'");
			}
		}
	}

	[Fact]
	public void FurAffinityXaml_NeverReferencesUndefinedBackgroundBrush() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);

		string faRoot = Path.Combine(dir!.FullName, "Source", "Modules", "YiffBrowser.FurAffinity");
		foreach (string xamlFile in Directory.EnumerateFiles(faRoot, "*.xaml", SearchOption.AllDirectories)) {
			if (xamlFile.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
				|| xamlFile.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			string content = File.ReadAllText(xamlFile);
			Assert.DoesNotContain("DynamicResource BackgroundBrush", content, StringComparison.Ordinal);
			Assert.DoesNotContain("StaticResource BackgroundBrush", content, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void FaQueueItem_DisplayName_ExtractsFileNameAndNotifies() {
		FaQueueItem item = new() {
			SubmissionId = "40220892",
			DisplayPath = Path.Combine("kenket", "Gallery", "40220892_sample.jpg"),
		};
		Assert.Equal("40220892_sample.jpg", item.DisplayName);

		List<string> changed = [];
		item.PropertyChanged += (_, args) => {
			if (args.PropertyName != null) {
				changed.Add(args.PropertyName);
			}
		};

		item.DisplayPath = Path.Combine("kenket", "Scraps", "999_sketch.png");
		Assert.Equal("999_sketch.png", item.DisplayName);
		Assert.Contains(nameof(FaQueueItem.DisplayName), changed);

		item.DisplayPath = string.Empty;
		Assert.Equal("40220892", item.DisplayName);
	}

	[Fact]
	public async Task FaDownloadQueueService_AppendsFifoOrder_AllowsRetryAfterFailure_AndUpdatesSummary() {
		string tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_FaQueueRetry_{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempRoot);
		try {
			StubFaSettingsService settings = new(tempRoot);
			using FaDownloadIndexService index = new(settings);
			Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
			FaDownloadQueueService queue = new(settings, index, dispatcher);

			List<string> summaries = [];
			queue.StateChanged += (_, _) => {
				if (!string.IsNullOrWhiteSpace(queue.CurrentJobSummary)) {
					lock (summaries) {
						summaries.Add(queue.CurrentJobSummary);
					}
				}
			};

			StubFaWorkerHost host = new() {
				NavigateResult = false,
			};
			queue.AttachWorkerHost(host);

			FaParsedSectionInfo section = new(FaSectionKind.Gallery, "kenket", "Gallery", null, 1);
			int added = queue.EnqueueItems([
				new FaPageLinkDto { SubmissionId = "1001", Url = "https://www.furaffinity.net/view/1001/", Title = "First" },
				new FaPageLinkDto { SubmissionId = "1002", Url = "https://www.furaffinity.net/view/1002/", Title = "Second" },
			], section);
			Assert.Equal(2, added);

			// Pump dispatcher frames until items are inserted & processed.
			PumpUntil(() => queue.QueueItems.Count == 2 && queue.FailedCount >= 2, TimeSpan.FromSeconds(5));

			Assert.Equal("1001", queue.QueueItems[0].SubmissionId);
			Assert.Equal("1002", queue.QueueItems[1].SubmissionId);
			Assert.Contains(summaries, s => s.Contains("kenket\\Gallery · #1001", StringComparison.Ordinal));
			Assert.DoesNotContain(summaries, s => s.Contains("Preparing worker...", StringComparison.Ordinal) && summaries.Count == 1);

			// Retrying a failed item must succeed (ID released from enqueuedOrSeenIds).
			host.NavigateResult = false;
			int retried = queue.EnqueueItems([
				new FaPageLinkDto { SubmissionId = "1001", Url = "https://www.furaffinity.net/view/1001/", Title = "First" },
			], section);
			Assert.Equal(1, retried);

			// Cancel a pending item and verify it can also be re-enqueued.
			queue.CancelAll();
			await Task.Delay(50);
			int retriedAfterCancel = queue.EnqueueItems([
				new FaPageLinkDto { SubmissionId = "1002", Url = "https://www.furaffinity.net/view/1002/", Title = "Second" },
			], section);
			Assert.Equal(1, retriedAfterCancel);
			queue.CancelAll();
		} finally {
			try {
				Directory.Delete(tempRoot, recursive: true);
			} catch {
			}
		}
	}

	[Fact]
	public void FurAffinityMainViewModel_HasPageItems_NavigationStartingClears_AndCleanTitle() {
		string tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_FaVmTests_{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempRoot);
		try {
			StubFaSettingsService settings = new(tempRoot);
			StubFaProfileService profile = new(tempRoot);
			using FaDownloadIndexService index = new(settings);
			StubFaWebViewEnv env = new(tempRoot);
			StubThemeManager theme = new();

			using FurAffinityMainViewModel vm = new(settings, profile, index, env, theme);
			Assert.False(vm.HasPageItems);
			Assert.False(vm.CanScrapeCurrentSection);

			FaTabViewModel tab = vm.ActiveTab!;
			tab.Url = "https://www.furaffinity.net/gallery/kenket/";
			vm.ApplyPageParseResult(tab, new FaPageParseResult {
				CurrentUser = "RainbowWolfer",
				List = [
					new FaPageLinkDto { SubmissionId = "1001", Url = "https://www.furaffinity.net/view/1001/", Title = "Art 1" },
				],
			});

			Assert.True(vm.HasPageItems);
			Assert.True(vm.CanScrapeCurrentSection);
			Assert.Equal(1, vm.PageTotalCount);

			vm.NotifyTabNavigationStarting(tab);
			Assert.False(vm.HasPageItems);
			Assert.Equal(0, vm.PageTotalCount);
			Assert.Equal(0, vm.PagePendingCount);

			Assert.Equal("Ursa Major by Kenket", FurAffinityMainViewModel.CleanSubmissionTitle("Ursa Major by Kenket -- Fur Affinity [dot] net"));
			Assert.Equal("Plain Title", FurAffinityMainViewModel.CleanSubmissionTitle("  Plain Title  "));
		} finally {
			try {
				Directory.Delete(tempRoot, recursive: true);
			} catch {
			}
		}
	}

	[Fact]
	public void FaDownloadQueueService_ClearRemovesFailedItemsAndResetsBatchCounters() {
		string tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_FaQueueClear_{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempRoot);
		try {
			StubFaSettingsService settings = new(tempRoot);
			using FaDownloadIndexService index = new(settings);
			Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
			FaDownloadQueueService queue = new(settings, index, dispatcher);
			StubFaWorkerHost host = new() { NavigateResult = false };
			queue.AttachWorkerHost(host);

			FaParsedSectionInfo section = new(FaSectionKind.Gallery, "kenket", "Gallery", null, 1);
			int added = queue.EnqueueItems([
				new FaPageLinkDto { SubmissionId = "2001", Url = "https://www.furaffinity.net/view/2001/", Title = "Fail1" },
			], section);
			Assert.Equal(1, added);

			PumpUntil(() => queue.QueueItems.Count == 1 && queue.QueueItems[0].State == FaQueueItemState.Failed && queue.FailedCount == 1 && queue.WorkerState == FaWorkerState.Idle, TimeSpan.FromSeconds(5));
			Assert.Equal(FaQueueItemState.Failed, queue.QueueItems[0].State);

			queue.ClearCompletedAndSkipped();
			PumpUntil(() => queue.QueueItems.Count == 0, TimeSpan.FromSeconds(2));
			Assert.Equal(0, queue.TotalQueuedCount);
			Assert.Equal(0, queue.SavedCount);
			Assert.Equal(0, queue.SkippedCount);
			Assert.Equal(0, queue.FailedCount);
		} finally {
			try {
				Directory.Delete(tempRoot, recursive: true);
			} catch {
			}
		}
	}

	[Fact]
	public void FaDownloadQueueService_CancelInFlight_MarksCancelledNotFailed() {
		string tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_FaQueueCancel_{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempRoot);
		try {
			StubFaSettingsService settings = new(tempRoot);
			using FaDownloadIndexService index = new(settings);
			Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
			FaDownloadQueueService queue = new(settings, index, dispatcher);

			TaskCompletionSource<bool> navStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
			CancelSwallowingWorkerHost host = new(navStarted);
			queue.AttachWorkerHost(host);

			FaParsedSectionInfo section = new(FaSectionKind.Gallery, "kenket", "Gallery", null, 1);
			_ = queue.EnqueueItems([
				new FaPageLinkDto { SubmissionId = "3001", Url = "https://www.furaffinity.net/view/3001/", Title = "InFlight" },
			], section);

			PumpUntil(() => navStarted.Task.IsCompleted && queue.QueueItems.Count == 1, TimeSpan.FromSeconds(5));
			queue.CancelAll();

			PumpUntil(() => queue.QueueItems.Count == 1 && queue.QueueItems[0].State == FaQueueItemState.Cancelled && queue.WorkerState == FaWorkerState.Idle, TimeSpan.FromSeconds(5));
			Assert.Equal(FaQueueItemState.Cancelled, queue.QueueItems[0].State);
			Assert.Equal(0, queue.FailedCount);
		} finally {
			try {
				Directory.Delete(tempRoot, recursive: true);
			} catch {
			}
		}
	}

	[Fact]
	public void FurAffinityMainViewModel_WorkerActionEnablement_TracksQueueState() {
		string tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_FaEnablement_{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempRoot);
		try {
			StubFaSettingsService settings = new(tempRoot);
			StubFaProfileService profile = new(tempRoot);
			using FaDownloadIndexService index = new(settings);
			StubFaWebViewEnv env = new(tempRoot);
			StubThemeManager theme = new();

			using FurAffinityMainViewModel vm = new(settings, profile, index, env, theme);
			StubFaWorkerHost host = new() { NavigateResult = false };
			vm.QueueService.AttachWorkerHost(host);

			Assert.False(vm.CanPauseOrResumeWorker);
			Assert.False(vm.CanCancelWorker);
			Assert.False(vm.CanClearQueue);

			vm.QueueItems.Add(new FaQueueItem {
				SubmissionId = "4001",
				State = FaQueueItemState.Failed,
			});
			Assert.True(vm.CanClearQueue);
			Assert.False(vm.CanPauseOrResumeWorker);
			Assert.False(vm.CanCancelWorker);
		} finally {
			try {
				Directory.Delete(tempRoot, recursive: true);
			} catch {
			}
		}
	}

	private sealed class CancelSwallowingWorkerHost(TaskCompletionSource<bool> navStarted) : IFaWorkerHost {
		public string CurrentUrl => string.Empty;
		public Task<bool> EnsureReadyAsync(CancellationToken cancellationToken) => Task.FromResult(true);
		public async Task<bool> NavigateAndWaitAsync(string url, CancellationToken cancellationToken) {
			navStarted.TrySetResult(true);
			try {
				await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
			} catch (OperationCanceledException) {
				return false;
			}
			return true;
		}
		public Task<FaPageParseResult?> ParsePageAsync(CancellationToken cancellationToken) => Task.FromResult<FaPageParseResult?>(null);
		public Task<FaMediaParseResult?> ParseMediaAsync(CancellationToken cancellationToken) => Task.FromResult<FaMediaParseResult?>(null);
		public Task<bool> DownloadMediaToFileAsync(string mediaUrl, string tempPartPath, CancellationToken cancellationToken) => Task.FromResult(false);
		public Task<byte[]?> FetchImageBytesAsync(string imageUrl, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
		public Task<(FaMediaParseResult? Media, byte[]? CapturedImageBytes)> LoadSubmissionForPreviewAsync(string pageUrl, CancellationToken cancellationToken) =>
			Task.FromResult<(FaMediaParseResult?, byte[]?)>((null, null));
	}

	[Fact]
	public void FaEnhanceScript_SupportsCleanUserExtraction_AndTightMediaWrap() {
		string script = FaEnhanceScript.Text;
		Assert.Contains("a.loggedin_user_avatar img", script, StringComparison.Ordinal);
		Assert.Contains(@"My\s+FA\s*\(\s*([^)]+?)\s*\)", script, StringComparison.Ordinal);
		Assert.Contains("yb-fa-media-wrap", script, StringComparison.Ordinal);
		Assert.Contains("b > u > a", script, StringComparison.Ordinal);
	}

	private static void PumpUntil(Func<bool> condition, TimeSpan timeout) {
		DateTime deadline = DateTime.UtcNow + timeout;
		while (!condition() && DateTime.UtcNow < deadline) {
			DispatcherFrame frame = new();
			_ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
			Dispatcher.PushFrame(frame);
			Thread.Sleep(20);
		}
		Assert.True(condition(), "Condition was not met before timeout.");
	}

	private sealed class StubFaWorkerHost : IFaWorkerHost {
		public bool NavigateResult { get; set; }
		public string CurrentUrl => string.Empty;
		public Task<bool> EnsureReadyAsync(CancellationToken cancellationToken) => Task.FromResult(true);
		public Task<bool> NavigateAndWaitAsync(string url, CancellationToken cancellationToken) => Task.FromResult(NavigateResult);
		public Task<FaPageParseResult?> ParsePageAsync(CancellationToken cancellationToken) => Task.FromResult<FaPageParseResult?>(null);
		public Task<FaMediaParseResult?> ParseMediaAsync(CancellationToken cancellationToken) => Task.FromResult<FaMediaParseResult?>(null);
		public Task<bool> DownloadMediaToFileAsync(string mediaUrl, string tempPartPath, CancellationToken cancellationToken) => Task.FromResult(false);
		public Task<byte[]?> FetchImageBytesAsync(string imageUrl, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
		public Task<(FaMediaParseResult? Media, byte[]? CapturedImageBytes)> LoadSubmissionForPreviewAsync(string pageUrl, CancellationToken cancellationToken) =>
			Task.FromResult<(FaMediaParseResult?, byte[]?)>((null, null));
	}

	private sealed class StubFaProfileService(string folder) : IFaProfileService {
		public event EventHandler? SettingsChanged;
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => Path.Combine(folder, "profile.json");
		public FaProfileModel Model { get; } = new();
		public FaProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() {
			PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Model)));
			SettingsChanged?.Invoke(this, EventArgs.Empty);
		}
		public Task SaveSettingsAsync() {
			SaveSettings();
			return Task.CompletedTask;
		}
		public void NotifySettingsChanged() => SettingsChanged?.Invoke(this, EventArgs.Empty);
		public void ResetSettings() { }
		public void ScheduleSave() { }
		public void FlushSave() { }
	}

	private sealed class StubFaWebViewEnv(string folder) : IFaWebViewEnvironmentService {
		public string UserDataFolder => Path.Combine(folder, "wv2");
		public Task<Microsoft.Web.WebView2.Core.CoreWebView2Environment> GetEnvironmentAsync() => throw new NotSupportedException();
		public void ResetCachedEnvironment() { }
	}

	private sealed class StubThemeManager : IThemeManager {
		public event HandyControl.Themes.TypedEventHandler<IThemeManager, ThemeChangedEventArgs>? ThemeChanged;
		public bool IsDarkTheme() => true;
		public void ToggleTheme() => ThemeChanged?.Invoke(this, new ThemeChangedEventArgs(true));
		public void ApplyTheme(AppThemeMode mode, bool persist) { }
		public void Dispose() { }
	}

	private sealed class StubFaSettingsService(string folder) : IFaSettingsService {
		public event EventHandler? SettingsChanged;
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
		public string FilePath => Path.Combine(folder, "settings.json");
		public FaSettingsModel Model { get; } = new() { DownloadFolder = folder };
		public string GetEffectiveDownloadFolder() => folder;
		public FaSettingsModel GetDefaultModel() => new() { DownloadFolder = folder };
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() {
			PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Model)));
			SettingsChanged?.Invoke(this, EventArgs.Empty);
		}
		public Task SaveSettingsAsync() {
			SaveSettings();
			return Task.CompletedTask;
		}
		public void NotifySettingsChanged() => SettingsChanged?.Invoke(this, EventArgs.Empty);
		public void ResetSettings() { }
	}
}
