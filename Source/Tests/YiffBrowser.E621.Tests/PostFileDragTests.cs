using System.Collections.Specialized;
using System.IO;
using System.Windows;
using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Tests;

public sealed class PostFileDragTests : IDisposable {
	private readonly string tempDir;

	public PostFileDragTests() {
		tempDir = Path.Combine(Path.GetTempPath(), "YiffBrowserTests_Drag_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
	}

	public void Dispose() {
		try {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		} catch {
		}
	}

#pragma warning disable CS0067
	private sealed class FakeDownloadIndexService : IDownloadIndexService {
		private readonly Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);

		public event EventHandler? IndexChanged;
		public string? CurrentRootFolder => null;

		public void Register(string site, int postId, string path) =>
			files[$"{site}:{postId}"] = path;

		public void EnsureRoot(string? downloadRootFolder) { }
		public bool IsDownloaded(string site, string itemId) => files.ContainsKey($"{site}:{itemId}");

		public bool IsDownloaded(string site, string itemId, out string? absolutePath) {
			if (files.TryGetValue($"{site}:{itemId}", out string? path) && System.IO.File.Exists(path)) {
				absolutePath = path;
				return true;
			}
			absolutePath = null;
			return false;
		}

		public void Upsert(string downloadRootFolder, string site, string itemId, string? md5, string absoluteFilePath) {
			files[$"{site}:{itemId}"] = absoluteFilePath;
		}

		public void Dispose() { }
	}
#pragma warning restore CS0067

	private static E621Post MakePost(int id, string ext = "png", string md5 = "8f3a2c9e1b4d7a60c5e8f1a2b3c4d5e6", string[]? artists = null, long size = 0) => new() {
		ID = id,
		File = new Models.E621.File {
			Ext = ext,
			Md5 = md5,
			Size = size,
			URL = $"https://static1.e621.net/data/8f/3a/{md5}.{ext}",
		},
		Tags = new Tags {
			Artist = artists?.ToList() ?? [],
		},
	};

	[Fact]
	public void ResolveDragExportFiles_ReusesExistingDownloadedFileDirectly() {
		string downloadedFile = Path.Combine(tempDir, "downloads", "4812050 - fluffy_paw.png");
		Directory.CreateDirectory(Path.GetDirectoryName(downloadedFile)!);
		byte[] payload = [1, 2, 3, 4, 5, 6];
		System.IO.File.WriteAllBytes(downloadedFile, payload);

		FakeDownloadIndexService index = new();
		index.Register("e621.net", 4812050, downloadedFile);

		string stagingRoot = Path.Combine(tempDir, "staging");
		E621Post post = MakePost(4812050, "png", artists: ["fluffy_paw"], size: payload.Length);

		DragExportResolution result = PostFileDragHelper.ResolveDragExportFiles(
			[post, post], // Duplicate post IDs must be deduplicated
			ModuleType.E621,
			stagingRoot,
			downloadIndex: index,
			blacklistPredicate: _ => false,
			fileNameTemplateOverride: "<id> - <authors>");

		Assert.Single(result.ReadyFiles);
		Assert.Equal(downloadedFile, result.ReadyFiles[0]);
		Assert.Empty(result.UncachedPosts);
		Assert.Equal(0, result.BlockedCount);
	}

	[Fact]
	public void TryStageFromExistingFile_And_AllocateUniqueFileName_PreserveBytesAndPreventCollision() {
		string sourceFile = Path.Combine(tempDir, "cache", "file-8f3a2c9e.webm");
		Directory.CreateDirectory(Path.GetDirectoryName(sourceFile)!);
		byte[] payload = [10, 20, 30, 40, 50, 60, 70];
		System.IO.File.WriteAllBytes(sourceFile, payload);

		HashSet<string> reserved = new(StringComparer.OrdinalIgnoreCase);
		string name1 = PostFileDragHelper.AllocateUniqueFileName("9001 - artist.webm", reserved);
		string name2 = PostFileDragHelper.AllocateUniqueFileName("9001 - artist.webm", reserved);

		Assert.Equal("9001 - artist.webm", name1);
		Assert.Equal("9001 - artist (2).webm", name2);

		string stagedFile = Path.Combine(tempDir, "staging", name1);
		Assert.True(PostFileDragHelper.TryStageFromExistingFile(sourceFile, stagedFile));
		Assert.True(System.IO.File.Exists(stagedFile));
		Assert.Equal(payload, System.IO.File.ReadAllBytes(stagedFile));
	}

	[Fact]
	public void ResolveDragExportFiles_BlocksBlacklistedPosts_AndReportsUncachedPosts() {
		FakeDownloadIndexService index = new();
		string stagingRoot = Path.Combine(tempDir, "staging");

		E621Post blockedPost = MakePost(101, "png", md5: "11111111111111111111111111111111");
		E621Post uncachedPost = MakePost(202, "png", md5: "22222222222222222222222222222222");

		DragExportResolution result = PostFileDragHelper.ResolveDragExportFiles(
			[blockedPost, uncachedPost],
			ModuleType.E621,
			stagingRoot,
			downloadIndex: index,
			blacklistPredicate: p => p.ID == 101,
			fileNameTemplateOverride: "<id>");

		Assert.Empty(result.ReadyFiles);
		Assert.Equal(1, result.BlockedCount);
		Assert.Single(result.UncachedPosts);
		Assert.Equal(202, result.UncachedPosts[0].ID);
	}

	[Fact]
	public void BuildFileDropDataObject_PopulatesFileDropOnly_WithoutTextPollution() {
		bool passed = false;
		Thread sta = new(() => {
			string fileA = Path.Combine(tempDir, "1001.png");
			string fileB = Path.Combine(tempDir, "1002.webm");
			System.IO.File.WriteAllBytes(fileA, [1, 2, 3]);
			System.IO.File.WriteAllBytes(fileB, [4, 5, 6]);

			FakeDownloadIndexService index = new();
			index.Register("e621.net", 1001, fileA);
			index.Register("e621.net", 1002, fileB);

			DependencyObject dummySource = new();
			DataObject? capturedData = null;
			DragDropEffects capturedEffects = DragDropEffects.None;

			bool started = PostFileDragHelper.TryBeginDrag(
				dummySource,
				[MakePost(1001, "png"), MakePost(1002, "webm")],
				ModuleType.E621,
				downloadIndex: index,
				stagingRoot: Path.Combine(tempDir, "staging"),
				blacklistPredicate: _ => false,
				dragInvoker: (_, data, effects) => {
					capturedData = data;
					capturedEffects = effects;
					return DragDropEffects.Copy;
				});

			Assert.True(started);
			Assert.Equal(DragDropEffects.Copy, capturedEffects);
			Assert.NotNull(capturedData);
			Assert.True(capturedData!.ContainsFileDropList());
			Assert.False(capturedData.ContainsText());

			StringCollection dropList = capturedData.GetFileDropList();
			Assert.Equal([fileA, fileB], dropList.Cast<string>().ToArray());
			passed = true;
		});
		sta.SetApartmentState(ApartmentState.STA);
		sta.Start();
		sta.Join();
		Assert.True(passed);
	}

	[Fact]
	public void PruneStaleStagedFiles_DeletesExpiredFilesAndKeepsFreshOnes() {
		string stagingRoot = Path.Combine(tempDir, "prune");
		Directory.CreateDirectory(stagingRoot);

		string staleFile = Path.Combine(stagingRoot, "old.png");
		string freshFile = Path.Combine(stagingRoot, "fresh.png");
		System.IO.File.WriteAllBytes(staleFile, [1]);
		System.IO.File.WriteAllBytes(freshFile, [2]);
		System.IO.File.SetLastWriteTimeUtc(staleFile, DateTime.UtcNow.AddHours(-5));
		System.IO.File.SetLastWriteTimeUtc(freshFile, DateTime.UtcNow);

		int deleted = PostFileDragHelper.PruneStaleStagedFiles(stagingRoot, TimeSpan.FromHours(2));
		Assert.Equal(1, deleted);
		Assert.False(System.IO.File.Exists(staleFile));
		Assert.True(System.IO.File.Exists(freshFile));
	}

	[Fact]
	public void ImageViewer_CanPanInViewport_DistinguishesFittedFromZoomedOrTallComic() {
		WpfTestApplicationHost.Run(() => {
			byte[] pngBytes;
			{
				System.Windows.Media.Imaging.WriteableBitmap wb = new(1600, 1200, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null);
				System.Windows.Media.Imaging.PngBitmapEncoder enc = new();
				enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(wb));
				using MemoryStream ms = new();
				enc.Save(ms);
				pngBytes = ms.ToArray();
			}

			System.Windows.Media.Imaging.BitmapImage bmp = new();
			using (MemoryStream stream = new(pngBytes, writable: false)) {
				bmp.BeginInit();
				bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
				bmp.StreamSource = stream;
				bmp.EndInit();
				bmp.Freeze();
			}

			YiffBrowser.BaseFramework.Controls.ImageViewer viewer = new() {
				Width = 800,
				Height = 600,
				DefaultFitMode = YiffBrowser.BaseFramework.Enums.ImageFitMode.FitWindow,
			};
			viewer.Measure(new Size(800, 600));
			viewer.Arrange(new Rect(0, 0, 800, 600));
			viewer.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
			viewer.SetBitmapImage(bmp);
			viewer.UpdateLayout();

			// Fitted 1600x1200 inside 800x600 -> 800x600 -> cannot pan, so plain drag exports file.
			Assert.False(viewer.CanPanInViewport);

			// Zoomed to 1:1 ActualSize (1600x1200 > 800x600) -> can pan, so plain drag pans image.
			viewer.DefaultFitMode = YiffBrowser.BaseFramework.Enums.ImageFitMode.ActualSize;
			viewer.UpdateLayout();
			Assert.True(viewer.CanPanInViewport);

			// Tall comic 800x2400 in FitWidth mode -> height 2400 > 600 -> can pan vertically.
			byte[] tallBytes;
			{
				System.Windows.Media.Imaging.WriteableBitmap tallWb = new(800, 2400, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null);
				System.Windows.Media.Imaging.PngBitmapEncoder enc = new();
				enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(tallWb));
				using MemoryStream ms = new();
				enc.Save(ms);
				tallBytes = ms.ToArray();
			}
			System.Windows.Media.Imaging.BitmapImage tallBmp = new();
			using (MemoryStream stream = new(tallBytes, writable: false)) {
				tallBmp.BeginInit();
				tallBmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
				tallBmp.StreamSource = stream;
				tallBmp.EndInit();
				tallBmp.Freeze();
			}

			viewer.DefaultFitMode = YiffBrowser.BaseFramework.Enums.ImageFitMode.FitWidth;
			viewer.SetBitmapImage(tallBmp);
			viewer.UpdateLayout();
			Assert.True(viewer.CanPanInViewport);
		});
	}
}
