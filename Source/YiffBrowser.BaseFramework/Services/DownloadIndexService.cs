using LiteDB;
using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Interfaces;
using RW.Common.Helpers;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Services;

public readonly record struct ScannedDownloadFileEntry(
	string Site,
	string ItemId,
	string? Md5,
	string AbsoluteFilePath,
	DateTime DownloadedAt,
	DownloadedPostSnapshot? Metadata
);

public readonly record struct DownloadMetadataUpdateEntry(
	string Site,
	string ItemId,
	DownloadedPostSnapshot Metadata,
	string? Md5 = null
);

public interface IDownloadIndexService : IDisposable {
	/// <summary>Raised after the in-memory index changes (upsert, metadata backfill, root switch, prune, delete).</summary>
	event EventHandler? IndexChanged;

	string? CurrentRootFolder { get; }

	/// <summary>Opens or switches the index database under the given download root (settings folder).</summary>
	void EnsureRoot(string? downloadRootFolder);

	bool IsDownloaded(string site, string itemId);

	/// <summary>
	/// Returns whether the item is indexed and the file still exists under the current root.
	/// Missing files are pruned from the index.
	/// </summary>
	bool IsDownloaded(string site, string itemId, out string? absolutePath);

	/// <summary>
	/// Records a completed download under the batch destination root.
	/// Only updates the in-memory UI cache when that root is the current settings root.
	/// </summary>
	void Upsert(string downloadRootFolder, string site, string itemId, string? md5, string absoluteFilePath);

	/// <summary>
	/// Records a completed download alongside its offline post metadata snapshot.
	/// </summary>
	void Upsert(
		string downloadRootFolder,
		string site,
		string itemId,
		string? md5,
		string absoluteFilePath,
		DownloadedPostSnapshot? metadata) => Upsert(downloadRootFolder, site, itemId, md5, absoluteFilePath);

	/// <summary>
	/// Returns an immutable cached snapshot of all indexed records under <see cref="CurrentRootFolder"/>.
	/// Lazily loaded on first library open and invalidated automatically on mutations.
	/// </summary>
	IReadOnlyList<DownloadedFileRecord> GetRecordsSnapshot() => [];

	/// <summary>Resolves the full absolute path for a record under <see cref="CurrentRootFolder"/>, or null if outside root.</summary>
	string? TryResolveAbsolutePath(DownloadedFileRecord? record) => null;

	/// <summary>Returns the existing offline thumbnail path under <c>.yiffbrowser/thumbs/</c>, or null if not generated yet.</summary>
	string? TryGetExistingThumbnailPath(string site, string itemId) => null;

	/// <summary>Batch-inserts or updates newly scanned disk files in a single transaction.</summary>
	int UpsertScannedFilesBatch(IEnumerable<ScannedDownloadFileEntry> entries) => 0;

	/// <summary>Batch-updates metadata snapshots on existing records in a single transaction.</summary>
	int UpdateMetadataBatch(IEnumerable<DownloadMetadataUpdateEntry> updates) => 0;

	/// <summary>Removes records by composite ID (<c>site|itemId</c>) and optionally deletes cached thumbnails.</summary>
	int RemoveRecords(IEnumerable<string> recordIds, bool deleteThumbnails = true) => 0;

	/// <summary>Scans indexed records off the UI thread and removes entries whose local files no longer exist.</summary>
	Task<int> PruneMissingFilesAsync(CancellationToken token = default) => Task.FromResult(0);
}

/// <summary>
/// Per-download-folder LiteDB index at {root}/.yiffbrowser/index.db.
/// Keeps a lightweight memory set for O(1) online card lookups, plus a versioned lazy snapshot for the Local Library tab.
/// </summary>
public class DownloadIndexService : IDownloadIndexService, ISingletonDependency, IAppInitializeAsync {
	public static DownloadIndexService Instance { get => field!; private set; }

	private const string IndexFolderName = ".yiffbrowser";
	private const string IndexFileName = "index.db";
	private const string CollectionName = "downloaded_files";

	private readonly IAppSettingsService appSettingsService;
	private readonly object gate = new();
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(DownloadIndexService));

	private LiteDatabase? database;
	private ILiteCollection<DownloadedFileRecord>? collection;
	private string? currentRootFolder;
	private int memoryIndexGeneration;
	private int mutationVersion;
	private int cachedSnapshotVersion = -1;
	private IReadOnlyList<DownloadedFileRecord>? cachedRecordsSnapshot;

	/// <summary>Keys are DownloadedFileRecord.MakeId(site, itemId).</summary>
	private readonly HashSet<string> downloadedKeys = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Key → relative path under current root.</summary>
	private readonly Dictionary<string, string> relativePaths = new(StringComparer.OrdinalIgnoreCase);

	public event EventHandler? IndexChanged;

	public string? CurrentRootFolder {
		get {
			lock (gate) {
				return currentRootFolder;
			}
		}
	}

	string IAppInitializeAsync.Description => "Initializing Download Index";
	int IPriority.Priority => IntPriority.Normal;

	public DownloadIndexService(IAppSettingsService appSettingsService) {
		Instance = this;
		this.appSettingsService = appSettingsService;
	}

	async Task IAppInitializeAsync.AppInitializeAsync(IStatusReport statusReport) {
		EnsureRoot(appSettingsService.Model.DownloadFolderPath, loadMemoryIndex: false);
		QueueBackgroundMemoryIndexLoad();
		await Task.CompletedTask;
	}

	public void EnsureRoot(string? downloadRootFolder) => EnsureRoot(downloadRootFolder, loadMemoryIndex: true);

	private void EnsureRoot(string? downloadRootFolder, bool loadMemoryIndex) {
		string? normalized = NormalizeRoot(downloadRootFolder);
		bool raise;

		lock (gate) {
			if (string.Equals(currentRootFolder, normalized, StringComparison.OrdinalIgnoreCase)
				&& database != null) {
				return;
			}

			raise = OpenRoot_NoLock(normalized, loadMemoryIndex);
		}

		if (raise && loadMemoryIndex) {
			RaiseIndexChanged();
		}
	}

	public bool IsDownloaded(string site, string itemId) {
		if (site.IsBlank() || itemId.IsBlank()) {
			return false;
		}

		string key = DownloadedFileRecord.MakeId(site, itemId);
		string? verifyPath = null;
		lock (gate) {
			if (currentRootFolder.IsBlank() || !downloadedKeys.Contains(key)) {
				return false;
			}
			if (relativePaths.TryGetValue(key, out string? relative) && relative.IsNotBlank()) {
				string fullPath = Path.GetFullPath(Path.Combine(currentRootFolder, relative));
				if (IsPathUnderRoot(currentRootFolder, fullPath)) {
					verifyPath = fullPath;
				}
			}
		}

		if (verifyPath != null) {
			QueueBackgroundVerify(key, verifyPath);
		}
		return true;
	}

	private readonly HashSet<string> verifyingKeys = new(StringComparer.OrdinalIgnoreCase);

	private void QueueBackgroundVerify(string key, string fullPath) {
		lock (verifyingKeys) {
			if (!verifyingKeys.Add(key)) {
				return;
			}
		}

		_ = Task.Run(() => {
			try {
				if (File.Exists(fullPath)) {
					return;
				}

				bool pruned = false;
				string? rootToClean = null;
				string? siteToClean = null;
				string? itemToClean = null;
				lock (gate) {
					if (downloadedKeys.Remove(key)) {
						relativePaths.Remove(key);
						InvalidateSnapshotCache_NoLock();
						pruned = true;
						rootToClean = currentRootFolder;
						SplitCompositeKey(key, out siteToClean, out itemToClean);
						try {
							collection?.Delete(key);
						} catch (Exception ex) {
							Log.Warn(ex, "Failed to prune missing download index entry {Key}", key);
						}
					}
				}

				if (pruned) {
					DownloadThumbnailHelper.TryDeleteThumbnail(rootToClean, siteToClean, itemToClean);
					RaiseIndexChanged();
				}
			} finally {
				lock (verifyingKeys) {
					verifyingKeys.Remove(key);
				}
			}
		});
	}

	public void Dispose() {
		lock (gate) {
			CloseDatabase_NoLock();
		}
	}

	public bool IsDownloaded(string site, string itemId, out string? absolutePath) {
		absolutePath = null;
		if (site.IsBlank() || itemId.IsBlank()) {
			return false;
		}

		string key = DownloadedFileRecord.MakeId(site, itemId);
		bool pruned = false;
		string? rootForThumb = null;

		lock (gate) {
			if (currentRootFolder.IsBlank() || !downloadedKeys.Contains(key)) {
				return false;
			}

			if (!relativePaths.TryGetValue(key, out string? relative) || relative.IsBlank()) {
				return true;
			}

			string fullPath = Path.GetFullPath(Path.Combine(currentRootFolder, relative));
			if (!IsPathUnderRoot(currentRootFolder, fullPath)) {
				return true;
			}

			if (File.Exists(fullPath)) {
				absolutePath = fullPath;
				return true;
			}

			downloadedKeys.Remove(key);
			relativePaths.Remove(key);
			InvalidateSnapshotCache_NoLock();
			pruned = true;
			rootForThumb = currentRootFolder;
			try {
				collection?.Delete(key);
			} catch (Exception ex) {
				Log.Warn(ex, "Failed to prune missing download index entry {Key}", key);
				Debug.WriteLine($"Failed to prune missing download index entry '{key}': {ex.Message}");
			}
		}

		if (pruned) {
			DownloadThumbnailHelper.TryDeleteThumbnail(rootForThumb, site, itemId);
			RaiseIndexChanged();
		}

		return false;
	}

	public void Upsert(string downloadRootFolder, string site, string itemId, string? md5, string absoluteFilePath) =>
		Upsert(downloadRootFolder, site, itemId, md5, absoluteFilePath, metadata: null);

	public void Upsert(
		string downloadRootFolder,
		string site,
		string itemId,
		string? md5,
		string absoluteFilePath,
		DownloadedPostSnapshot? metadata) {
		if (downloadRootFolder.IsBlank() || site.IsBlank() || itemId.IsBlank() || absoluteFilePath.IsBlank()) {
			return;
		}

		string? normalizedRoot = NormalizeRoot(downloadRootFolder);
		if (normalizedRoot.IsBlank()) {
			return;
		}

		string fullPath = Path.GetFullPath(absoluteFilePath);
		if (!IsPathUnderRoot(normalizedRoot, fullPath)) {
			return;
		}

		long actualBytes = 0;
		try {
			FileInfo info = new(fullPath);
			if (info.Exists) {
				actualBytes = info.Length;
			}
		} catch {
		}

		string relative = Path.GetRelativePath(normalizedRoot, fullPath);
		string key = DownloadedFileRecord.MakeId(site, itemId);
		bool changed = false;

		lock (gate) {
			bool isCurrentRoot = string.Equals(currentRootFolder, normalizedRoot, StringComparison.OrdinalIgnoreCase);

			if (isCurrentRoot) {
				if (collection == null) {
					OpenRoot_NoLock(normalizedRoot, loadMemoryIndex: true);
				}

				if (collection == null) {
					return;
				}

				try {
					DownloadedFileRecord record = BuildMergedRecord_NoLock(collection, key, site, itemId, md5, fullPath, relative, DateTime.Now, actualBytes, metadata);
					collection.Upsert(record);
					_ = downloadedKeys.Add(key);
					relativePaths[key] = relative;
					InvalidateSnapshotCache_NoLock();
					changed = true;
				} catch (Exception ex) {
					Log.Warn(ex, "Failed to upsert download index entry {Key}", key);
					Debug.WriteLine($"Failed to upsert download index entry '{key}': {ex}");
				}
			} else {
				try {
					UpsertToRootFile(normalizedRoot, key, site, itemId, md5, fullPath, relative, actualBytes, metadata);
				} catch (Exception ex) {
					Log.Warn(ex, "Failed to upsert download index entry {Key} to {Root}", key, normalizedRoot);
					Debug.WriteLine($"Failed to upsert download index entry '{key}' to '{normalizedRoot}': {ex}");
				}
			}
		}

		if (changed) {
			RaiseIndexChanged();
		}
	}

	public IReadOnlyList<DownloadedFileRecord> GetRecordsSnapshot() {
		EnsureRoot(appSettingsService.Model.DownloadFolderPath, loadMemoryIndex: true);

		lock (gate) {
			if (cachedRecordsSnapshot != null && cachedSnapshotVersion == mutationVersion) {
				return cachedRecordsSnapshot;
			}

			if (collection == null || currentRootFolder.IsBlank()) {
				cachedRecordsSnapshot = [];
				cachedSnapshotVersion = mutationVersion;
				return cachedRecordsSnapshot;
			}

			List<DownloadedFileRecord> list = [];
			try {
				foreach (DownloadedFileRecord raw in collection.FindAll()) {
					if (raw.Id.IsBlank() || raw.Site.IsBlank() || raw.ItemId.IsBlank()) {
						continue;
					}

					DownloadedFileRecord normalized = raw.Clone();
					if (normalized.PostId <= 0 && int.TryParse(normalized.ItemId, out int parsedId) && parsedId > 0) {
						normalized.PostId = parsedId;
					}
					if (string.IsNullOrEmpty(normalized.SubFolder) && !string.IsNullOrWhiteSpace(normalized.RelativePath)) {
						normalized.SubFolder = DownloadedFileRecord.ResolveSubFolder(normalized.RelativePath);
					}
					if (string.IsNullOrWhiteSpace(normalized.Ext) && !string.IsNullOrWhiteSpace(normalized.FileName)) {
						normalized.Ext = DownloadedFileRecord.NormalizeExtension(normalized.FileName);
					}
					list.Add(normalized);
				}
			} catch (Exception ex) {
				Log.Warn(ex, "Failed to read download index snapshot");
			}

			cachedRecordsSnapshot = list;
			cachedSnapshotVersion = mutationVersion;
			return cachedRecordsSnapshot;
		}
	}

	public string? TryResolveAbsolutePath(DownloadedFileRecord? record) {
		if (record == null || record.RelativePath.IsBlank()) {
			return null;
		}

		string? root = CurrentRootFolder;
		if (root.IsBlank()) {
			return null;
		}

		try {
			string fullPath = Path.GetFullPath(Path.Combine(root, record.RelativePath));
			return IsPathUnderRoot(root, fullPath) ? fullPath : null;
		} catch {
			return null;
		}
	}

	public string? TryGetExistingThumbnailPath(string site, string itemId) {
		string? root = CurrentRootFolder;
		return DownloadThumbnailHelper.TryGetExistingThumbnailPath(root, site, itemId);
	}

	public int UpsertScannedFilesBatch(IEnumerable<ScannedDownloadFileEntry> entries) {
		if (entries == null) {
			return 0;
		}

		EnsureRoot(appSettingsService.Model.DownloadFolderPath, loadMemoryIndex: true);
		int count = 0;

		lock (gate) {
			if (database == null || collection == null || currentRootFolder.IsBlank()) {
				return 0;
			}

			string root = currentRootFolder;
			bool beganTrans = false;
			try {
				beganTrans = database.BeginTrans();
				foreach (ScannedDownloadFileEntry entry in entries) {
					if (entry.Site.IsBlank() || entry.ItemId.IsBlank() || entry.AbsoluteFilePath.IsBlank()) {
						continue;
					}

					string fullPath = Path.GetFullPath(entry.AbsoluteFilePath);
					if (!IsPathUnderRoot(root, fullPath)) {
						continue;
					}

					long fileSize = 0;
					try {
						FileInfo info = new(fullPath);
						if (info.Exists) {
							fileSize = info.Length;
						}
					} catch {
					}

					string relative = Path.GetRelativePath(root, fullPath);
					string key = DownloadedFileRecord.MakeId(entry.Site, entry.ItemId);
					DownloadedFileRecord record = BuildMergedRecord_NoLock(
						collection,
						key,
						entry.Site,
						entry.ItemId,
						entry.Md5,
						fullPath,
						relative,
						entry.DownloadedAt == default ? DateTime.Now : entry.DownloadedAt,
						fileSize,
						entry.Metadata);
					collection.Upsert(record);
					downloadedKeys.Add(key);
					relativePaths[key] = relative;
					count++;
				}

				if (beganTrans) {
					database.Commit();
				}
			} catch (Exception ex) {
				if (beganTrans) {
					try {
						database.Rollback();
					} catch {
					}
				}
				Log.Warn(ex, "Failed to batch upsert scanned download entries");
			}

			if (count > 0) {
				InvalidateSnapshotCache_NoLock();
			}
		}

		if (count > 0) {
			RaiseIndexChanged();
		}

		return count;
	}

	public int UpdateMetadataBatch(IEnumerable<DownloadMetadataUpdateEntry> updates) {
		if (updates == null) {
			return 0;
		}

		EnsureRoot(appSettingsService.Model.DownloadFolderPath, loadMemoryIndex: true);
		int updatedCount = 0;

		lock (gate) {
			if (database == null || collection == null || currentRootFolder.IsBlank()) {
				return 0;
			}

			bool beganTrans = false;
			try {
				beganTrans = database.BeginTrans();
				foreach (DownloadMetadataUpdateEntry entry in updates) {
					if (entry.Site.IsBlank() || entry.ItemId.IsBlank() || entry.Metadata == null) {
						continue;
					}

					string key = DownloadedFileRecord.MakeId(entry.Site, entry.ItemId);
					DownloadedFileRecord? existing = collection.FindById(key);
					if (existing == null) {
						continue;
					}

					if (!string.IsNullOrWhiteSpace(entry.Md5)) {
						existing.Md5 = entry.Md5;
					}
					existing.ApplySnapshot(entry.Metadata);
					collection.Update(existing);
					updatedCount++;
				}

				if (beganTrans) {
					database.Commit();
				}
			} catch (Exception ex) {
				if (beganTrans) {
					try {
						database.Rollback();
					} catch {
					}
				}
				Log.Warn(ex, "Failed to batch update download index metadata");
			}

			if (updatedCount > 0) {
				InvalidateSnapshotCache_NoLock();
			}
		}

		if (updatedCount > 0) {
			RaiseIndexChanged();
		}

		return updatedCount;
	}

	public int RemoveRecords(IEnumerable<string> recordIds, bool deleteThumbnails = true) {
		if (recordIds == null) {
			return 0;
		}

		string[] targets = recordIds.Where(id => id.IsNotBlank()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
		if (targets.Length == 0) {
			return 0;
		}

		int removed = 0;
		string? root = null;
		List<(string? Site, string? ItemId)> thumbsToDelete = [];

		lock (gate) {
			root = currentRootFolder;
			foreach (string key in targets) {
				bool wasInMem = downloadedKeys.Remove(key);
				relativePaths.Remove(key);
				bool wasInDb = false;
				try {
					wasInDb = collection?.Delete(key) == true;
				} catch (Exception ex) {
					Log.Warn(ex, "Failed to delete download index entry {Key}", key);
				}

				if (wasInMem || wasInDb) {
					removed++;
					if (deleteThumbnails) {
						SplitCompositeKey(key, out string? s, out string? id);
						thumbsToDelete.Add((s, id));
					}
				}
			}

			if (removed > 0) {
				InvalidateSnapshotCache_NoLock();
			}
		}

		if (deleteThumbnails && !string.IsNullOrWhiteSpace(root)) {
			foreach ((string? site, string? itemId) in thumbsToDelete) {
				DownloadThumbnailHelper.TryDeleteThumbnail(root, site, itemId);
			}
		}

		if (removed > 0) {
			RaiseIndexChanged();
		}

		return removed;
	}

	public async Task<int> PruneMissingFilesAsync(CancellationToken token = default) {
		IReadOnlyList<DownloadedFileRecord> snapshot = GetRecordsSnapshot();
		string? root = CurrentRootFolder;
		if (snapshot.Count == 0 || root.IsBlank()) {
			return 0;
		}

		List<string> missingIds = await Task.Run(() => {
			List<string> missing = [];
			foreach (DownloadedFileRecord record in snapshot) {
				token.ThrowIfCancellationRequested();
				if (record.RelativePath.IsBlank()) {
					missing.Add(record.Id);
					continue;
				}

				try {
					string fullPath = Path.GetFullPath(Path.Combine(root, record.RelativePath));
					if (!IsPathUnderRoot(root, fullPath) || !File.Exists(fullPath)) {
						missing.Add(record.Id);
					}
				} catch {
					missing.Add(record.Id);
				}
			}
			return missing;
		}, token).ConfigureAwait(false);

		return missingIds.Count > 0 ? RemoveRecords(missingIds, deleteThumbnails: true) : 0;
	}

	private static DownloadedFileRecord BuildMergedRecord_NoLock(
		ILiteCollection<DownloadedFileRecord> col,
		string key,
		string site,
		string itemId,
		string? md5,
		string fullPath,
		string relativePath,
		DateTime downloadedAt,
		long actualBytes,
		DownloadedPostSnapshot? metadata) {
		DownloadedFileRecord? existing = null;
		try {
			existing = col.FindById(key);
		} catch {
		}

		DownloadedFileRecord record = existing ?? new DownloadedFileRecord {
			Id = key,
			Site = site,
			ItemId = itemId,
		};

		record.Id = key;
		record.Site = site;
		record.ItemId = itemId;
		if (!string.IsNullOrWhiteSpace(md5)) {
			record.Md5 = md5;
		}
		record.FileName = Path.GetFileName(fullPath);
		record.RelativePath = relativePath;
		record.SubFolder = DownloadedFileRecord.ResolveSubFolder(relativePath);
		if (existing == null || downloadedAt != default) {
			record.DownloadedAt = downloadedAt == default ? DateTime.Now : downloadedAt;
		}
		record.Ext = DownloadedFileRecord.NormalizeExtension(fullPath);
		record.ApplySnapshot(metadata, actualBytes);
		return record;
	}

	private void InvalidateSnapshotCache_NoLock() {
		mutationVersion++;
		cachedRecordsSnapshot = null;
		cachedSnapshotVersion = -1;
	}

	private bool OpenRoot_NoLock(string? normalized, bool loadMemoryIndex) {
		memoryIndexGeneration++;
		InvalidateSnapshotCache_NoLock();
		CloseDatabase_NoLock();
		downloadedKeys.Clear();
		relativePaths.Clear();
		currentRootFolder = normalized;

		if (normalized.IsBlank()) {
			return true;
		}

		try {
			if (!Directory.Exists(normalized)) {
				Directory.CreateDirectory(normalized);
			}

			string indexDir = Path.Combine(normalized, IndexFolderName);
			Directory.CreateDirectory(indexDir);
			TryHideDirectory(indexDir);

			string dbPath = Path.Combine(indexDir, IndexFileName);
			database = new LiteDatabase(dbPath);
			collection = database.GetCollection<DownloadedFileRecord>(CollectionName);
			collection.EnsureIndex(x => x.Site);
			collection.EnsureIndex(x => x.ItemId);
			collection.EnsureIndex(x => x.Md5);
			collection.EnsureIndex(x => x.SubFolder);
			collection.EnsureIndex(x => x.DownloadedAt);

			if (loadMemoryIndex) {
				LoadMemoryIndex_NoLock();
			}

			return true;
		} catch (Exception ex) {
			Log.Error(ex, "Failed to open download index at {Root}", normalized);
			Debug.WriteLine($"Failed to open download index at '{normalized}': {ex}");
			CloseDatabase_NoLock();
			downloadedKeys.Clear();
			relativePaths.Clear();
			return true;
		}
	}

	private void LoadMemoryIndex_NoLock() {
		if (collection == null) {
			return;
		}

		foreach (DownloadedFileRecord record in collection.FindAll()) {
			if (record.Id.IsBlank() || record.Site.IsBlank() || record.ItemId.IsBlank()) {
				continue;
			}

			downloadedKeys.Add(record.Id);
			if (record.RelativePath.IsNotBlank()) {
				relativePaths[record.Id] = record.RelativePath;
			}
		}
	}

	private void QueueBackgroundMemoryIndexLoad() {
		int generation;
		lock (gate) {
			generation = memoryIndexGeneration;
			if (collection == null) {
				return;
			}
		}

		ThreadPool.QueueUserWorkItem(_ => {
			try {
				bool raise = false;
				lock (gate) {
					if (generation != memoryIndexGeneration || collection == null) {
						return;
					}

					LoadMemoryIndex_NoLock();
					raise = true;
				}

				if (!raise) {
					return;
				}

				Dispatcher? dispatcher = Application.Current?.Dispatcher;
				if (dispatcher != null) {
					_ = dispatcher.BeginInvoke(RaiseIndexChanged);
				} else {
					RaiseIndexChanged();
				}
			} catch (Exception ex) {
				Log.Warn(ex, "Failed to load download index keys");
				Debug.WriteLine($"Failed to load download index keys: {ex}");
			}
		});
	}

	private static void UpsertToRootFile(
		string normalizedRoot,
		string key,
		string site,
		string itemId,
		string? md5,
		string fullPath,
		string relativePath,
		long actualBytes,
		DownloadedPostSnapshot? metadata) {
		if (!Directory.Exists(normalizedRoot)) {
			Directory.CreateDirectory(normalizedRoot);
		}

		string indexDir = Path.Combine(normalizedRoot, IndexFolderName);
		Directory.CreateDirectory(indexDir);
		TryHideDirectory(indexDir);

		string dbPath = Path.Combine(indexDir, IndexFileName);
		using LiteDatabase db = new(dbPath);
		ILiteCollection<DownloadedFileRecord> col = db.GetCollection<DownloadedFileRecord>(CollectionName);
		col.EnsureIndex(x => x.Site);
		col.EnsureIndex(x => x.ItemId);
		col.EnsureIndex(x => x.Md5);
		col.EnsureIndex(x => x.SubFolder);
		col.EnsureIndex(x => x.DownloadedAt);
		DownloadedFileRecord record = BuildMergedRecord_NoLock(col, key, site, itemId, md5, fullPath, relativePath, DateTime.Now, actualBytes, metadata);
		col.Upsert(record);
	}

	private void CloseDatabase_NoLock() {
		try {
			database?.Dispose();
		} catch (Exception ex) {
			Debug.WriteLine($"Failed to dispose download index database: {ex.Message}");
		}

		database = null;
		collection = null;
	}

	private void RaiseIndexChanged() {
		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess()) {
			_ = dispatcher.BeginInvoke(() => IndexChangedSafe());
		} else {
			IndexChangedSafe();
		}
	}

	private void IndexChangedSafe() {
		EventHandler? handlers = IndexChanged;
		if (handlers == null) {
			return;
		}
		foreach (Delegate d in handlers.GetInvocationList()) {
			try {
				((EventHandler)d)(this, EventArgs.Empty);
			} catch (Exception ex) {
				Log.Warn(ex, "DownloadIndexService.IndexChanged subscriber failed");
			}
		}
	}

	private static void SplitCompositeKey(string compositeKey, out string? site, out string? itemId) {
		int sep = compositeKey.IndexOf('|');
		if (sep > 0 && sep < compositeKey.Length - 1) {
			site = compositeKey[..sep];
			itemId = compositeKey[(sep + 1)..];
		} else {
			site = null;
			itemId = null;
		}
	}

	private static string? NormalizeRoot(string? path) {
		if (path.IsBlank()) {
			return null;
		}

		try {
			return Path.GetFullPath(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
		} catch {
			return null;
		}
	}

	private static bool IsPathUnderRoot(string root, string fullPath) {
		string rootFull = Path.GetFullPath(root)
			.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
			+ Path.DirectorySeparatorChar;
		string pathFull = Path.GetFullPath(fullPath);
		return pathFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(
				pathFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
				rootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
				StringComparison.OrdinalIgnoreCase);
	}

	private static void TryHideDirectory(string directoryPath) {
		try {
			DirectoryInfo info = new(directoryPath);
			if (!info.Attributes.HasFlag(FileAttributes.Hidden)) {
				info.Attributes |= FileAttributes.Hidden;
			}
		} catch (Exception ex) {
			Debug.WriteLine($"Failed to hide download index folder: {ex.Message}");
		}
	}
}
