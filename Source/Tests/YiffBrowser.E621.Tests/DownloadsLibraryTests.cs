using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using YiffBrowser.BaseFramework.Converters;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class DownloadsLibraryTests : IDisposable {
	private readonly string tempRoot;

	private sealed class FakeAppSettingsService(string downloadFolder) : IAppSettingsService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged {
			add { }
			remove { }
		}
		public string FilePath => string.Empty;
		public AppSettingsModel Model { get; set; } = new() { DownloadFolderPath = downloadFolder };
		public AppSettingsModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
	}

	public DownloadsLibraryTests() {
		tempRoot = Path.Combine(Path.GetTempPath(), "YiffBrowser_DownloadsLibTests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempRoot);
	}

	public void Dispose() {
		try {
			if (Directory.Exists(tempRoot)) {
				Directory.Delete(tempRoot, recursive: true);
			}
		} catch {
		}
	}

	[Fact]
	public void DownloadIndexService_persists_offline_snapshot_and_preserves_metadata_on_plain_reupsert() {
		string artistDir = Path.Combine(tempRoot, "fluffy_wolf");
		Directory.CreateDirectory(artistDir);
		string filePath = Path.Combine(artistDir, "e621_4892104.png");
		System.IO.File.WriteAllBytes(filePath, CreateTinyPngBytes(16, 12));

		FakeAppSettingsService settings = new(tempRoot);
		using DownloadIndexService index = new(settings);
		index.EnsureRoot(tempRoot);

		E621Post samplePost = BuildSamplePost(4892104, E621Rating.Safe, score: 120, artists: ["fluffy_wolf"], generals: ["autumn_forest", "sunset"]);
		DownloadedPostSnapshot snapshot = DownloadedPostSnapshotMapper.ToSnapshot(samplePost);

		index.Upsert(tempRoot, "e621.net", "4892104", "0123456789abcdef0123456789abcdef", filePath, snapshot);

		IReadOnlyList<DownloadedFileRecord> records = index.GetRecordsSnapshot();
		Assert.Single(records);
		DownloadedFileRecord rec = records[0];
		Assert.True(rec.HasMetadataSnapshot);
		Assert.Equal(4892104, rec.PostId);
		Assert.Equal("fluffy_wolf", rec.SubFolder);
		Assert.Equal("s", rec.Rating);
		Assert.Equal(120, rec.Score);
		Assert.Contains("fluffy_wolf", rec.TagsSnapshot!.Artist!);
		Assert.Contains("autumn_forest", rec.TagsSnapshot!.General!);

		// Plain re-upsert without metadata must NOT wipe out existing offline tags.
		index.Upsert(tempRoot, "e621.net", "4892104", null, filePath);
		IReadOnlyList<DownloadedFileRecord> afterPlain = index.GetRecordsSnapshot();
		Assert.Single(afterPlain);
		Assert.True(afterPlain[0].HasMetadataSnapshot);
		Assert.Contains("autumn_forest", afterPlain[0].TagsSnapshot!.General!);
		Assert.Equal("0123456789abcdef0123456789abcdef", afterPlain[0].Md5);
	}

	[Fact]
	public async Task PruneMissingFilesAsync_and_RemoveRecords_clean_missing_entries() {
		string f1 = Path.Combine(tempRoot, "1001.png");
		string f2 = Path.Combine(tempRoot, "1002.png");
		System.IO.File.WriteAllBytes(f1, CreateTinyPngBytes(8, 8));
		System.IO.File.WriteAllBytes(f2, CreateTinyPngBytes(8, 8));

		FakeAppSettingsService settings = new(tempRoot);
		using DownloadIndexService index = new(settings);
		index.EnsureRoot(tempRoot);
		index.Upsert(tempRoot, "e621.net", "1001", null, f1);
		index.Upsert(tempRoot, "e621.net", "1002", null, f2);

		System.IO.File.Delete(f1);
		int pruned = await index.PruneMissingFilesAsync();
		Assert.Equal(1, pruned);
		Assert.False(index.IsDownloaded("e621.net", "1001"));
		Assert.True(index.IsDownloaded("e621.net", "1002"));

		int removed = index.RemoveRecords([DownloadedFileRecord.MakeId("e621.net", "1002")]);
		Assert.Equal(1, removed);
		Assert.Empty(index.GetRecordsSnapshot());
	}

	[Fact]
	public void QueryLibrary_enforces_site_scope_e926_safe_guard_folder_facets_and_ast_search() {
		DownloadedFileRecord recSafeWolf = BuildRecord("e621.net", 101, "fluffy_wolf", "s", score: 80, ext: "png", artists: ["fluffy_wolf"], generals: ["forest"]);
		DownloadedFileRecord recExplicitWolf = BuildRecord("e621.net", 102, "fluffy_wolf", "e", score: 200, ext: "webm", artists: ["fluffy_wolf"], generals: ["night", "animated"]);
		DownloadedFileRecord recFloofSafe = BuildRecord("floofgens.net", 501, "cyber_fox", "s", score: 45, ext: "jpg", artists: ["cyber_fox"], generals: ["forest"]);

		List<DownloadedFileRecord> all = [recSafeWolf, recExplicitWolf, recFloofSafe];

		// 1. E621 window, default single-site scope: sees 101 & 102, not floofgens 501.
		LocalLibraryQueryResult e621Res = DownloadLibraryScannerService.QueryLibrary(
			all,
			tempRoot,
			ModuleType.E621,
			showAllSites: false,
			selectedFolderKey: null,
			searchQuery: "fluffy_wolf -animated",
			mediaFilter: PageMediaFilter.All,
			sortMode: LocalLibrarySortMode.ScoreDescending);
		Assert.Equal(2, e621Res.TotalSiteRecords);
		Assert.Single(e621Res.FilteredRecords);
		Assert.Equal(101, e621Res.FilteredRecords[0].PostId);

		// 2. E926 window with showAllSites=true MUST still strip Explicit record 102!
		LocalLibraryQueryResult e926AllSites = DownloadLibraryScannerService.QueryLibrary(
			all,
			tempRoot,
			ModuleType.E926,
			showAllSites: true,
			selectedFolderKey: null,
			searchQuery: string.Empty,
			mediaFilter: PageMediaFilter.All,
			sortMode: LocalLibrarySortMode.PostIdDescending);
		Assert.Equal(2, e926AllSites.TotalSiteRecords);
		Assert.DoesNotContain(e926AllSites.FilteredRecords, static r => r.PostId == 102);
		Assert.Equal(3, e926AllSites.FolderFacets.Count); // All + fluffy_wolf + cyber_fox
	}

	[Fact]
	public void InferFileIdentity_and_SidecarParser_extract_ids_sites_and_categorized_tags() {
		(string site1, string item1, int post1, string? md5_1) = DownloadLibraryScannerService.InferFileIdentity(
			@"D:\Downloads\floofgens_987654_cyber_fox.png",
			"e621.net");
		Assert.Equal("floofgens.net", site1);
		Assert.Equal("987654", item1);
		Assert.Equal(987654, post1);
		Assert.Null(md5_1);

		(string site2, string item2, int post2, string? md5_2) = DownloadLibraryScannerService.InferFileIdentity(
			@"D:\Downloads\a1b2c3d4e5f60718293a4b5c6d7e8f90.webm",
			"e621.net");
		Assert.Equal("e621.net", site2);
		Assert.Equal("md5:a1b2c3d4e5f60718293a4b5c6d7e8f90", item2);
		Assert.Equal(0, post2);
		Assert.Equal("a1b2c3d4e5f60718293a4b5c6d7e8f90", md5_2);

		string sidecar = "artist:fluffy_wolf\r\ncharacter: bolt \r\nspecies:canine\r\nautumn_leaves\r\nrating:safe";
		DownloadedPostSnapshot? parsed = DownloadedPostSnapshotMapper.TryParseSidecarText(sidecar, postId: 42, ext: ".png", fileSize: 1024);
		Assert.NotNull(parsed);
		Assert.Equal("s", parsed!.Rating);
		Assert.Contains("fluffy_wolf", parsed.Tags!.Artist!);
		Assert.Contains("bolt", parsed.Tags!.Character!);
		Assert.Contains("canine", parsed.Tags!.Species!);
		Assert.Contains("autumn_leaves", parsed.Tags!.General!);
	}

	[Fact]
	public async Task EnsureThumbnailAsync_and_NullImageSourceConverter_do_not_lock_local_files() {
		string imgPath = Path.Combine(tempRoot, "445566.png");
		System.IO.File.WriteAllBytes(imgPath, CreateTinyPngBytes(64, 48));

		string? thumbPath = await DownloadThumbnailHelper.EnsureThumbnailAsync(tempRoot, "e621.net", "445566", imgPath);
		Assert.NotNull(thumbPath);
		Assert.True(System.IO.File.Exists(thumbPath!));

		NullImageSourceConverter converter = new();
		string fileUri = new Uri(thumbPath!).AbsoluteUri;
		object converted = converter.Convert(fileUri, typeof(ImageSource), null, CultureInfo.InvariantCulture);
		Assert.IsAssignableFrom<BitmapSource>(converted);

		// Deleting immediately must succeed without IOException (proves BitmapCacheOption.OnLoad closed the stream).
		DownloadThumbnailHelper.TryDeleteThumbnail(tempRoot, "e621.net", "445566");
		Assert.False(System.IO.File.Exists(thumbPath!));
	}

	[Fact]
	public void ToLocalE621Post_preserves_remote_fallback_for_reverse_image_search() {
		DownloadedFileRecord rec = BuildRecord("e621.net", 778899, "fluffy_wolf", "s", score: 15, ext: "png", artists: ["fluffy_wolf"], generals: ["sky"]);
		rec.RemoteSampleUrl = "https://static1.e621.net/data/sample/aa/bb/aabbcc.jpg";

		E621Post localPost = DownloadedPostSnapshotMapper.ToLocalE621Post(rec, tempRoot);
		Assert.True(localPost.IsLocalLibraryPost);
		Assert.False(localPost.HasNoValidURLs());
		Assert.StartsWith("file:///", localPost.File!.URL, StringComparison.OrdinalIgnoreCase);

		string? reverseUrl = ReverseImageSearchHelper.SelectSearchableImageUrl(localPost);
		Assert.Equal(rec.RemoteSampleUrl, reverseUrl);

		// PostImageLoader must deduplicate identical Preview/Sample URLs without infinite recursion.
		string sameUrl = new Uri(Path.Combine(tempRoot, "same_url.png")).AbsoluteUri;
		E621Post duplicateUrlPost = new() {
			ID = 888999,
			Preview = new Preview { URL = sameUrl },
			Sample = new Sample { Has = true, URL = sameUrl },
		};
		using YiffBrowser.E621.Models.PostImageLoader loader = new(duplicateUrlPost);
		Assert.True(loader.Sample.IsNull);
	}

	private static DownloadedFileRecord BuildRecord(
		string site,
		int postId,
		string subFolder,
		string rating,
		int score,
		string ext,
		string[] artists,
		string[] generals) => new() {
			Id = DownloadedFileRecord.MakeId(site, postId.ToString()),
			Site = site,
			ItemId = postId.ToString(),
			PostId = postId,
			FileName = $"{postId}.{ext}",
			RelativePath = string.IsNullOrEmpty(subFolder) ? $"{postId}.{ext}" : Path.Combine(subFolder, $"{postId}.{ext}"),
			SubFolder = subFolder,
			DownloadedAt = DateTime.Now,
			FileSize = 4096,
			Width = 1920,
			Height = 1080,
			Ext = ext,
			Rating = rating,
			Score = score,
			HasMetadataSnapshot = true,
			TagsSnapshot = new DownloadedPostTagsSnapshot {
				Artist = [.. artists],
				General = [.. generals],
			},
		};

	private static E621Post BuildSamplePost(int id, E621Rating rating, int score, string[] artists, string[] generals) => new() {
		ID = id,
		Rating = rating,
		Score = new Score { Total = score, Up = score },
		File = new Models.E621.File {
			Width = 1920,
			Height = 1080,
			Size = 8192,
			Ext = "png",
			Md5 = "0123456789abcdef0123456789abcdef",
			URL = $"https://static1.e621.net/data/01/23/{id}.png",
		},
		Preview = new Preview {
			Width = 150,
			Height = 150,
			URL = $"https://static1.e621.net/data/preview/01/23/{id}.jpg",
		},
		Tags = new Tags {
			Artist = [.. artists],
			General = [.. generals],
		},
	};

	private static byte[] CreateTinyPngBytes(int width, int height) {
		int stride = width * 4;
		byte[] pixels = new byte[height * stride];
		for (int i = 0; i < pixels.Length; i += 4) {
			pixels[i] = 180;
			pixels[i + 1] = 120;
			pixels[i + 2] = 60;
			pixels[i + 3] = 255;
		}
		BitmapSource bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
		PngBitmapEncoder encoder = new();
		encoder.Frames.Add(BitmapFrame.Create(bmp));
		using MemoryStream ms = new();
		encoder.Save(ms);
		return ms.ToArray();
	}
}
