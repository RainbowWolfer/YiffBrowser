using RW.Base.WPF.Extensions;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

internal sealed class HiddenPostsService {
	private static readonly ConcurrentDictionary<ModuleType, HiddenPostsService> Services = new();

	public static HiddenPostsService Get(ModuleType moduleType) =>
		Services.GetOrAdd(moduleType, static type => new HiddenPostsService(type));

	public static HiddenPostsService? TryGet(ModuleType moduleType) =>
		IoC.Container == null
			? (Services.TryGetValue(moduleType, out HiddenPostsService? existing) ? existing : null)
			: Get(moduleType);

	public static void FlushAllPendingSaves() {
		foreach (HiddenPostsService service in Services.Values) {
			service.FlushPendingSave();
		}
	}

	private readonly IAppProfileService profileService;
	private readonly DebouncedAction saveDebounce;
	private readonly object syncLock = new();
	private readonly Dictionary<int, HiddenPostEntryState> entriesById = [];
	private readonly List<HiddenPostEntryState> orderedEntries = [];
	private bool loaded;

	private HiddenPostsService(ModuleType moduleType)
		: this(moduleType, IoC.GetService<IAppProfileService>(), subscribeEvents: true) {
	}

	internal HiddenPostsService(ModuleType moduleType, IAppProfileService profileService, bool subscribeEvents = false) {
		ModuleType = moduleType;
		this.profileService = profileService ?? throw new ArgumentNullException(nameof(profileService));
		saveDebounce = new DebouncedAction(TimeSpan.FromMilliseconds(350), PersistNow);

		if (subscribeEvents) {
			IoC.EventAggregator.GetEvent<ProfileDataImportedEvent>().Subscribe(args => {
				if (args.ImportedSections.HasFlag(SettingsPackageSections.TagLists)) {
					lock (syncLock) {
						loaded = false;
					}
					EnsureLoaded();
					RaiseChanged();
				}
			});
		}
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

	public bool IsHidden(int postId) {
		if (postId <= 0) {
			return false;
		}
		EnsureLoaded();
		lock (syncLock) {
			return entriesById.ContainsKey(postId);
		}
	}

	public IReadOnlyList<HiddenPostEntryState> GetEntries() {
		EnsureLoaded();
		lock (syncLock) {
			return orderedEntries
				.Select(e => new HiddenPostEntryState {
					PostId = e.PostId,
					PreviewUrl = e.PreviewUrl,
					Note = e.Note,
					HiddenAt = e.HiddenAt,
				})
				.ToList();
		}
	}

	public bool Hide(E621Post? post, string? note = null) {
		if (post == null || post.ID <= 0) {
			return false;
		}
		string? previewUrl = post.Preview?.URL;
		if (string.IsNullOrWhiteSpace(previewUrl)) {
			previewUrl = post.Sample?.URL;
		}
		return HideById(post.ID, previewUrl, note);
	}

	public int HideMany(IEnumerable<E621Post>? posts, string? note = null) {
		if (posts == null) {
			return 0;
		}

		EnsureLoaded();
		int added = 0;
		DateTime now = DateTime.Now;
		string? normalizedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

		lock (syncLock) {
			foreach (E621Post post in posts) {
				if (post == null || post.ID <= 0 || entriesById.ContainsKey(post.ID)) {
					continue;
				}
				string? previewUrl = !string.IsNullOrWhiteSpace(post.Preview?.URL)
					? post.Preview.URL
					: post.Sample?.URL;
				HiddenPostEntryState entry = new() {
					PostId = post.ID,
					PreviewUrl = string.IsNullOrWhiteSpace(previewUrl) ? null : previewUrl,
					Note = normalizedNote,
					HiddenAt = now,
				};
				entriesById[post.ID] = entry;
				orderedEntries.Insert(0, entry);
				added++;
			}
		}

		if (added > 0) {
			ScheduleSaveAndNotify();
		}
		return added;
	}

	public bool HideById(int postId, string? previewUrl = null, string? note = null) {
		if (postId <= 0) {
			return false;
		}

		EnsureLoaded();
		string? normalizedUrl = string.IsNullOrWhiteSpace(previewUrl) ? null : previewUrl.Trim();
		string? normalizedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
		bool changed = false;

		lock (syncLock) {
			if (entriesById.TryGetValue(postId, out HiddenPostEntryState? existing)) {
				if (normalizedUrl != null && string.IsNullOrWhiteSpace(existing.PreviewUrl)) {
					existing.PreviewUrl = normalizedUrl;
					changed = true;
				}
				if (normalizedNote != null && !string.Equals(existing.Note, normalizedNote, StringComparison.Ordinal)) {
					existing.Note = normalizedNote;
					changed = true;
				}
			} else {
				HiddenPostEntryState entry = new() {
					PostId = postId,
					PreviewUrl = normalizedUrl,
					Note = normalizedNote,
					HiddenAt = DateTime.Now,
				};
				entriesById[postId] = entry;
				orderedEntries.Insert(0, entry);
				changed = true;
			}
		}

		if (changed) {
			ScheduleSaveAndNotify();
		}
		return changed;
	}

	public bool Unhide(int postId) {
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

	public int UnhideMany(IEnumerable<int>? postIds) {
		if (postIds == null) {
			return 0;
		}

		EnsureLoaded();
		HashSet<int> toRemove = postIds.Where(id => id > 0).ToHashSet();
		if (toRemove.Count == 0) {
			return 0;
		}

		int removed = 0;
		lock (syncLock) {
			foreach (int id in toRemove) {
				if (entriesById.Remove(id)) {
					removed++;
				}
			}
			if (removed > 0) {
				orderedEntries.RemoveAll(e => toRemove.Contains(e.PostId));
			}
		}

		if (removed > 0) {
			ScheduleSaveAndNotify();
		}
		return removed;
	}

	public bool UpdateNote(int postId, string? note) {
		if (postId <= 0) {
			return false;
		}

		EnsureLoaded();
		string? normalized = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
		bool changed = false;

		lock (syncLock) {
			if (entriesById.TryGetValue(postId, out HiddenPostEntryState? entry)
				&& !string.Equals(entry.Note, normalized, StringComparison.Ordinal)) {
				entry.Note = normalized;
				changed = true;
			}
		}

		if (changed) {
			ScheduleSaveAndNotify();
		}
		return changed;
	}

	public int ClearAll() {
		EnsureLoaded();
		int count;
		lock (syncLock) {
			count = orderedEntries.Count;
			if (count == 0) {
				return 0;
			}
			entriesById.Clear();
			orderedEntries.Clear();
		}

		ScheduleSaveAndNotify();
		return count;
	}

	public void FlushPendingSave() {
		lock (syncLock) {
			if (!loaded) {
				return;
			}
		}
		saveDebounce.Cancel();
		PersistNow();
	}

	/// <summary>
	/// Returns true when a tab should bypass the hidden-posts grid filter so the user can inspect
	/// explicitly requested posts (local collections, relations graph, or direct <c>id:12345</c> lookup).
	/// </summary>
	public static bool ShouldBypassHiddenFilter(PostTabKind kind, IReadOnlyList<string>? tags) {
		if (kind is PostTabKind.Collection or PostTabKind.Relations or PostTabKind.Downloads) {
			return true;
		}

		if (kind == PostTabKind.Search && tags is { Count: 1 }) {
			string token = tags[0]?.Trim() ?? string.Empty;
			if (token.StartsWith("id:", StringComparison.OrdinalIgnoreCase)
				&& int.TryParse(token[3..], out int id)
				&& id > 0) {
				return true;
			}
		}

		return false;
	}

	private void EnsureLoaded() {
		lock (syncLock) {
			if (loaded) {
				return;
			}

			entriesById.Clear();
			orderedEntries.Clear();

			string module = ModuleType.ToString();
			profileService.Model.ModuleHiddenPosts ??= [];
			ModuleHiddenPostsState? saved = profileService.Model.ModuleHiddenPosts
				.FirstOrDefault(m => string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase));

			if (saved?.Posts is { Count: > 0 }) {
				foreach (HiddenPostEntryState entry in saved.Posts
					.Where(e => e != null && e.PostId > 0)
					.OrderByDescending(e => e.HiddenAt)) {
					if (entriesById.TryAdd(entry.PostId, entry)) {
						orderedEntries.Add(entry);
					}
				}
			}

			loaded = true;
		}
	}

	private void ScheduleSaveAndNotify() {
		saveDebounce.Schedule();
		RaiseChanged();
	}

	private void PersistNow() {
		List<HiddenPostEntryState> snapshot;
		lock (syncLock) {
			if (!loaded) {
				return;
			}
			snapshot = orderedEntries
				.Select(e => new HiddenPostEntryState {
					PostId = e.PostId,
					PreviewUrl = e.PreviewUrl,
					Note = e.Note,
					HiddenAt = e.HiddenAt,
				})
				.ToList();
		}

		string module = ModuleType.ToString();
		List<ModuleHiddenPostsState> all = (profileService.Model.ModuleHiddenPosts ?? [])
			.Where(m => !string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase))
			.ToList();

		if (snapshot.Count > 0) {
			all.Add(new ModuleHiddenPostsState {
				Module = module,
				Posts = snapshot,
			});
		}

		profileService.Model.ModuleHiddenPosts = all;
		profileService.ScheduleSave();
	}

	private void RaiseChanged() {
		EventHandler? handlers = Changed;
		if (handlers == null) {
			return;
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			handlers(this, EventArgs.Empty);
		} else {
			_ = dispatcher.BeginInvoke(() => handlers(this, EventArgs.Empty), DispatcherPriority.Normal);
		}
	}
}
