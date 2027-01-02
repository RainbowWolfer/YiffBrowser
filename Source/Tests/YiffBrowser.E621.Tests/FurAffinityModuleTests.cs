using System.IO;
using Xunit;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Modules;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.FurAffinity.Models;
using YiffBrowser.FurAffinity.Services;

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
