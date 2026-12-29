using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

internal readonly record struct DragExportResolution(
	IReadOnlyList<string> ReadyFiles,
	IReadOnlyList<E621Post> UncachedPosts,
	int BlockedCount
);

internal readonly record struct CollectionReorderDragPayload(
	string CollectionId,
	ModuleType ModuleType,
	int[] PostIds
);

internal static class PostFileDragHelper {
	public const double DragThresholdDip = 12.0;
	public const double HeaderDragThresholdDip = 10.0;
	public const string CollectionReorderDataFormat = "YiffBrowser.CollectionReorder";

	private const long CleanupIntervalMs = 15 * 60 * 1000L;
	private static readonly TimeSpan StagedFileMaxAge = TimeSpan.FromHours(2);
	private static readonly ConcurrentDictionary<string, byte> inflightPrefetches = new(StringComparer.OrdinalIgnoreCase);

	private static long lastCleanupTickMs;
	private static bool isDragging;

	[DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, nint lpSecurityAttributes);

	public static string GetDefaultStagingRoot() =>
		Path.Combine(Path.GetTempPath(), AppConfig.AppName, "DragExport");

	public static bool IsPostBlockedForExport(E621Post? post, ModuleType moduleType, Func<E621Post, bool>? blacklistPredicate = null) {
		if (post == null || post.ID <= 0 || AppConfig.SafeMode) {
			return true;
		}

		if (blacklistPredicate != null) {
			return blacklistPredicate(post);
		}

		if (IoC.Container == null) {
			return false;
		}

		try {
			TagListsService service = TagListsService.Get(moduleType);
			PostTagAppearance appearance = service.Evaluate(post);
			return appearance.IsBlacklisted && !service.IsRevealed(post.ID);
		} catch {
			return false;
		}
	}

	public static bool TryBeginDrag(
		DependencyObject dragSource,
		IReadOnlyList<E621Post> posts,
		ModuleType moduleType,
		Action<string>? showToast = null,
		IDownloadIndexService? downloadIndex = null,
		string? stagingRoot = null,
		Func<E621Post, bool>? blacklistPredicate = null,
		Func<DependencyObject, DataObject, DragDropEffects, DragDropEffects>? dragInvoker = null,
		CollectionReorderDragPayload? collectionReorderPayload = null) {
		if (isDragging || dragSource == null || posts == null || posts.Count == 0) {
			return false;
		}

		bool hasReorderPayload = collectionReorderPayload is { PostIds.Length: > 0 };
		string effectiveStagingRoot = string.IsNullOrWhiteSpace(stagingRoot) ? GetDefaultStagingRoot() : stagingRoot;
		ScheduleStaleCleanupIfDue(effectiveStagingRoot);

		DragExportResolution resolution = ResolveDragExportFiles(
			posts,
			moduleType,
			effectiveStagingRoot,
			downloadIndex,
			blacklistPredicate);

		if (resolution.UncachedPosts.Count > 0 && !hasReorderPayload) {
			QueueBackgroundPreCache(resolution.UncachedPosts, moduleType, effectiveStagingRoot, notifyToast: resolution.ReadyFiles.Count == 0 ? showToast : null);
		}

		if (resolution.ReadyFiles.Count == 0 && !hasReorderPayload) {
			if (resolution.UncachedPosts.Count > 0) {
				LocalizationService loc = LocalizationService.Instance;
				string msg = resolution.UncachedPosts.Count == 1
					? loc.Format(LocKeys.E621_DragExport_CachingSingle, resolution.UncachedPosts[0].ID)
					: loc.Format(LocKeys.E621_DragExport_CachingMultiple, resolution.UncachedPosts.Count);
				showToast?.Invoke(msg);
			} else if (resolution.BlockedCount == 0) {
				showToast?.Invoke(LocalizationService.Instance.GetString(LocKeys.E621_DragExport_NoMedia));
			}
			return false;
		}

		DataObject dataObject = resolution.ReadyFiles.Count > 0
			? BuildFileDropDataObject(resolution.ReadyFiles)
			: new DataObject();
		DragDropEffects allowedEffects = resolution.ReadyFiles.Count > 0
			? DragDropEffects.Copy
			: DragDropEffects.None;

		if (hasReorderPayload) {
			dataObject.SetData(CollectionReorderDataFormat, collectionReorderPayload!.Value);
			allowedEffects |= DragDropEffects.Move;
		}

		Func<DependencyObject, DataObject, DragDropEffects, DragDropEffects> invoker = dragInvoker ?? DragDrop.DoDragDrop;

		isDragging = true;
		try {
			_ = invoker(dragSource, dataObject, allowedEffects);
			return true;
		} catch (COMException) {
			return false;
		} catch (InvalidOperationException) {
			return false;
		} finally {
			isDragging = false;
		}
	}

	public static DataObject BuildFileDropDataObject(IReadOnlyList<string> filePaths) {
		StringCollection dropList = [];
		foreach (string path in filePaths) {
			if (!string.IsNullOrWhiteSpace(path)) {
				dropList.Add(path);
			}
		}

		DataObject dataObject = new();
		dataObject.SetFileDropList(dropList);
		return dataObject;
	}

	public static DragExportResolution ResolveDragExportFiles(
		IReadOnlyList<E621Post> posts,
		ModuleType moduleType,
		string stagingRoot,
		IDownloadIndexService? downloadIndex = null,
		Func<E621Post, bool>? blacklistPredicate = null,
		string? fileNameTemplateOverride = null) {
		List<string> readyFiles = [];
		List<E621Post> uncachedPosts = [];
		HashSet<int> seenPostIds = [];
		HashSet<string> reservedNames = new(StringComparer.OrdinalIgnoreCase);
		int blockedCount = 0;

		string site = E621API.GetHost(moduleType);
		IDownloadIndexService? effectiveIndex = downloadIndex ?? TryGetDownloadIndex();
		string template = ResolveEffectiveTemplate(fileNameTemplateOverride);

		foreach (E621Post? post in posts) {
			if (post == null || post.ID <= 0 || !seenPostIds.Add(post.ID)) {
				continue;
			}

			if (IsPostBlockedForExport(post, moduleType, blacklistPredicate)) {
				blockedCount++;
				continue;
			}

			if (effectiveIndex != null
				&& effectiveIndex.IsDownloaded(site, post.ID.ToString(), out string? downloadedPath)
				&& !string.IsNullOrWhiteSpace(downloadedPath)
				&& System.IO.File.Exists(downloadedPath)) {
				readyFiles.Add(downloadedPath);
				reservedNames.Add(Path.GetFileName(downloadedPath));
				continue;
			}

			string? fileUrl = post.File?.URL;
			if (string.IsNullOrWhiteSpace(fileUrl)) {
				continue;
			}

			string targetFileName = AllocateUniqueFileName(BuildTargetFileName(post, site, template), reservedNames);
			string stagedPath = Path.Combine(stagingRoot, targetFileName);
			long expectedSize = post.File?.Size ?? 0;

			if (TryReuseValidStagedFile(stagedPath, expectedSize)) {
				readyFiles.Add(stagedPath);
				continue;
			}

			MediaCacheKey? fileKey = E621MediaCacheKeys.For(post, E621MediaCacheKeys.File, fileUrl);
			if (fileKey != null && MediaDiskCache.TryGetExistingFile(fileKey, expectedSize, out string cachedFilePath)) {
				if (TryStageFromExistingFile(cachedFilePath, stagedPath)) {
					readyFiles.Add(stagedPath);
					continue;
				}
			}

			if (TryStageFromInMemoryCache(post, fileUrl, fileKey, stagedPath)) {
				readyFiles.Add(stagedPath);
				continue;
			}

			uncachedPosts.Add(post);
		}

		return new DragExportResolution(readyFiles, uncachedPosts, blockedCount);
	}

	internal static string BuildTargetFileName(E621Post post, string site, string template) {
		E621PostDownloadable item = new(post, site);
		string generated = NameTemplateHandler.GenerateFilename(item, template);
		if (!string.IsNullOrWhiteSpace(generated)) {
			return generated;
		}

		string ext = (post.File?.Ext ?? "bin").TrimStart('.');
		if (string.IsNullOrWhiteSpace(ext)) {
			ext = "bin";
		}
		return $"{post.ID}.{ext}";
	}

	internal static string AllocateUniqueFileName(string desiredFileName, HashSet<string> reservedNames) {
		if (reservedNames.Add(desiredFileName)) {
			return desiredFileName;
		}

		string stem = Path.GetFileNameWithoutExtension(desiredFileName);
		string ext = Path.GetExtension(desiredFileName);
		for (int suffix = 2; suffix < 10_000; suffix++) {
			string candidate = $"{stem} ({suffix}){ext}";
			if (reservedNames.Add(candidate)) {
				return candidate;
			}
		}

		string fallback = $"{stem}_{Guid.NewGuid():N}{ext}";
		reservedNames.Add(fallback);
		return fallback;
	}

	internal static bool TryStageFromExistingFile(string sourcePath, string stagedPath) {
		try {
			string? dir = Path.GetDirectoryName(stagedPath);
			if (!string.IsNullOrEmpty(dir)) {
				Directory.CreateDirectory(dir);
			}

			FileInfo sourceInfo = new(sourcePath);
			if (!sourceInfo.Exists || sourceInfo.Length <= 0) {
				return false;
			}

			if (System.IO.File.Exists(stagedPath)) {
				FileInfo existingInfo = new(stagedPath);
				if (existingInfo.Length == sourceInfo.Length) {
					TouchFileUtc(stagedPath);
					return true;
				}
				System.IO.File.Delete(stagedPath);
			}

			if (CreateHardLinkW(stagedPath, sourcePath, nint.Zero)) {
				TouchFileUtc(stagedPath);
				return true;
			}

			System.IO.File.Copy(sourcePath, stagedPath, overwrite: true);
			TouchFileUtc(stagedPath);
			return true;
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	private static bool TryReuseValidStagedFile(string stagedPath, long expectedSize) {
		try {
			FileInfo info = new(stagedPath);
			if (!info.Exists || info.Length <= 0) {
				return false;
			}

			if (expectedSize > 0 && info.Length != expectedSize) {
				return false;
			}

			TouchFileUtc(stagedPath);
			return true;
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	private static bool TryStageFromInMemoryCache(E621Post post, string fileUrl, MediaCacheKey? fileKey, string stagedPath) {
		try {
			E621FileType fileType = post.GetFileType();
			if (fileType.IsVideo()) {
				VideoCacheItem videoItem = VideoCacheService.Get(fileUrl, post.File?.Size ?? 0, fileKey);
				if (!string.IsNullOrWhiteSpace(videoItem.LocalPath) && System.IO.File.Exists(videoItem.LocalPath)) {
					return TryStageFromExistingFile(videoItem.LocalPath, stagedPath);
				}

				using MemoryStream? videoStream = videoItem.CreateReadStream();
				if (videoStream != null && videoStream.Length > 0) {
					WriteStreamAtomically(stagedPath, videoStream);
					return true;
				}
				return false;
			}

			BitmapCacheItem bitmapItem = BitmapCacheService.Get(fileUrl, fileKey);
			if (!bitmapItem.HasCompleted) {
				return false;
			}

			if (bitmapItem.GifImage != null) {
				using MemoryStream? gifStream = bitmapItem.GifImage.GetMemoryStream();
				if (gifStream != null && gifStream.Length > 0) {
					WriteStreamAtomically(stagedPath, gifStream);
					return true;
				}
			}

			if (bitmapItem.Image != null) {
				WriteEncodedBitmapAtomically(stagedPath, bitmapItem.Image, post.File?.Ext);
				return true;
			}

			return false;
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) {
			return false;
		}
	}

	private static void WriteStreamAtomically(string targetPath, Stream source) {
		string? dir = Path.GetDirectoryName(targetPath);
		if (!string.IsNullOrEmpty(dir)) {
			Directory.CreateDirectory(dir);
		}

		string partial = $"{targetPath}.{Guid.NewGuid():N}.part";
		try {
			source.Position = 0;
			using (FileStream fs = new(partial, FileMode.Create, FileAccess.Write, FileShare.None)) {
				source.CopyTo(fs);
			}
			System.IO.File.Move(partial, targetPath, overwrite: true);
			TouchFileUtc(targetPath);
		} catch {
			TryDeleteQuietly(partial);
			throw;
		}
	}

	private static void WriteEncodedBitmapAtomically(string targetPath, BitmapSource bitmap, string? ext) {
		string? dir = Path.GetDirectoryName(targetPath);
		if (!string.IsNullOrEmpty(dir)) {
			Directory.CreateDirectory(dir);
		}

		BitmapEncoder encoder = (ext?.TrimStart('.').ToLowerInvariant()) switch {
			"jpg" or "jpeg" => new JpegBitmapEncoder { QualityLevel = 95 },
			_ => new PngBitmapEncoder(),
		};
		encoder.Frames.Add(BitmapFrame.Create(bitmap));

		string partial = $"{targetPath}.{Guid.NewGuid():N}.part";
		try {
			using (FileStream fs = new(partial, FileMode.Create, FileAccess.Write, FileShare.None)) {
				encoder.Save(fs);
			}
			System.IO.File.Move(partial, targetPath, overwrite: true);
			TouchFileUtc(targetPath);
		} catch {
			TryDeleteQuietly(partial);
			throw;
		}
	}

	private static void QueueBackgroundPreCache(
		IReadOnlyList<E621Post> uncachedPosts,
		ModuleType moduleType,
		string stagingRoot,
		Action<string>? notifyToast) {
		List<E621Post> toFetch = [];
		string site = E621API.GetHost(moduleType);

		foreach (E621Post post in uncachedPosts) {
			string? url = post.File?.URL;
			if (string.IsNullOrWhiteSpace(url)) {
				continue;
			}
			string inflightKey = $"{site}:{post.ID}";
			if (inflightPrefetches.TryAdd(inflightKey, 0)) {
				toFetch.Add(post);
			}
		}

		if (toFetch.Count == 0) {
			return;
		}

		string template = ResolveEffectiveTemplate(null);
		_ = Task.Run(async () => {
			int succeeded = 0;
			int firstSucceededId = 0;

			foreach (E621Post post in toFetch) {
				string inflightKey = $"{site}:{post.ID}";
				try {
					string? url = post.File?.URL;
					if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) {
						continue;
					}

					long expectedSize = post.File?.Size ?? 0;
					MediaCacheKey? key = E621MediaCacheKeys.For(post, E621MediaCacheKeys.File, url);
					if (MediaDiskCache.IsEnabled && key != null) {
						string? cached = await MediaDiskCache.DownloadToFileAsync(
							key,
							uri,
							expectedSize,
							progress: null,
							token: CancellationToken.None,
							priority: MediaDownloadPriority.Critical).ConfigureAwait(false);
						if (!string.IsNullOrWhiteSpace(cached)) {
							succeeded++;
							if (firstSucceededId == 0) {
								firstSucceededId = post.ID;
							}
							continue;
						}
					}

					string targetName = BuildTargetFileName(post, site, template);
					string stagedPath = Path.Combine(stagingRoot, targetName);
					string? dir = Path.GetDirectoryName(stagedPath);
					if (!string.IsNullOrEmpty(dir)) {
						Directory.CreateDirectory(dir);
					}
					string partial = $"{stagedPath}.{Guid.NewGuid():N}.part";
					try {
						TrafficCategory category = NetworkTrafficService.ResolveMediaCategory(E621MediaCacheKeys.File, uri);
						await MediaDownloadService.DownloadToFileAsync(uri, partial, MediaDownloadPriority.Critical, null, CancellationToken.None, category).ConfigureAwait(false);
						System.IO.File.Move(partial, stagedPath, overwrite: true);
						TouchFileUtc(stagedPath);
						succeeded++;
						if (firstSucceededId == 0) {
							firstSucceededId = post.ID;
						}
					} catch {
						TryDeleteQuietly(partial);
					}
				} catch {
				} finally {
					inflightPrefetches.TryRemove(inflightKey, out _);
				}
			}

			if (succeeded > 0 && notifyToast != null) {
				LocalizationService loc = LocalizationService.Instance;
				string readyMsg = succeeded == 1
					? loc.Format(LocKeys.E621_DragExport_ReadySingle, firstSucceededId)
					: loc.Format(LocKeys.E621_DragExport_ReadyMultiple, succeeded);
				if (Application.Current?.Dispatcher is { } dispatcher) {
					_ = dispatcher.BeginInvoke(() => notifyToast(readyMsg));
				} else {
					notifyToast(readyMsg);
				}
			}
		});
	}

	private static void ScheduleStaleCleanupIfDue(string stagingRoot) {
		long now = Environment.TickCount64;
		long prev = Volatile.Read(ref lastCleanupTickMs);
		if (prev != 0 && now - prev < CleanupIntervalMs) {
			return;
		}
		if (Interlocked.CompareExchange(ref lastCleanupTickMs, now, prev) != prev) {
			return;
		}

		_ = Task.Run(() => PruneStaleStagedFiles(stagingRoot, StagedFileMaxAge));
	}

	internal static int PruneStaleStagedFiles(string stagingRoot, TimeSpan maxAge) {
		if (string.IsNullOrWhiteSpace(stagingRoot) || !Directory.Exists(stagingRoot)) {
			return 0;
		}

		DateTime cutoffUtc = DateTime.UtcNow - maxAge;
		int deleted = 0;
		try {
			foreach (string filePath in Directory.EnumerateFiles(stagingRoot, "*", SearchOption.TopDirectoryOnly).ToArray()) {
				try {
					FileInfo info = new(filePath);
					if (info.Exists && info.LastWriteTimeUtc < cutoffUtc) {
						info.Delete();
						deleted++;
					}
				} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
				}
			}
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
		}

		return deleted;
	}

	private static IDownloadIndexService? TryGetDownloadIndex() {
		try {
			return DownloadIndexService.Instance;
		} catch {
			return null;
		}
	}

	private static string ResolveEffectiveTemplate(string? overrideTemplate) {
		if (!string.IsNullOrWhiteSpace(overrideTemplate)) {
			return overrideTemplate;
		}

		try {
			string configured = AppSettingsService.Instance.Model.FileNameTemplate;
			return string.IsNullOrWhiteSpace(configured) ? "<id>" : configured;
		} catch {
			return "<id>";
		}
	}

	private static void TouchFileUtc(string path) {
		try {
			System.IO.File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
		}
	}

	private static void TryDeleteQuietly(string path) {
		try {
			if (System.IO.File.Exists(path)) {
				System.IO.File.Delete(path);
			}
		} catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
		}
	}
}
