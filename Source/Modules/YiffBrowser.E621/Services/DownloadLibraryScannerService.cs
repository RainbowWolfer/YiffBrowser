using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Services;

internal sealed class LocalLibraryFolderFacet : BindableBase {
	/// <summary>Null = All folders, Empty string = Root files directly under DownloadRoot, Non-empty = relative subfolder.</summary>
	public string? FolderKey { get; init; }

	public string DisplayName { get; init; } = string.Empty;

	public int Count { get; init; }

	public long TotalBytes { get; init; }

	public bool IsAll => FolderKey == null;

	public bool IsRootFiles => FolderKey is { Length: 0 };

	public bool IsSubFolder => !string.IsNullOrEmpty(FolderKey);

	public bool IsSelected {
		get => GetProperty(() => IsSelected);
		set => SetProperty(() => IsSelected, value);
	}
}

internal readonly record struct LocalLibraryQueryResult(
	IReadOnlyList<DownloadedFileRecord> FilteredRecords,
	IReadOnlyList<LocalLibraryFolderFacet> FolderFacets,
	int TotalSiteRecords,
	long TotalSiteBytes,
	int MissingMetadataCount
);

internal readonly record struct LocalLibrarySyncProgress(
	string StatusText,
	int CompletedSteps,
	int TotalSteps,
	int NewlyIndexedFiles,
	int BackfilledPosts,
	int PrunedMissing
);

internal static partial class DownloadLibraryScannerService {
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(DownloadLibraryScannerService));

	[GeneratedRegex(@"^(?:(?<site>e621|e926|floofgens|blep(?:\.art)?)[\s_-]+)?(?<id>\d{2,10})(?:[\s_.-]|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
	private static partial Regex LeadingSiteAndIdRegex();

	[GeneratedRegex(@"(?:^|[\s_.-])(?<id>\d{4,10})(?:[\s_.-]|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
	private static partial Regex EmbeddedPostIdRegex();

	[GeneratedRegex(@"(?<md5>[0-9a-f]{32})", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
	private static partial Regex Md5HexRegex();

	public static LocalLibraryQueryResult QueryLibrary(
		IReadOnlyList<DownloadedFileRecord> allRecords,
		string? downloadRootFolder,
		ModuleType windowModule,
		bool showAllSites,
		string? selectedFolderKey,
		string? searchQuery,
		PageMediaFilter mediaFilter,
		LocalLibrarySortMode sortMode) {
		if (allRecords == null || allRecords.Count == 0 || string.IsNullOrWhiteSpace(downloadRootFolder)) {
			LocalLibraryFolderFacet emptyAll = new() {
				FolderKey = null,
				DisplayName = LocalizationService.Instance.GetString(LocKeys.E621_DownloadsLibrary_AllFolders),
				Count = 0,
				TotalBytes = 0,
				IsSelected = selectedFolderKey == null,
			};
			return new LocalLibraryQueryResult([], [emptyAll], 0, 0, 0);
		}

		string primaryHost = E621API.GetHost(windowModule);
		bool isE926SfwWindow = windowModule == ModuleType.E926;

		List<DownloadedFileRecord> siteScoped = new(allRecords.Count);
		Dictionary<string, (int Count, long Bytes)> subFolderCounts = new(StringComparer.OrdinalIgnoreCase);
		int rootCount = 0;
		long rootBytes = 0;
		long totalSiteBytes = 0;
		int missingMetadataCount = 0;

		foreach (DownloadedFileRecord rec in allRecords) {
			if (!showAllSites && !MatchesWindowSite(rec.Site, primaryHost, windowModule)) {
				continue;
			}

			// E926 strictly enforces SFW rating even across all sites or unscanned records.
			if (isE926SfwWindow && !IsConfirmedSafeRating(rec)) {
				continue;
			}

			siteScoped.Add(rec);
			totalSiteBytes += Math.Max(0, rec.FileSize);
			if (!rec.HasMetadataSnapshot && rec.PostId > 0) {
				missingMetadataCount++;
			}

			string folder = rec.SubFolder ?? string.Empty;
			if (folder.Length == 0) {
				rootCount++;
				rootBytes += Math.Max(0, rec.FileSize);
			} else if (subFolderCounts.TryGetValue(folder, out (int Count, long Bytes) acc)) {
				subFolderCounts[folder] = (acc.Count + 1, acc.Bytes + Math.Max(0, rec.FileSize));
			} else {
				subFolderCounts[folder] = (1, Math.Max(0, rec.FileSize));
			}
		}

		LocalizationService loc = LocalizationService.Instance;
		List<LocalLibraryFolderFacet> facets = [
			new LocalLibraryFolderFacet {
				FolderKey = null,
				DisplayName = loc.GetString(LocKeys.E621_DownloadsLibrary_AllFolders),
				Count = siteScoped.Count,
				TotalBytes = totalSiteBytes,
				IsSelected = selectedFolderKey == null,
			},
		];

		foreach (KeyValuePair<string, (int Count, long Bytes)> kv in subFolderCounts
			.OrderByDescending(static x => x.Value.Count)
			.ThenBy(static x => x.Key, StringComparer.OrdinalIgnoreCase)) {
			facets.Add(new LocalLibraryFolderFacet {
				FolderKey = kv.Key,
				DisplayName = kv.Key,
				Count = kv.Value.Count,
				TotalBytes = kv.Value.Bytes,
				IsSelected = selectedFolderKey != null && string.Equals(selectedFolderKey, kv.Key, StringComparison.OrdinalIgnoreCase),
			});
		}

		if (rootCount > 0 && subFolderCounts.Count > 0) {
			facets.Add(new LocalLibraryFolderFacet {
				FolderKey = string.Empty,
				DisplayName = loc.GetString(LocKeys.E621_DownloadsLibrary_RootFiles),
				Count = rootCount,
				TotalBytes = rootBytes,
				IsSelected = selectedFolderKey is { Length: 0 },
			});
		}

		// Reset invalid folder filter if that folder no longer exists.
		string? effectiveFolderKey = facets.Any(static f => f.IsSelected) ? selectedFolderKey : null;
		if (effectiveFolderKey == null && facets.Count > 0) {
			facets[0].IsSelected = true;
		}

		string query = searchQuery?.Trim() ?? string.Empty;
		bool hasQuery = query.Length > 0;
		string strippedIdQuery = query.StartsWith('#') ? query[1..].Trim() : query;

		List<DownloadedFileRecord> filtered = new(siteScoped.Count);
		foreach (DownloadedFileRecord rec in siteScoped) {
			if (effectiveFolderKey != null) {
				string folder = rec.SubFolder ?? string.Empty;
				if (!string.Equals(folder, effectiveFolderKey, StringComparison.OrdinalIgnoreCase)) {
					continue;
				}
			}

			if (mediaFilter != PageMediaFilter.All && !MatchesMediaFilter(rec.Ext, mediaFilter)) {
				continue;
			}

			if (hasQuery && !MatchesQuery(rec, downloadRootFolder, query, strippedIdQuery)) {
				continue;
			}

			filtered.Add(rec);
		}

		SortRecords(filtered, sortMode);

		return new LocalLibraryQueryResult(
			filtered,
			facets,
			siteScoped.Count,
			totalSiteBytes,
			missingMetadataCount);
	}

	public static (string SiteHost, string ItemId, int PostId, string? Md5) InferFileIdentity(string filePath, string defaultSiteHost) {
		string fileNameNoExt = Path.GetFileNameWithoutExtension(filePath) ?? string.Empty;
		string resolvedSite = string.IsNullOrWhiteSpace(defaultSiteHost) ? "e621.net" : defaultSiteHost;
		string? md5 = null;

		Match md5Match = Md5HexRegex().Match(fileNameNoExt);
		if (md5Match.Success) {
			md5 = md5Match.Groups["md5"].Value.ToLowerInvariant();
		}

		Match leading = LeadingSiteAndIdRegex().Match(fileNameNoExt);
		if (leading.Success && int.TryParse(leading.Groups["id"].Value, out int leadingId) && leadingId > 0) {
			string siteToken = leading.Groups["site"].Value;
			if (!string.IsNullOrWhiteSpace(siteToken)) {
				resolvedSite = NormalizeSiteToken(siteToken, resolvedSite);
			}
			return (resolvedSite, leadingId.ToString(), leadingId, md5);
		}

		// Strip 32-char hex MD5 before looking for embedded numeric post IDs so hex segments full of digits aren't misread as post IDs.
		string withoutMd5 = md5 != null ? fileNameNoExt.Replace(md5, " ", StringComparison.OrdinalIgnoreCase) : fileNameNoExt;
		Match embedded = EmbeddedPostIdRegex().Match(withoutMd5);
		if (embedded.Success && int.TryParse(embedded.Groups["id"].Value, out int embeddedId) && embeddedId > 0) {
			if (fileNameNoExt.Contains("floofgens", StringComparison.OrdinalIgnoreCase)) {
				resolvedSite = "floofgens.net";
			} else if (fileNameNoExt.Contains("blep", StringComparison.OrdinalIgnoreCase)) {
				resolvedSite = "blep.art";
			} else if (fileNameNoExt.Contains("e926", StringComparison.OrdinalIgnoreCase)) {
				resolvedSite = "e926.net";
			} else if (fileNameNoExt.Contains("e621", StringComparison.OrdinalIgnoreCase)) {
				resolvedSite = "e621.net";
			}
			return (resolvedSite, embeddedId.ToString(), embeddedId, md5);
		}

		if (!string.IsNullOrWhiteSpace(md5)) {
			return (resolvedSite, $"md5:{md5}", 0, md5);
		}

		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(fileNameNoExt.ToLowerInvariant()));
		string shortHash = Convert.ToHexString(hash)[..12].ToLowerInvariant();
		return (resolvedSite, $"file:{shortHash}", 0, null);
	}

	public static async Task<LocalLibrarySyncProgress> ScanAndSyncAsync(
		IDownloadIndexService indexService,
		ModuleType defaultModule,
		IProgress<LocalLibrarySyncProgress>? progress = null,
		CancellationToken token = default) {
		ArgumentNullException.ThrowIfNull(indexService);

		LocalizationService loc = LocalizationService.Instance;
		string? root = indexService.CurrentRootFolder;
		if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) {
			return new LocalLibrarySyncProgress(string.Empty, 0, 0, 0, 0, 0);
		}

		string defaultHost = E621API.GetHost(defaultModule);

		// Step 1: Prune missing files first so moved/deleted records don't block re-indexing.
		progress?.Report(new LocalLibrarySyncProgress(
			loc.GetString(LocKeys.E621_DownloadsLibrary_SyncStepScanning),
			0,
			1,
			0,
			0,
			0));

		int pruned = await indexService.PruneMissingFilesAsync(token).ConfigureAwait(false);
		token.ThrowIfCancellationRequested();

		// Step 2: Enumerate disk for unindexed media files and parse .txt sidecars offline.
		IReadOnlyList<DownloadedFileRecord> existingRecords = indexService.GetRecordsSnapshot();
		HashSet<string> indexedRelPaths = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string> indexedCompositeIds = new(StringComparer.OrdinalIgnoreCase);
		foreach (DownloadedFileRecord r in existingRecords) {
			if (!string.IsNullOrWhiteSpace(r.RelativePath)) {
				indexedRelPaths.Add(NormalizeRelPath(r.RelativePath));
			}
			indexedCompositeIds.Add(r.Id);
		}

		List<ScannedDownloadFileEntry> newEntries = await Task.Run(() => {
			List<ScannedDownloadFileEntry> discovered = [];
			EnumerationOptions enumOpts = new() {
				IgnoreInaccessible = true,
				RecurseSubdirectories = true,
				AttributesToSkip = FileAttributes.System,
			};

			foreach (string filePath in Directory.EnumerateFiles(root, "*.*", enumOpts)) {
				token.ThrowIfCancellationRequested();
				string relative = Path.GetRelativePath(root, filePath);
				if (IsInsideInternalIndexFolder(relative)) {
					continue;
				}
				if (!DownloadThumbnailHelper.IsSupportedMediaFile(filePath)) {
					continue;
				}

				string normRel = NormalizeRelPath(relative);
				if (indexedRelPaths.Contains(normRel)) {
					continue;
				}

				(string siteHost, string itemId, int postId, string? md5) = InferFileIdentity(filePath, defaultHost);
				string compositeKey = DownloadedFileRecord.MakeId(siteHost, itemId);
				if (!indexedCompositeIds.Add(compositeKey)) {
					// Duplicate copy of same post ID in another subfolder: make itemId unique per relative path hash.
					byte[] relHash = SHA256.HashData(Encoding.UTF8.GetBytes(normRel.ToLowerInvariant()));
					itemId = postId > 0
						? $"{postId}_{Convert.ToHexString(relHash)[..6].ToLowerInvariant()}"
						: $"file:{Convert.ToHexString(relHash)[..12].ToLowerInvariant()}";
				}

				FileInfo fi = new(filePath);
				DateTime downloadedAt = fi.Exists ? fi.LastWriteTime : DateTime.Now;
				long fileSize = fi.Exists ? fi.Length : 0;

				DownloadedPostSnapshot? sidecarSnapshot = null;
				string sidecarPath = Path.ChangeExtension(filePath, ".txt");
				if (System.IO.File.Exists(sidecarPath)) {
					try {
						string sidecarText = System.IO.File.ReadAllText(sidecarPath);
						sidecarSnapshot = DownloadedPostSnapshotMapper.TryParseSidecarText(
							sidecarText,
							postId,
							Path.GetExtension(filePath),
							fileSize);
					} catch {
					}
				}

				discovered.Add(new ScannedDownloadFileEntry(
					siteHost,
					itemId,
					md5,
					filePath,
					downloadedAt,
					sidecarSnapshot));
			}

			return discovered;
		}, token).ConfigureAwait(false);

		int newlyIndexed = 0;
		const int upsertChunkSize = 200;
		for (int i = 0; i < newEntries.Count; i += upsertChunkSize) {
			token.ThrowIfCancellationRequested();
			ScannedDownloadFileEntry[] slice = newEntries.Skip(i).Take(upsertChunkSize).ToArray();
			newlyIndexed += indexService.UpsertScannedFilesBatch(slice);
		}

		// Step 3: Low-priority 75-in-1 online metadata backfill for records lacking snapshots (including deleted posts via status:any).
		IReadOnlyList<DownloadedFileRecord> refreshedSnapshot = indexService.GetRecordsSnapshot();
		List<DownloadedFileRecord> needsMetadata = refreshedSnapshot
			.Where(static r => !r.HasMetadataSnapshot && r.PostId > 0)
			.ToList();

		List<DownloadedFileRecord> needsThumb = refreshedSnapshot
			.Where(r => DownloadThumbnailHelper.TryGetExistingThumbnailPath(root, r.Site, r.ItemId) == null)
			.ToList();

		Dictionary<ModuleType, List<DownloadedFileRecord>> byApiModule = [];
		foreach (DownloadedFileRecord rec in needsMetadata) {
			ModuleType targetMod = ResolveModuleForSiteHost(rec.Site, defaultModule);
			if (!byApiModule.TryGetValue(targetMod, out List<DownloadedFileRecord>? list)) {
				list = [];
				byApiModule[targetMod] = list;
			}
			list.Add(rec);
		}

		const int apiBatchSize = 75;
		int totalApiBatches = byApiModule.Values.Sum(static l => (int)Math.Ceiling(l.Count / (double)apiBatchSize));
		int thumbSteps = needsThumb.Count > 0 ? Math.Max(1, (int)Math.Ceiling(needsThumb.Count / 20.0)) : 0;
		int totalSteps = Math.Max(1, totalApiBatches + thumbSteps);
		int completedSteps = 0;
		int backfilledPosts = 0;

		foreach ((ModuleType apiMod, List<DownloadedFileRecord> moduleRecords) in byApiModule) {
			// For E926 records, fetch metadata via E621 module so non-safe legacy files still receive accurate rating tags (preventing mislabeling as Safe).
			E621API api = E621API.GetAPI(apiMod == ModuleType.E926 ? ModuleType.E621 : apiMod);

			for (int i = 0; i < moduleRecords.Count; i += apiBatchSize) {
				token.ThrowIfCancellationRequested();
				DownloadedFileRecord[] batchRecords = moduleRecords.Skip(i).Take(apiBatchSize).ToArray();
				int[] batchIds = batchRecords.Select(static r => r.PostId).Where(static id => id > 0).Distinct().ToArray();

				progress?.Report(new LocalLibrarySyncProgress(
					loc.Format(LocKeys.E621_DownloadsLibrary_SyncStepBackfillingFormat, Math.Min(i + batchRecords.Length, moduleRecords.Count), moduleRecords.Count),
					completedSteps,
					totalSteps,
					newlyIndexed,
					backfilledPosts,
					pruned));

				if (batchIds.Length > 0) {
					try {
						// Intentionally runs WITHOUT NetCode.UseHighPriority so user foreground browsing preempts immediately.
						E621Post[] fetched = await api.GetPostsByIdsAsync(batchIds, token, includeAnyStatus: true).ConfigureAwait(false);
						Dictionary<int, E621Post> fetchedById = [];
						foreach (E621Post p in fetched) {
							if (p.ID > 0) {
								fetchedById[p.ID] = p;
							}
						}

						List<DownloadMetadataUpdateEntry> updates = [];
						foreach (DownloadedFileRecord targetRec in batchRecords) {
							if (fetchedById.TryGetValue(targetRec.PostId, out E621Post? matchedPost)) {
								DownloadedPostSnapshot snap = DownloadedPostSnapshotMapper.ToSnapshot(matchedPost);
								updates.Add(new DownloadMetadataUpdateEntry(
									targetRec.Site,
									targetRec.ItemId,
									snap,
									matchedPost.File?.Md5));
							}
						}

						if (updates.Count > 0) {
							backfilledPosts += indexService.UpdateMetadataBatch(updates);
						}
					} catch (OperationCanceledException) {
						throw;
					} catch (Exception ex) {
						Log.Warn(ex, "Metadata backfill batch failed for {Module}", apiMod);
					}
				}

				completedSteps++;
				progress?.Report(new LocalLibrarySyncProgress(
					loc.Format(LocKeys.E621_DownloadsLibrary_SyncStepBackfillingFormat, Math.Min(i + batchRecords.Length, moduleRecords.Count), moduleRecords.Count),
					completedSteps,
					totalSteps,
					newlyIndexed,
					backfilledPosts,
					pruned));
			}
		}

		// Step 4: Background offline thumbnail generation (re-read snapshot so newly backfilled RemotePreviewUrl is available for videos).
		if (needsThumb.Count > 0) {
			IReadOnlyList<DownloadedFileRecord> finalRecords = indexService.GetRecordsSnapshot();
			List<DownloadedFileRecord> stillMissingThumbs = finalRecords
				.Where(r => DownloadThumbnailHelper.TryGetExistingThumbnailPath(root, r.Site, r.ItemId) == null)
				.ToList();

			int doneThumbs = 0;
			using SemaphoreSlim thumbGate = new(2, 2);
			List<Task> thumbTasks = [];
			foreach (DownloadedFileRecord rec in stillMissingThumbs) {
				token.ThrowIfCancellationRequested();
				await thumbGate.WaitAsync(token).ConfigureAwait(false);
				thumbTasks.Add(Task.Run(async () => {
					try {
						string? localFile = indexService.TryResolveAbsolutePath(rec);
						_ = await DownloadThumbnailHelper.EnsureThumbnailAsync(
							root,
							rec.Site,
							rec.ItemId,
							localFile,
							rec.RemotePreviewUrl,
							token).ConfigureAwait(false);
					} catch {
					} finally {
						int currentDone = Interlocked.Increment(ref doneThumbs);
						if (currentDone % 20 == 0 || currentDone == stillMissingThumbs.Count) {
							int step = Math.Min(totalSteps, totalApiBatches + (int)Math.Ceiling(currentDone / 20.0));
							progress?.Report(new LocalLibrarySyncProgress(
								loc.Format(LocKeys.E621_DownloadsLibrary_SyncStepThumbsFormat, currentDone, stillMissingThumbs.Count),
								step,
								totalSteps,
								newlyIndexed,
								backfilledPosts,
								pruned));
						}
						thumbGate.Release();
					}
				}, token));
			}

			await Task.WhenAll(thumbTasks).ConfigureAwait(false);
		}

		LocalLibrarySyncProgress doneSummary = new(
			loc.Format(LocKeys.E621_DownloadsLibrary_SyncCompletedToastFormat, newlyIndexed, backfilledPosts, pruned),
			totalSteps,
			totalSteps,
			newlyIndexed,
			backfilledPosts,
			pruned);
		progress?.Report(doneSummary);
		return doneSummary;
	}

	private static bool MatchesWindowSite(string recordSite, string primaryHost, ModuleType windowModule) {
		if (string.Equals(recordSite, primaryHost, StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		// E926 shares e621's post database (filtered to Safe rating below).
		if (windowModule == ModuleType.E926 && string.Equals(recordSite, "e621.net", StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		if (windowModule == ModuleType.E621 && string.Equals(recordSite, "e926.net", StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		return false;
	}

	private static bool IsConfirmedSafeRating(DownloadedFileRecord record) {
		if (string.Equals(record.Site, "e926.net", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(record.Rating)) {
			return true;
		}
		return !string.IsNullOrWhiteSpace(record.Rating)
			&& char.ToLowerInvariant(record.Rating.Trim()[0]) == 's';
	}

	private static bool MatchesMediaFilter(string? ext, PageMediaFilter filter) {
		string normalized = DownloadedFileRecord.NormalizeExtension(ext);
		bool isVideo = normalized is "webm" or "mp4" or "mkv" or "mov" or "avi" or "m4v";
		bool isGif = normalized == "gif";
		return filter switch {
			PageMediaFilter.StaticImages => !isVideo && !isGif,
			PageMediaFilter.Animated => isVideo || isGif,
			PageMediaFilter.VideosOnly => isVideo,
			PageMediaFilter.GifsOnly => isGif,
			_ => true,
		};
	}

	private static bool MatchesQuery(DownloadedFileRecord rec, string downloadRootFolder, string query, string strippedIdQuery) {
		if (strippedIdQuery.Length > 0 && string.Equals(rec.ItemId, strippedIdQuery, StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		if (rec.FileName.Contains(query, StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		if (!string.IsNullOrWhiteSpace(rec.SubFolder) && rec.SubFolder.Contains(query, StringComparison.OrdinalIgnoreCase)) {
			return true;
		}

		E621Post syntheticPost = DownloadedPostSnapshotMapper.ToLocalE621Post(rec, downloadRootFolder);
		HashSet<string> tagSet = BuildTagSet(rec, syntheticPost);
		return TagMatcher.MatchesExpression(tagSet, query, syntheticPost, syntheticPost.Rating);
	}

	private static HashSet<string> BuildTagSet(DownloadedFileRecord rec, E621Post post) {
		HashSet<string> set = new(StringComparer.OrdinalIgnoreCase);
		Tags? t = post.Tags;
		if (t != null) {
			AddAll(set, t.Artist);
			AddAll(set, t.Director);
			AddAll(set, t.Contributor);
			AddAll(set, t.Copyright);
			AddAll(set, t.Franchise);
			AddAll(set, t.Character);
			AddAll(set, t.Species);
			AddAll(set, t.Lore);
			AddAll(set, t.General);
			AddAll(set, t.Meta);
		}
		if (!string.IsNullOrWhiteSpace(rec.SubFolder)) {
			set.Add(rec.SubFolder);
		}
		return set;
	}

	private static void AddAll(HashSet<string> target, List<string>? source) {
		if (source == null) {
			return;
		}
		foreach (string s in source) {
			if (!string.IsNullOrWhiteSpace(s)) {
				target.Add(s);
			}
		}
	}

	private static void SortRecords(List<DownloadedFileRecord> list, LocalLibrarySortMode sortMode) {
		switch (sortMode) {
			case LocalLibrarySortMode.DownloadedOldest:
				list.Sort(static (a, b) => {
					int c = a.DownloadedAt.CompareTo(b.DownloadedAt);
					return c != 0 ? c : a.PostId.CompareTo(b.PostId);
				});
				break;
			case LocalLibrarySortMode.PostIdDescending:
				list.Sort(static (a, b) => {
					int c = b.PostId.CompareTo(a.PostId);
					return c != 0 ? c : b.DownloadedAt.CompareTo(a.DownloadedAt);
				});
				break;
			case LocalLibrarySortMode.FileSizeDescending:
				list.Sort(static (a, b) => {
					int c = b.FileSize.CompareTo(a.FileSize);
					return c != 0 ? c : b.DownloadedAt.CompareTo(a.DownloadedAt);
				});
				break;
			case LocalLibrarySortMode.ScoreDescending:
				list.Sort(static (a, b) => {
					int c = b.Score.CompareTo(a.Score);
					return c != 0 ? c : b.PostId.CompareTo(a.PostId);
				});
				break;
			case LocalLibrarySortMode.DownloadedNewest:
			default:
				list.Sort(static (a, b) => {
					int c = b.DownloadedAt.CompareTo(a.DownloadedAt);
					return c != 0 ? c : b.PostId.CompareTo(a.PostId);
				});
				break;
		}
	}

	private static string NormalizeRelPath(string rel) =>
		rel.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);

	private static bool IsInsideInternalIndexFolder(string relativePath) {
		string norm = NormalizeRelPath(relativePath);
		return norm.StartsWith(".yiffbrowser" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(norm, ".yiffbrowser", StringComparison.OrdinalIgnoreCase);
	}

	private static string NormalizeSiteToken(string token, string fallback) => token.ToLowerInvariant() switch {
		"e621" => "e621.net",
		"e926" => "e926.net",
		"floofgens" => "floofgens.net",
		"blep" or "blep.art" => "blep.art",
		_ => fallback,
	};

	private static ModuleType ResolveModuleForSiteHost(string? host, ModuleType fallback) {
		if (string.IsNullOrWhiteSpace(host)) {
			return fallback;
		}
		if (host.Contains("floofgens", StringComparison.OrdinalIgnoreCase)) {
			return ModuleType.Floofgens;
		}
		if (host.Contains("blep", StringComparison.OrdinalIgnoreCase)) {
			return ModuleType.BlepArt;
		}
		if (host.Contains("e926", StringComparison.OrdinalIgnoreCase)) {
			return ModuleType.E926;
		}
		if (host.Contains("e621", StringComparison.OrdinalIgnoreCase)) {
			return ModuleType.E621;
		}
		return fallback;
	}
}
