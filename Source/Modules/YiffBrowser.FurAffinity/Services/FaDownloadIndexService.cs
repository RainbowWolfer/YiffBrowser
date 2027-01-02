using LiteDB;
using RW.Base.WPF.DependencyInjections;
using System.IO;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.FurAffinity.Models;

namespace YiffBrowser.FurAffinity.Services;

public interface IFaDownloadIndexService : IDisposable {
	event EventHandler? IndexChanged;

	string CurrentRootFolder { get; }
	string CurrentIndexFilePath { get; }
	int IndexedCount { get; }

	void EnsureRoot(string? rootFolder);
	bool IsDownloaded(string? submissionId);
	string? TryResolveExistingFilePath(string? submissionId);
	IReadOnlyList<string> GetAllSubmissionIds();
	void Upsert(FaDownloadRecord record);
	Task<int> ScanExistingDirectoryAsync(string? rootFolder = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// Standalone LiteDB deduplication index stored at <c>{FA DownloadFolder}\.yiffbrowser-fa\index.db</c>.
/// Completely isolated from E621's <c>.yiffbrowser\index.db</c> so migrating the folder moves its index.
/// </summary>
internal sealed class FaDownloadIndexService : IFaDownloadIndexService, ISingletonDependency {
	public const string IndexFolderName = ".yiffbrowser-fa";
	public const string IndexFileName = "index.db";
	private const string CollectionName = "fa_downloads";

	private readonly IFaSettingsService settingsService;
	private readonly object gate = new();
	private readonly HashSet<string> downloadedIds = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, string> relativePathsById = new(StringComparer.OrdinalIgnoreCase);

	private LiteDatabase? database;
	private ILiteCollection<FaDownloadRecord>? collection;
	private string currentRootFolder = string.Empty;

	public event EventHandler? IndexChanged;

	public string CurrentRootFolder {
		get {
			lock (gate) {
				return currentRootFolder;
			}
		}
	}

	public string CurrentIndexFilePath {
		get {
			lock (gate) {
				return string.IsNullOrEmpty(currentRootFolder)
					? string.Empty
					: Path.Combine(currentRootFolder, IndexFolderName, IndexFileName);
			}
		}
	}

	public int IndexedCount {
		get {
			lock (gate) {
				return downloadedIds.Count;
			}
		}
	}

	public FaDownloadIndexService(IFaSettingsService settingsService) {
		this.settingsService = settingsService;
		settingsService.SettingsChanged += OnSettingsChanged;
		EnsureRoot(settingsService.GetEffectiveDownloadFolder());
	}

	private void OnSettingsChanged(object? sender, EventArgs e) =>
		EnsureRoot(settingsService.GetEffectiveDownloadFolder());

	public void EnsureRoot(string? rootFolder) {
		string target = string.IsNullOrWhiteSpace(rootFolder)
			? settingsService.GetEffectiveDownloadFolder()
			: Path.GetFullPath(rootFolder.Trim());

		bool changed;
		lock (gate) {
			if (string.Equals(currentRootFolder, target, StringComparison.OrdinalIgnoreCase) && database != null) {
				return;
			}
			changed = OpenRoot_NoLock(target);
		}

		if (changed) {
			IndexChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	public bool IsDownloaded(string? submissionId) {
		if (string.IsNullOrWhiteSpace(submissionId)) {
			return false;
		}
		lock (gate) {
			return downloadedIds.Contains(submissionId.Trim());
		}
	}

	public string? TryResolveExistingFilePath(string? submissionId) {
		if (string.IsNullOrWhiteSpace(submissionId)) {
			return null;
		}

		string key = submissionId.Trim();
		string? root;
		string? rel;
		lock (gate) {
			root = currentRootFolder;
			if (!relativePathsById.TryGetValue(key, out rel)) {
				return null;
			}
		}

		if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(rel)) {
			return null;
		}

		try {
			string fullPath = FaPathBuilder.BuildFullPath(root, rel);
			return File.Exists(fullPath) ? fullPath : null;
		} catch {
			return null;
		}
	}

	public IReadOnlyList<string> GetAllSubmissionIds() {
		lock (gate) {
			return [.. downloadedIds];
		}
	}

	public void Upsert(FaDownloadRecord record) {
		if (string.IsNullOrWhiteSpace(record.SubmissionId)) {
			return;
		}

		EnsureRoot(settingsService.GetEffectiveDownloadFolder());
		bool changed = false;

		lock (gate) {
			if (collection == null) {
				return;
			}

			try {
				record.SubmissionId = record.SubmissionId.Trim();
				collection.Upsert(record);
				downloadedIds.Add(record.SubmissionId);
				if (!string.IsNullOrWhiteSpace(record.RelativePath)) {
					relativePathsById[record.SubmissionId] = record.RelativePath;
				}
				changed = true;
			} catch (Exception ex) {
				AppLogService.Instance?.For(nameof(FaDownloadIndexService)).Warn(ex, "Failed to upsert FA record {Id}", record.SubmissionId);
			}
		}

		if (changed) {
			IndexChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	public async Task<int> ScanExistingDirectoryAsync(string? rootFolder = null, CancellationToken cancellationToken = default) {
		string target = string.IsNullOrWhiteSpace(rootFolder)
			? settingsService.GetEffectiveDownloadFolder()
			: Path.GetFullPath(rootFolder.Trim());

		EnsureRoot(target);
		if (!Directory.Exists(target)) {
			return 0;
		}

		List<FaDownloadRecord> discovered = await Task.Run(() => {
			List<FaDownloadRecord> results = [];
			string indexPrefix = Path.Combine(target, IndexFolderName);
			EnumerationOptions options = new() {
				RecurseSubdirectories = true,
				IgnoreInaccessible = true,
			};

			foreach (string filePath in Directory.EnumerateFiles(target, "*", options)) {
				cancellationToken.ThrowIfCancellationRequested();

				if (filePath.StartsWith(indexPrefix, StringComparison.OrdinalIgnoreCase)) {
					continue;
				}
				if (filePath.EndsWith(".part", StringComparison.OrdinalIgnoreCase)
					|| filePath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) {
					continue;
				}

				string fileName = Path.GetFileName(filePath);
				string? submissionId = FaPathBuilder.TryExtractSubmissionIdFromFileName(fileName);
				if (string.IsNullOrWhiteSpace(submissionId)) {
					continue;
				}

				string relative = Path.GetRelativePath(target, filePath);
				string[] segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
				string artist = segments.Length >= 2 ? segments[0] : string.Empty;
				string section = segments.Length >= 3 ? segments[1] : FaPathBuilder.DefaultGalleryFolder;

				long size = 0;
				DateTime modifiedUtc = DateTime.UtcNow;
				try {
					FileInfo info = new(filePath);
					size = info.Length;
					modifiedUtc = info.LastWriteTimeUtc;
				} catch {
				}

				results.Add(new FaDownloadRecord {
					SubmissionId = submissionId,
					Artist = artist,
					Section = section,
					FileName = fileName,
					RelativePath = relative,
					FileSize = size,
					DownloadedAtUtc = modifiedUtc,
				});
			}

			return results;
		}, cancellationToken).ConfigureAwait(false);

		if (discovered.Count == 0) {
			return 0;
		}

		int addedCount = 0;
		lock (gate) {
			if (database == null || collection == null) {
				return 0;
			}

			bool began = false;
			try {
				began = database.BeginTrans();
				foreach (FaDownloadRecord item in discovered) {
					if (collection.Exists(x => x.SubmissionId == item.SubmissionId)) {
						continue;
					}
					collection.Upsert(item);
					downloadedIds.Add(item.SubmissionId);
					relativePathsById[item.SubmissionId] = item.RelativePath;
					addedCount++;
				}
				if (began) {
					database.Commit();
				}
			} catch (Exception ex) {
				if (began) {
					try {
						database.Rollback();
					} catch {
					}
				}
				AppLogService.Instance?.For(nameof(FaDownloadIndexService)).Warn(ex, "Failed to batch scan FA download directory");
			}
		}

		if (addedCount > 0) {
			IndexChanged?.Invoke(this, EventArgs.Empty);
		}

		return addedCount;
	}

	private bool OpenRoot_NoLock(string target) {
		CloseDatabase_NoLock();
		downloadedIds.Clear();
		relativePathsById.Clear();
		currentRootFolder = target;

		try {
			Directory.CreateDirectory(target);
			string indexDir = Path.Combine(target, IndexFolderName);
			DirectoryInfo dirInfo = Directory.CreateDirectory(indexDir);
			TryHideDirectory(dirInfo);

			string dbPath = Path.Combine(indexDir, IndexFileName);
			database = new LiteDatabase(dbPath);
			collection = database.GetCollection<FaDownloadRecord>(CollectionName);
			collection.EnsureIndex(x => x.Artist);
			collection.EnsureIndex(x => x.Section);
			collection.EnsureIndex(x => x.MediaUrl);

			foreach (FaDownloadRecord record in collection.FindAll()) {
				if (string.IsNullOrWhiteSpace(record.SubmissionId)) {
					continue;
				}
				downloadedIds.Add(record.SubmissionId);
				if (!string.IsNullOrWhiteSpace(record.RelativePath)) {
					relativePathsById[record.SubmissionId] = record.RelativePath;
				}
			}
			return true;
		} catch (Exception ex) {
			AppLogService.Instance?.For(nameof(FaDownloadIndexService)).Error(ex, "Failed to open FA LiteDB index at {Root}", target);
			CloseDatabase_NoLock();
			return true;
		}
	}

	private static void TryHideDirectory(DirectoryInfo dirInfo) {
		try {
			if (!dirInfo.Attributes.HasFlag(FileAttributes.Hidden)) {
				dirInfo.Attributes |= FileAttributes.Hidden;
			}
		} catch {
		}
	}

	private void CloseDatabase_NoLock() {
		try {
			database?.Dispose();
		} catch {
		}
		database = null;
		collection = null;
	}

	public void Dispose() {
		settingsService.SettingsChanged -= OnSettingsChanged;
		lock (gate) {
			CloseDatabase_NoLock();
		}
	}
}
