using RW.Base.WPF.Extensions;
using System.Collections.Concurrent;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;

namespace YiffBrowser.E621.Services;

public sealed class LocalCollection {
	public string Id { get; init; } = Guid.NewGuid().ToString("N");
	public string Name { get; set; } = string.Empty;
	public string Description { get; set; } = string.Empty;
	public List<int> PostIds { get; init; } = [];
	public DateTime CreatedAt { get; init; } = DateTime.Now;
	public DateTime UpdatedAt { get; set; } = DateTime.Now;

	public int PostCount => PostIds.Count;

	public LocalCollectionState ToState() => new() {
		Id = Id,
		Name = Name,
		Description = Description,
		PostIds = [.. PostIds],
		CreatedAt = CreatedAt,
		UpdatedAt = UpdatedAt,
	};

	public static LocalCollection FromState(LocalCollectionState state) {
		List<int> normalized = [];
		HashSet<int> seen = [];
		if (state.PostIds != null) {
			foreach (int id in state.PostIds) {
				if (id > 0 && seen.Add(id)) {
					normalized.Add(id);
				}
			}
		}

		return new LocalCollection {
			Id = string.IsNullOrWhiteSpace(state.Id) ? Guid.NewGuid().ToString("N") : state.Id,
			Name = string.IsNullOrWhiteSpace(state.Name) ? "Untitled Collection" : state.Name.Trim(),
			Description = state.Description ?? string.Empty,
			PostIds = normalized,
			CreatedAt = state.CreatedAt == default ? DateTime.Now : state.CreatedAt,
			UpdatedAt = state.UpdatedAt == default ? DateTime.Now : state.UpdatedAt,
		};
	}

	public LocalCollection Clone() => new() {
		Id = Id,
		Name = Name,
		Description = Description,
		PostIds = [.. PostIds],
		CreatedAt = CreatedAt,
		UpdatedAt = UpdatedAt,
	};
}

public sealed class LocalCollectionService {
	private static readonly ConcurrentDictionary<ModuleType, LocalCollectionService> Instances = new();

	public static LocalCollectionService Get(ModuleType moduleType) =>
		Instances.GetOrAdd(moduleType, static m => new LocalCollectionService(m, null));

	public event EventHandler? Changed;

	private readonly ModuleType moduleType;
	private readonly IAppProfileService? explicitProfileService;
	private readonly object gate = new();
	private readonly List<LocalCollection> collections = [];
	private bool loaded;

	public LocalCollectionService(ModuleType moduleType, IAppProfileService? profileService = null) {
		this.moduleType = moduleType;
		explicitProfileService = profileService;
	}

	private IAppProfileService? ResolveProfileService() {
		if (explicitProfileService != null) {
			return explicitProfileService;
		}
		try {
			return IoC.Resolve<IAppProfileService>();
		} catch {
			return null;
		}
	}

	public void EnsureLoaded() {
		lock (gate) {
			if (loaded) {
				return;
			}
			loaded = true;
			LoadLocked();
		}
	}

	public IReadOnlyList<LocalCollection> GetAll() {
		EnsureLoaded();
		lock (gate) {
			return collections.Select(c => c.Clone()).ToList();
		}
	}

	public LocalCollection? FindById(string? id) {
		if (string.IsNullOrWhiteSpace(id)) {
			return null;
		}
		EnsureLoaded();
		lock (gate) {
			return collections.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal))?.Clone();
		}
	}

	public LocalCollection Create(string name, IEnumerable<int>? initialPostIds = null, string? description = null) {
		EnsureLoaded();
		string trimmed = NormalizeName(name);
		List<int> normalizedIds = [];
		if (initialPostIds != null) {
			HashSet<int> seen = [];
			foreach (int id in initialPostIds) {
				if (id > 0 && seen.Add(id)) {
					normalizedIds.Add(id);
				}
			}
		}

		DateTime now = DateTime.Now;
		LocalCollection created = new() {
			Id = Guid.NewGuid().ToString("N"),
			Name = trimmed,
			Description = description?.Trim() ?? string.Empty,
			PostIds = normalizedIds,
			CreatedAt = now,
			UpdatedAt = now,
		};

		LocalCollection snapshot;
		lock (gate) {
			collections.Add(created);
			SaveLocked();
			snapshot = created.Clone();
		}

		Changed?.Invoke(this, EventArgs.Empty);
		return snapshot;
	}

	public bool Rename(string collectionId, string newName) {
		if (string.IsNullOrWhiteSpace(collectionId)) {
			return false;
		}
		string trimmed = newName?.Trim() ?? string.Empty;
		if (string.IsNullOrWhiteSpace(trimmed)) {
			return false;
		}

		EnsureLoaded();
		bool updated = false;
		lock (gate) {
			LocalCollection? col = collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.Ordinal));
			if (col != null && !string.Equals(col.Name, trimmed, StringComparison.Ordinal)) {
				col.Name = trimmed;
				col.UpdatedAt = DateTime.Now;
				SaveLocked();
				updated = true;
			}
		}

		if (updated) {
			Changed?.Invoke(this, EventArgs.Empty);
		}
		return updated;
	}

	public bool UpdateDescription(string collectionId, string? description) {
		if (string.IsNullOrWhiteSpace(collectionId)) {
			return false;
		}
		string trimmed = description?.Trim() ?? string.Empty;

		EnsureLoaded();
		bool updated = false;
		lock (gate) {
			LocalCollection? col = collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.Ordinal));
			if (col != null && !string.Equals(col.Description, trimmed, StringComparison.Ordinal)) {
				col.Description = trimmed;
				col.UpdatedAt = DateTime.Now;
				SaveLocked();
				updated = true;
			}
		}

		if (updated) {
			Changed?.Invoke(this, EventArgs.Empty);
		}
		return updated;
	}

	public bool Delete(string collectionId) {
		if (string.IsNullOrWhiteSpace(collectionId)) {
			return false;
		}

		EnsureLoaded();
		bool removed = false;
		lock (gate) {
			int idx = collections.FindIndex(c => string.Equals(c.Id, collectionId, StringComparison.Ordinal));
			if (idx >= 0) {
				collections.RemoveAt(idx);
				SaveLocked();
				removed = true;
			}
		}

		if (removed) {
			Changed?.Invoke(this, EventArgs.Empty);
		}
		return removed;
	}

	public int AddPosts(string collectionId, IEnumerable<int> postIds) {
		if (string.IsNullOrWhiteSpace(collectionId) || postIds == null) {
			return 0;
		}

		EnsureLoaded();
		int added = 0;
		lock (gate) {
			LocalCollection? col = collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.Ordinal));
			if (col == null) {
				return 0;
			}

			HashSet<int> existing = [.. col.PostIds];
			foreach (int id in postIds) {
				if (id > 0 && existing.Add(id)) {
					col.PostIds.Add(id);
					added++;
				}
			}

			if (added > 0) {
				col.UpdatedAt = DateTime.Now;
				SaveLocked();
			}
		}

		if (added > 0) {
			Changed?.Invoke(this, EventArgs.Empty);
		}
		return added;
	}

	public int RemovePosts(string collectionId, IEnumerable<int> postIds) {
		if (string.IsNullOrWhiteSpace(collectionId) || postIds == null) {
			return 0;
		}

		EnsureLoaded();
		HashSet<int> toRemove = [.. postIds.Where(id => id > 0)];
		if (toRemove.Count == 0) {
			return 0;
		}

		int removed = 0;
		lock (gate) {
			LocalCollection? col = collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.Ordinal));
			if (col == null) {
				return 0;
			}

			removed = col.PostIds.RemoveAll(toRemove.Contains);
			if (removed > 0) {
				col.UpdatedAt = DateTime.Now;
				SaveLocked();
			}
		}

		if (removed > 0) {
			Changed?.Invoke(this, EventArgs.Empty);
		}
		return removed;
	}

	public bool ContainsPost(string collectionId, int postId) {
		if (string.IsNullOrWhiteSpace(collectionId) || postId <= 0) {
			return false;
		}
		EnsureLoaded();
		lock (gate) {
			LocalCollection? col = collections.FirstOrDefault(c => string.Equals(c.Id, collectionId, StringComparison.Ordinal));
			return col != null && col.PostIds.Contains(postId);
		}
	}

	private void LoadLocked() {
		collections.Clear();
		IAppProfileService? profile = ResolveProfileService();
		if (profile?.Model?.ModuleCollections == null) {
			return;
		}

		string moduleName = moduleType.ToString();
		ModuleCollectionsState? state = profile.Model.ModuleCollections
			.FirstOrDefault(m => string.Equals(m.Module, moduleName, StringComparison.OrdinalIgnoreCase));

		if (state?.Collections is { Count: > 0 }) {
			foreach (LocalCollectionState item in state.Collections) {
				collections.Add(LocalCollection.FromState(item));
			}
		}
	}

	private void SaveLocked() {
		IAppProfileService? profile = ResolveProfileService();
		if (profile?.Model == null) {
			return;
		}

		string moduleName = moduleType.ToString();
		ModuleCollectionsState state = new() {
			Module = moduleName,
			Collections = collections.Select(c => c.ToState()).ToList(),
		};

		List<ModuleCollectionsState> all = (profile.Model.ModuleCollections ?? [])
			.Where(m => !string.Equals(m.Module, moduleName, StringComparison.OrdinalIgnoreCase))
			.ToList();
		all.Add(state);
		profile.Model.ModuleCollections = all;
		profile.ScheduleSave();
	}

	private string NormalizeName(string? name) {
		string trimmed = name?.Trim() ?? string.Empty;
		if (!string.IsNullOrWhiteSpace(trimmed)) {
			return trimmed;
		}

		lock (gate) {
			int nextNum = collections.Count + 1;
			while (collections.Any(c => string.Equals(c.Name, $"Collection {nextNum}", StringComparison.OrdinalIgnoreCase))) {
				nextNum++;
			}
			return $"Collection {nextNum}";
		}
	}
}
