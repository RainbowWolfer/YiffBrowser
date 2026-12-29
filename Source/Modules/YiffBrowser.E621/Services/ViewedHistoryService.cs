using RW.Base.WPF.Extensions;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

internal sealed class ViewedHistoryService {
	public const int DefaultMaxEntries = 1000;

	private static readonly HashSet<string> IgnoredArtistMetaTags = new(StringComparer.OrdinalIgnoreCase) {
		"conditional_dnp",
		"avoid_posting",
		"sound_warning",
		"epilepsy_warning",
		"third-party_edit",
		"anonymous_artist",
		"unknown_artist",
	};

	private static readonly ConcurrentDictionary<ModuleType, ViewedHistoryService> Services = new();

	public static ViewedHistoryService Get(ModuleType moduleType) =>
		Services.GetOrAdd(moduleType, static type => new ViewedHistoryService(type));

	public static ViewedHistoryService? TryGet(ModuleType moduleType) =>
		IoC.Container == null
			? (Services.TryGetValue(moduleType, out ViewedHistoryService? existing) ? existing : null)
			: Get(moduleType);

	public static void FlushAllPendingSaves() {
		foreach (ViewedHistoryService service in Services.Values) {
			service.FlushPendingSave();
		}
	}

	private readonly IAppProfileService profileService;
	private readonly DebouncedAction saveDebounce;
	private readonly int maxEntries;
	private readonly object syncLock = new();
	private readonly Dictionary<int, ViewedPostEntryState> entriesById = [];
	private readonly List<ViewedPostEntryState> orderedEntries = [];
	private bool loaded;

	private ViewedHistoryService(ModuleType moduleType)
		: this(moduleType, IoC.GetService<IAppProfileService>(), DefaultMaxEntries) {
	}

	internal ViewedHistoryService(ModuleType moduleType, IAppProfileService profileService, int maxEntries = DefaultMaxEntries) {
		ModuleType = moduleType;
		this.profileService = profileService ?? throw new ArgumentNullException(nameof(profileService));
		this.maxEntries = Math.Max(10, maxEntries);
		saveDebounce = new DebouncedAction(TimeSpan.FromMilliseconds(350), PersistNow);
	}

	public ModuleType ModuleType { get; }

	public event EventHandler? Changed;

	public int Count {
		get {
			EnsureLoaded();
			lock (syncLock) {
				return orderedEntries.Count;
			}
		}
	}

	public bool IsViewed(int postId) {
		if (postId <= 0) {
			return false;
		}
		EnsureLoaded();
		lock (syncLock) {
			return entriesById.ContainsKey(postId);
		}
	}

	public IReadOnlyList<ViewedPostEntryState> GetEntries() {
		EnsureLoaded();
		lock (syncLock) {
			return orderedEntries
				.Select(CloneEntry)
				.ToList();
		}
	}

	public void Record(E621Post? post) {
		if (post == null || post.ID <= 0) {
			return;
		}

		string? previewUrl = !string.IsNullOrWhiteSpace(post.Preview?.URL)
			? post.Preview.URL.Trim()
			: (!string.IsNullOrWhiteSpace(post.Sample?.URL) ? post.Sample.URL.Trim() : null);
		string? artists = ExtractArtistsText(post.Tags);
		string? ext = NormalizeExt(post.File?.Ext);
		int rating = (int)post.Rating;

		RecordCore(post.ID, previewUrl, artists, ext, rating, DateTime.Now);
	}

	internal void RecordCore(
		int postId,
		string? previewUrl,
		string? artists,
		string? fileExt,
		int rating,
		DateTime viewedAt
	) {
		if (postId <= 0) {
			return;
		}

		EnsureLoaded();
		lock (syncLock) {
			if (entriesById.TryGetValue(postId, out ViewedPostEntryState? existing)) {
				if (!string.IsNullOrWhiteSpace(previewUrl)) {
					existing.PreviewUrl = previewUrl;
				}
				if (!string.IsNullOrWhiteSpace(artists)) {
					existing.Artists = artists;
				}
				if (!string.IsNullOrWhiteSpace(fileExt)) {
					existing.FileExt = fileExt;
				}
				existing.Rating = rating;
				existing.ViewedAt = viewedAt;
				existing.ViewCount = Math.Max(1, existing.ViewCount) + 1;

				int currentIdx = orderedEntries.IndexOf(existing);
				if (currentIdx > 0) {
					orderedEntries.RemoveAt(currentIdx);
					orderedEntries.Insert(0, existing);
				}
			} else {
				ViewedPostEntryState created = new() {
					PostId = postId,
					PreviewUrl = previewUrl,
					Artists = artists,
					FileExt = fileExt,
					Rating = rating,
					ViewedAt = viewedAt,
					ViewCount = 1,
				};
				entriesById[postId] = created;
				orderedEntries.Insert(0, created);
				TrimOverflowLocked();
			}
		}

		ScheduleSaveAndNotify();
	}

	public bool Remove(int postId) {
		if (postId <= 0) {
			return false;
		}

		EnsureLoaded();
		bool removed;
		lock (syncLock) {
			removed = entriesById.Remove(postId);
			if (removed) {
				orderedEntries.RemoveAll(e => e.PostId == postId);
			}
		}

		if (removed) {
			ScheduleSaveAndNotify();
		}
		return removed;
	}

	public int Clear() {
		EnsureLoaded();
		int cleared;
		lock (syncLock) {
			cleared = orderedEntries.Count;
			if (cleared == 0) {
				return 0;
			}
			orderedEntries.Clear();
			entriesById.Clear();
		}

		ScheduleSaveAndNotify();
		return cleared;
	}

	public void FlushPendingSave() => saveDebounce.Flush();

	internal void EnsureLoaded() {
		if (loaded) {
			return;
		}

		lock (syncLock) {
			if (loaded) {
				return;
			}

			entriesById.Clear();
			orderedEntries.Clear();
			string moduleName = ModuleType.ToString();
			ModuleViewedPostsState? stored = profileService.Model.ModuleViewedPosts?
				.FirstOrDefault(m => string.Equals(m.Module, moduleName, StringComparison.OrdinalIgnoreCase));

			if (stored?.Posts != null) {
				foreach (ViewedPostEntryState entry in stored.Posts.OrderByDescending(e => e.ViewedAt)) {
					if (entry == null || entry.PostId <= 0 || entriesById.ContainsKey(entry.PostId)) {
						continue;
					}
					ViewedPostEntryState copy = CloneEntry(entry);
					entriesById[copy.PostId] = copy;
					orderedEntries.Add(copy);
					if (orderedEntries.Count >= maxEntries) {
						break;
					}
				}
			}

			loaded = true;
		}
	}

	private void TrimOverflowLocked() {
		while (orderedEntries.Count > maxEntries) {
			int lastIndex = orderedEntries.Count - 1;
			ViewedPostEntryState evicted = orderedEntries[lastIndex];
			orderedEntries.RemoveAt(lastIndex);
			entriesById.Remove(evicted.PostId);
		}
	}

	private void ScheduleSaveAndNotify() {
		saveDebounce.Schedule();
		RaiseChanged();
	}

	private void SnapshotToProfileModel() {
		List<ViewedPostEntryState> snapshot;
		lock (syncLock) {
			if (!loaded) {
				return;
			}
			snapshot = orderedEntries.Select(CloneEntry).ToList();
		}

		string moduleName = ModuleType.ToString();
		List<ModuleViewedPostsState> all = profileService.Model.ModuleViewedPosts ??= [];
		ModuleViewedPostsState? existing = all.FirstOrDefault(m => string.Equals(m.Module, moduleName, StringComparison.OrdinalIgnoreCase));
		if (existing == null) {
			existing = new ModuleViewedPostsState { Module = moduleName };
			all.Add(existing);
		}
		existing.Posts = snapshot;
	}

	private void PersistNow() {
		SnapshotToProfileModel();
		profileService.ScheduleSave();
	}

	private void RaiseChanged() {
		EventHandler? handlers = Changed;
		if (handlers == null) {
			return;
		}

		void InvokeSubscribers() {
			foreach (Delegate d in handlers.GetInvocationList()) {
				try {
					((EventHandler)d).Invoke(this, EventArgs.Empty);
				} catch {
					// Isolate individual subscriber exceptions.
				}
			}
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher != null && !dispatcher.CheckAccess()) {
			_ = dispatcher.BeginInvoke(InvokeSubscribers, DispatcherPriority.Background);
		} else {
			InvokeSubscribers();
		}
	}

	private static ViewedPostEntryState CloneEntry(ViewedPostEntryState source) => new() {
		PostId = source.PostId,
		PreviewUrl = source.PreviewUrl,
		Artists = source.Artists,
		FileExt = source.FileExt,
		Rating = source.Rating,
		ViewedAt = source.ViewedAt,
		ViewCount = Math.Max(1, source.ViewCount),
	};

	internal static string? ExtractArtistsText(Tags? tags) {
		if (tags == null) {
			return null;
		}

		List<string> names = [];
		CollectArtists(tags.Artist, names);
		CollectArtists(tags.Director, names);
		return names.Count == 0 ? null : string.Join(", ", names.Take(3));
	}

	private static void CollectArtists(List<string>? list, List<string> target) {
		if (list == null) {
			return;
		}
		foreach (string item in list) {
			if (string.IsNullOrWhiteSpace(item) || IgnoredArtistMetaTags.Contains(item)) {
				continue;
			}
			string trimmed = item.Trim();
			if (!target.Contains(trimmed, StringComparer.OrdinalIgnoreCase)) {
				target.Add(trimmed);
			}
		}
	}

	private static string? NormalizeExt(string? ext) {
		if (string.IsNullOrWhiteSpace(ext)) {
			return null;
		}
		return ext.Trim().TrimStart('.').ToLowerInvariant();
	}
}
