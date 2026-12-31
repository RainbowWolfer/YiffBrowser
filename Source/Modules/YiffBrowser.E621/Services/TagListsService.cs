using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Services;

public static class E621SessionFlush {
	private static readonly object SyncLock = new();
	private static readonly List<Action> SessionFlushCallbacks = [];

	internal static void RegisterSessionFlush(Action callback) {
		lock (SyncLock) {
			if (!SessionFlushCallbacks.Contains(callback)) {
				SessionFlushCallbacks.Add(callback);
			}
		}
	}

	internal static void UnregisterSessionFlush(Action callback) {
		lock (SyncLock) {
			SessionFlushCallbacks.Remove(callback);
		}
	}

	public static void FlushAll() {
		Action[] callbacks;
		lock (SyncLock) {
			callbacks = [.. SessionFlushCallbacks];
		}

		foreach (Action callback in callbacks) {
			try {
				callback();
			} catch {
				// Best-effort snapshot on shutdown.
			}
		}

		TagListsService.FlushAllPendingSaves();
		HiddenPostsService.FlushAllPendingSaves();
		ExemptPostsService.FlushAllPendingSaves();
		ViewedHistoryService.FlushAllPendingSaves();
		SubscriptionService.FlushAllPendingSaves();
	}
}

internal sealed class TagListsService {
	private static readonly System.Collections.Concurrent.ConcurrentDictionary<ModuleType, TagListsService> Services = new();

	public static TagListsService Get(ModuleType moduleType) => Services.GetOrAdd(moduleType, static type => new TagListsService(type));

	public static TagListsService? TryGet(ModuleType moduleType) =>
		IoC.Container == null
			? (Services.TryGetValue(moduleType, out TagListsService? existing) ? existing : null)
			: Get(moduleType);

	public static void FlushAllPendingSaves() {
		foreach (TagListsService service in Services.Values) {
			service.FlushPendingSave();
		}
	}

	private readonly IAppProfileService profileService = IoC.GetService<IAppProfileService>();
	private readonly E621UserService userService;
	private readonly DebouncedAction saveDebounce;
	private readonly SemaphoreSlim accountSyncGate = new(1, 1);
	private readonly SemaphoreSlim followSyncGate = new(1, 1);
	private readonly HashSet<int> revealedPostIds = [];
	private readonly Stack<List<string>> accountPullUndoStack = new();
	private readonly Stack<List<HighlightRuleState>> followPullUndoStack = new();
	private bool loaded;
	private string? blacklistSyncError;
	private string? followSyncError;

	private TagListsService(ModuleType moduleType) {
		ModuleType = moduleType;
		userService = E621UserService.GetUserService(moduleType);
		userService.LoginChanged += UserService_LoginChanged;
		ExemptPostsService.Get(moduleType).Changed += (_, _) => RaiseChanged();
		IoC.EventAggregator.GetEvent<ProfileDataImportedEvent>().Subscribe(args => {
			if (args.ImportedSections.HasFlag(SettingsPackageSections.TagLists)) {
				loaded = false;
				EnsureLoaded();
				RaiseChanged();
			}
		});
		saveDebounce = new DebouncedAction(TimeSpan.FromMilliseconds(400), PersistNow);
	}

	public ModuleType ModuleType { get; }

	public ModuleTagListsState State { get; private set; } = new();

	public string? AccountSyncError => blacklistSyncError ?? followSyncError;

	public string? BlacklistSyncError => blacklistSyncError;

	public string? FollowSyncError => followSyncError;

	public bool IsAccountPulling { get; private set; }

	public bool IsAccountUploading { get; private set; }

	public bool IsAccountSyncing => IsAccountPulling || IsAccountUploading;

	public bool HasPendingAccountUpload => State.AccountPendingUpload;

	public bool HasPendingFollowUpload => State.FollowPendingUpload;

	public string AccountSyncStatusText => IsAccountPulling
		? LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_Pulling)
		: IsAccountUploading
			? LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_Pushing)
			: string.Empty;

	public bool IsFollowPulling { get; private set; }

	public bool IsFollowUploading { get; private set; }

	public bool IsFollowSyncing => IsFollowPulling || IsFollowUploading;

	public string FollowSyncStatusText => IsFollowPulling
		? LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_Pulling)
		: IsFollowUploading
			? LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_Pushing)
			: string.Empty;

	public bool CanUndoAccountPull => accountPullUndoStack.Count > 0;

	public int AccountUndoRuleCount => accountPullUndoStack.Count > 0 ? accountPullUndoStack.Peek().Count : 0;

	public bool CanUndoFollowPull => followPullUndoStack.Count > 0;

	public int FollowUndoRuleCount => followPullUndoStack.Count > 0 ? followPullUndoStack.Peek().Count : 0;

	public void FlushPendingSave() {
		if (!loaded) {
			return;
		}
		saveDebounce.Cancel();
		PersistNow();
	}

	public bool IsLoggedIn => userService.LoggedInUser != null;

	public event EventHandler? Changed;

	/// <summary>
	/// Raised when cloud sync progress or error state changes without altering local tag rules.
	/// UI views should update status/loading indicators without rebuilding rule lists or re-evaluating posts.
	/// </summary>
	public event EventHandler? SyncStateChanged;

	public ModuleTagListsState EnsureLoaded() {
		if (loaded) {
			return State;
		}

		string module = ModuleType.ToString();
		ModuleTagListsState? saved = profileService.Model.ModuleTagLists
			.FirstOrDefault(m => string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase));
		if (saved == null) {
			saved = new ModuleTagListsState { Module = module };
			profileService.Model.ModuleTagLists.Add(saved);
		}

		EnsureDefaults(saved);
		State = saved;
		loaded = true;
		SyncWithServer(userService.LoggedInUser, notify: false);
		return State;
	}

	public PostTagAppearance Evaluate(E621Post? post) {
		EnsureLoaded();
		bool isExempt = post is { ID: > 0 } && ExemptPostsService.TryGet(ModuleType)?.IsExempt(post.ID) == true;
		return TagListsEvaluator.Evaluate(State, post, isExempt);
	}

	public bool ShouldHideInGrid(E621Post post, BlacklistDisplayMode mode) => mode == BlacklistDisplayMode.Hide && Evaluate(post).IsBlacklisted;

	public bool IsRevealed(int postId) => revealedPostIds.Contains(postId);

	public void Reveal(int postId) {
		if (revealedPostIds.Add(postId)) {
			RaiseChanged();
		}
	}

	public void Hide(int postId) {
		if (revealedPostIds.Remove(postId)) {
			RaiseChanged();
		}
	}

	public void NotifyChanged(bool uploadAccount = false, bool uploadFollow = false) {
		EnsureLoaded();
		if (uploadAccount) {
			State.AccountPendingUpload = true;
			accountEditVersion++;
		}

		if (uploadFollow) {
			State.FollowPendingUpload = true;
			followEditVersion++;
		}

		saveDebounce.Schedule();
		RaiseChanged();
	}

	private int accountEditVersion;
	private int followEditVersion;

	public TagBlockGroupState GetDefaultBlockGroup() {
		EnsureLoaded();
		return State.BlockGroups.FirstOrDefault(g => !g.IsAccount)
			?? AddBlockGroup("Default");
	}

	public HighlightGroupState GetDefaultHighlightGroup() {
		EnsureLoaded();
		return State.HighlightGroups.FirstOrDefault(g => !g.IsFollow)
			?? AddHighlightGroup("Default");
	}

	public TagBlockGroupState AddBlockGroup(string name) {
		EnsureLoaded();
		TagBlockGroupState group = new() {
			Name = UniqueName(State.BlockGroups.Select(g => g.Name), name),
			IsEnabled = true,
		};
		State.BlockGroups.Add(group);
		NotifyChanged();
		return group;
	}

	public HighlightGroupState AddHighlightGroup(string name) {
		EnsureLoaded();
		HighlightGroupState group = new() {
			Name = UniqueName(State.HighlightGroups.Select(g => g.Name), name),
			IsEnabled = true,
		};
		State.HighlightGroups.Add(group);
		NotifyChanged();
		return group;
	}

	public HighlightRuleState AddHighlightRule(HighlightGroupState group, string? name = null, IEnumerable<string>? tags = null) {
		EnsureLoaded();
		HighlightRuleState rule = new() {
			Name = name.IsNotBlank() ? name! : "New highlight",
			Tags = tags?.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).ToList() ?? [],
			Color = TagListDefaults.DefaultColor,
			Glyph = TagListDefaults.DefaultGlyph,
		};
		group.Rules.Add(rule);
		NotifyChanged(uploadFollow: group.IsFollow);
		return rule;
	}

	public TagBookmarkNodeState AddBookmarkFolder(TagBookmarkNodeState? parent, string name = "New Folder") {
		EnsureLoaded();
		List<TagBookmarkNodeState> siblings = parent?.Children ?? State.BookmarkRoots;
		TagBookmarkNodeState folder = new() {
			Name = UniqueName(siblings.Select(n => n.Name), name),
			Tags = null,
		};
		siblings.Add(folder);
		NotifyChanged();
		return folder;
	}

	public TagBookmarkNodeState AddBookmark(TagBookmarkNodeState? parent, string[] tags, string? name = null, string notes = "") {
		EnsureLoaded();
		List<TagBookmarkNodeState> siblings = parent?.Children ?? State.BookmarkRoots;
		string title = name.IsNotBlank()
			? name!
			: tags.Length > 0 ? string.Join(" ", tags) : "Saved search";
		TagBookmarkNodeState node = new() {
			Name = title,
			Tags = tags,
			Notes = notes ?? string.Empty,
		};
		siblings.Add(node);
		NotifyChanged();
		return node;
	}

	public void AddBlockTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		if (normalized.Length == 0) {
			return;
		}

		TagBlockGroupState group = GetDefaultBlockGroup();
		if (group.Rules.Any(r => string.Equals(r, normalized, StringComparison.OrdinalIgnoreCase))) {
			return;
		}

		group.Rules.Add(normalized);
		NotifyChanged(uploadAccount: group.IsAccount);
	}

	public void RemoveBlockTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		bool changed = false;
		bool accountChanged = false;
		foreach (TagBlockGroupState group in EnsureLoaded().BlockGroups) {
			int removed = group.Rules.RemoveAll(r => string.Equals(r, normalized, StringComparison.OrdinalIgnoreCase));
			if (removed > 0) {
				changed = true;
				accountChanged |= group.IsAccount;
			}
		}

		if (changed) {
			NotifyChanged(uploadAccount: accountChanged);
		}
	}

	public bool ContainsBlockTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		return EnsureLoaded().BlockGroups.Any(g => g.IsEnabled && g.Rules.Any(r => string.Equals(r, normalized, StringComparison.OrdinalIgnoreCase)));
	}

	public HighlightRuleState AddHighlightTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		HighlightGroupState group = GetDefaultHighlightGroup();
		if (normalized.Length == 0) {
			return group.Rules.FirstOrDefault()
				?? AddHighlightRule(group, "New highlight");
		}
		HighlightRuleState? existing = group.Rules.FirstOrDefault(r =>
			r.Tags.Count == 1 && string.Equals(r.Tags[0], normalized, StringComparison.OrdinalIgnoreCase));
		if (existing != null) {
			return existing;
		}

		return AddHighlightRule(group, normalized, [normalized]);
	}

	public bool ContainsHighlightTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		if (normalized.Length == 0) {
			return false;
		}

		return EnsureLoaded().HighlightGroups.Any(g => !g.IsFollow
			&& g.Rules.Any(r => r.Tags.Count == 1 && string.Equals(r.Tags[0], normalized, StringComparison.OrdinalIgnoreCase)));
	}

	public bool RemoveHighlightTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		if (normalized.Length == 0) {
			return false;
		}

		bool changed = false;
		foreach (HighlightGroupState group in EnsureLoaded().HighlightGroups.Where(g => !g.IsFollow)) {
			int removed = group.Rules.RemoveAll(r =>
				r.Tags.Count == 1 && string.Equals(r.Tags[0], normalized, StringComparison.OrdinalIgnoreCase));
			if (removed > 0) {
				changed = true;
			}
		}

		if (changed) {
			NotifyChanged();
		}

		return changed;
	}

	public HighlightRuleState AddFollowTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		if (normalized.Length == 0) {
			return FollowGroup().Rules.FirstOrDefault()
				?? AddHighlightRule(FollowGroup(), "New highlight");
		}

		HighlightGroupState group = FollowGroup();
		HighlightRuleState? existing = group.Rules.FirstOrDefault(r =>
			r.Tags.Count == 1 && string.Equals(r.Tags[0], normalized, StringComparison.OrdinalIgnoreCase));
		if (existing != null) {
			return existing;
		}

		return AddHighlightRule(group, normalized, [normalized]);
	}

	public bool ContainsFollowTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		if (normalized.Length == 0) {
			return false;
		}

		return FollowGroup().Rules.Any(r =>
			r.Tags.Any(t => string.Equals(t, normalized, StringComparison.OrdinalIgnoreCase)));
	}

	public bool RemoveFollowTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		if (normalized.Length == 0) {
			return false;
		}

		HighlightGroupState group = FollowGroup();
		bool changed = false;
		foreach (HighlightRuleState rule in group.Rules) {
			int removed = rule.Tags.RemoveAll(t => string.Equals(t, normalized, StringComparison.OrdinalIgnoreCase));
			if (removed > 0) {
				changed = true;
			}
		}

		group.Rules.RemoveAll(r => r.Tags.Count == 0);
		if (changed) {
			NotifyChanged(uploadFollow: true);
		}

		return changed;
	}

	public void DeleteBlockGroup(TagBlockGroupState group) {
		if (group.IsAccount) {
			return;
		}

		EnsureLoaded().BlockGroups.Remove(group);
		NotifyChanged();
	}

	public void DeleteHighlightGroup(HighlightGroupState group) {
		if (group.IsFollow) {
			return;
		}

		EnsureLoaded().HighlightGroups.Remove(group);
		NotifyChanged();
	}

	public void DeleteHighlightRule(HighlightGroupState group, HighlightRuleState rule) {
		group.Rules.Remove(rule);
		NotifyChanged(uploadFollow: group.IsFollow);
	}

	public void DeleteBookmark(TagBookmarkNodeState node) {
		EnsureLoaded();
		if (State.BookmarkRoots.Remove(node)) {
			NotifyChanged();
			return;
		}

		foreach (TagBookmarkNodeState root in State.BookmarkRoots) {
			if (RemoveBookmarkRecursive(root, node)) {
				NotifyChanged();
				return;
			}
		}
	}

	public async Task PullAccountAsync() {
		EnsureLoaded();
		if (IsAccountSyncing) {
			return;
		}

		await accountSyncGate.WaitAsync();
		try {
			if (userService.LoggedInUser is null) {
				blacklistSyncError = LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_SyncSignInBlacklist);
				RaiseSyncStateChanged();
				return;
			}

			(string? username, string? apiKey) = IoC.GetService<IE621ProfileService>().GetUser(ModuleType);
			if (username.IsBlank() || apiKey.IsBlank()) {
				blacklistSyncError = LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_SyncMissingCredentials);
				RaiseSyncStateChanged();
				return;
			}

			IsAccountPulling = true;
			blacklistSyncError = null;
			RaiseSyncStateChanged();

			bool rulesChanged = false;
			try {
				E621User? user = await userService.Api.GetUserAsync(username, apiKey);
				if (user == null) {
					blacklistSyncError = LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_SyncUnableLoadBlacklist);
					return;
				}

				PushAccountUndoSnapshot();
				ReplaceAccountRules(user);
				State.AccountPendingUpload = false;
				State.SyncedUser = user.Name;
				blacklistSyncError = null;
				saveDebounce.Schedule();
				rulesChanged = true;
			} catch (Exception ex) {
				blacklistSyncError = ex.Message;
			} finally {
				IsAccountPulling = false;
				if (rulesChanged) {
					RaiseChanged();
				} else {
					RaiseSyncStateChanged();
				}
			}
		} finally {
			accountSyncGate.Release();
		}
	}

	public bool UndoAccountPull() {
		EnsureLoaded();
		if (IsAccountSyncing || accountPullUndoStack.Count == 0) {
			return false;
		}

		AccountGroup().Rules = accountPullUndoStack.Pop();
		State.AccountPendingUpload = true;
		saveDebounce.Schedule();
		RaiseChanged();
		return true;
	}

	public async Task PullFollowAsync() {
		EnsureLoaded();
		if (IsFollowSyncing) {
			return;
		}

		await followSyncGate.WaitAsync();
		try {
			if (userService.LoggedInUser is null) {
				followSyncError = LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_SyncSignInFollow);
				RaiseSyncStateChanged();
				return;
			}

			(string? username, string? apiKey) = IoC.GetService<IE621ProfileService>().GetUser(ModuleType);
			if (username.IsBlank() || apiKey.IsBlank()) {
				followSyncError = LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_SyncMissingCredentials);
				RaiseSyncStateChanged();
				return;
			}

			IsFollowPulling = true;
			followSyncError = null;
			RaiseSyncStateChanged();

			bool rulesChanged = false;
			try {
				E621User? user = await userService.Api.GetUserAsync(username, apiKey);
				if (user == null) {
					followSyncError = LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_SyncUnableLoadFollow);
					return;
				}

				PushFollowUndoSnapshot();
				ReplaceFollowRules(user);
				State.FollowPendingUpload = false;
				State.SyncedUser = user.Name;
				followSyncError = null;
				saveDebounce.Schedule();
				rulesChanged = true;
			} catch (Exception ex) {
				followSyncError = ex.Message;
			} finally {
				IsFollowPulling = false;
				if (rulesChanged) {
					RaiseChanged();
				} else {
					RaiseSyncStateChanged();
				}
			}
		} finally {
			followSyncGate.Release();
		}
	}

	public bool UndoFollowPull() {
		EnsureLoaded();
		if (IsFollowSyncing || followPullUndoStack.Count == 0) {
			return false;
		}

		FollowGroup().Rules = followPullUndoStack.Pop();
		State.FollowPendingUpload = true;
		saveDebounce.Schedule();
		RaiseChanged();
		return true;
	}

	private void PushAccountUndoSnapshot() {
		accountPullUndoStack.Push([.. AccountGroup().Rules]);
	}

	private void PushFollowUndoSnapshot() {
		List<HighlightRuleState> copy = [.. FollowGroup().Rules.Select(r => new HighlightRuleState {
			Id = r.Id,
			Name = r.Name,
			Tags = [.. r.Tags],
			Color = r.Color,
			Glyph = r.Glyph,
		})];
		followPullUndoStack.Push(copy);
	}

	public async Task UploadAccountAsync() {
		EnsureLoaded();
		await accountSyncGate.WaitAsync();
		try {
			if (userService.LoggedInUser?.Name is not string username || username.IsBlank()) {
				return;
			}

			int version = accountEditVersion;
			IsAccountUploading = true;
			blacklistSyncError = null;
			RaiseSyncStateChanged();
			try {
				string[] lines = [.. AccountGroup().Rules];
				bool ok = await userService.Api.UploadBlacklistTags(username, lines);
				blacklistSyncError = ok ? null : LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_SyncFailedUploadBlacklist);
				if (ok) {
					MarkUploaded(username, version == accountEditVersion, follow: false);
				}
			} catch (Exception ex) {
				blacklistSyncError = ex.Message;
			} finally {
				IsAccountUploading = false;
				RaiseSyncStateChanged();
			}
		} finally {
			accountSyncGate.Release();
		}
	}

	public async Task UploadFollowAsync() {
		EnsureLoaded();
		await followSyncGate.WaitAsync();
		try {
			if (userService.LoggedInUser?.Name is not string username || username.IsBlank()) {
				return;
			}

			int version = followEditVersion;
			IsFollowUploading = true;
			followSyncError = null;
			RaiseSyncStateChanged();
			try {
				bool ok = await userService.Api.UploadFavoriteTags(username, FollowedTags());
				followSyncError = ok ? null : LocalizationService.Instance.GetString(LocKeys.E621_TagsManagement_SyncFailedUploadFollow);
				if (ok) {
					MarkUploaded(username, version == followEditVersion, follow: true);
				}
			} catch (Exception ex) {
				followSyncError = ex.Message;
			} finally {
				IsFollowUploading = false;
				RaiseSyncStateChanged();
			}
		} finally {
			followSyncGate.Release();
		}
	}

	private void MarkUploaded(string username, bool unchangedSinceStart, bool follow) {
		State.SyncedUser = username;
		if (unchangedSinceStart) {
			if (follow) {
				State.FollowPendingUpload = false;
			} else {
				State.AccountPendingUpload = false;
			}
		}

		saveDebounce.Schedule();
	}

	private string[] FollowedTags() => [.. FollowGroup().Rules
		.SelectMany(r => r.Tags)
		.Select(t => t.Trim().ToLowerInvariant())
		.Where(t => t.Length > 0)
		.Distinct()];

	private void UserService_LoginChanged(E621User? user, E621Post? args) {
		if (!loaded && user == null) {
			return;
		}

		EnsureLoaded();
		SyncWithServer(user, notify: true);
	}

	/// <summary>
	/// The server copy wins unless this machine has unpushed local edits for the same account;
	/// then those local edits are preserved until the user explicitly pushes or pulls.
	/// </summary>
	private void SyncWithServer(E621User? user, bool notify) {
		if (user == null) {
			blacklistSyncError = null;
			followSyncError = null;
			if (notify) {
				RaiseChanged();
			}

			return;
		}

		ApplyServerSync(State, user, ReplaceAccountRules, ReplaceFollowRules);
		blacklistSyncError = null;
		followSyncError = null;
		saveDebounce.Schedule();
		if (notify) {
			RaiseChanged();
		}
	}

	internal static void ApplyServerSync(
		ModuleTagListsState state,
		E621User user,
		Action<E621User> replaceAccountRules,
		Action<E621User> replaceFollowRules) {
		bool sameAccount = string.Equals(state.SyncedUser, user.Name, StringComparison.OrdinalIgnoreCase);
		if (!sameAccount) {
			state.AccountPendingUpload = false;
			state.FollowPendingUpload = false;
		}

		if (!state.AccountPendingUpload) {
			replaceAccountRules(user);
		}

		if (!state.FollowPendingUpload) {
			replaceFollowRules(user);
		}

		state.SyncedUser = user.Name;
	}

	private void ReplaceAccountRules(E621User user) =>
		AccountGroup().Rules = [.. TagMatcher.SplitLines(user.BlacklistedTags)];

	/// <summary>Mirrors the server list while keeping names, colors and glyphs of surviving rules.</summary>
	private void ReplaceFollowRules(E621User user) {
		HighlightGroupState follow = FollowGroup();
		HashSet<string> serverTags = new(SplitFavoriteTags(user.FavoriteTags), StringComparer.OrdinalIgnoreCase);

		foreach (HighlightRuleState rule in follow.Rules) {
			rule.Tags = [.. rule.Tags.Where(serverTags.Contains)];
		}

		follow.Rules.RemoveAll(r => r.Tags.Count == 0);

		HashSet<string> present = new(follow.Rules.SelectMany(r => r.Tags), StringComparer.OrdinalIgnoreCase);
		foreach (string tag in serverTags) {
			if (present.Add(tag)) {
				follow.Rules.Add(new HighlightRuleState {
					Name = tag,
					Tags = [tag],
					Color = TagListDefaults.DefaultColor,
					Glyph = TagListDefaults.DefaultGlyph,
				});
			}
		}
	}

	internal static string[] SplitFavoriteTags(string? value) {
		if (value.IsBlank()) {
			return [];
		}

		return [.. value.Split([' ', '\n', '\r', '\t', ','], StringSplitOptions.RemoveEmptyEntries)
			.Select(t => t.Trim().ToLowerInvariant())
			.Where(t => t.Length > 0)
			.Distinct()];
	}

	private TagBlockGroupState AccountGroup() {
		EnsureLoaded();
		TagBlockGroupState? account = State.BlockGroups.FirstOrDefault(g => g.IsAccount);
		if (account != null) {
			return account;
		}

		account = new TagBlockGroupState {
			Id = TagListDefaults.AccountGroupId,
			Name = "Account",
			IsAccount = true,
			IsEnabled = true,
		};
		State.BlockGroups.Insert(0, account);
		return account;
	}

	private HighlightGroupState FollowGroup() {
		EnsureLoaded();
		HighlightGroupState? follow = State.HighlightGroups.FirstOrDefault(g => g.IsFollow);
		if (follow != null) {
			return follow;
		}

		follow = new HighlightGroupState {
			Id = TagListDefaults.FollowGroupId,
			Name = "Followed",
			IsFollow = true,
			IsEnabled = true,
		};
		State.HighlightGroups.Insert(0, follow);
		return follow;
	}

	private static void EnsureDefaults(ModuleTagListsState state) {
		state.BlockGroups ??= [];
		state.HighlightGroups ??= [];
		state.BookmarkRoots ??= [];

		if (!state.BlockGroups.Any(g => g.IsAccount)) {
			state.BlockGroups.Insert(0, new TagBlockGroupState {
				Id = TagListDefaults.AccountGroupId,
				Name = "Account",
				IsAccount = true,
				IsEnabled = true,
			});
		}

		if (!state.BlockGroups.Any(g => !g.IsAccount)) {
			state.BlockGroups.Add(new TagBlockGroupState {
				Name = "Default",
				IsEnabled = true,
			});
		}

		if (!state.HighlightGroups.Any(g => g.IsFollow || string.Equals(g.Id, TagListDefaults.FollowGroupId, StringComparison.OrdinalIgnoreCase))) {
			state.HighlightGroups.Insert(0, new HighlightGroupState {
				Id = TagListDefaults.FollowGroupId,
				Name = "Followed",
				IsFollow = true,
				IsEnabled = true,
			});
		}

		if (!state.HighlightGroups.Any(g => !g.IsFollow && !string.Equals(g.Id, TagListDefaults.FollowGroupId, StringComparison.OrdinalIgnoreCase))) {
			state.HighlightGroups.Add(new HighlightGroupState {
				Name = "Default",
				IsEnabled = true,
			});
		}

		foreach (TagBlockGroupState group in state.BlockGroups) {
			group.Rules ??= [];
			if (group.Id.IsBlank()) {
				group.Id = Guid.NewGuid().ToString("N");
			}
		}

		foreach (HighlightGroupState group in state.HighlightGroups) {
			group.Rules ??= [];
			if (string.Equals(group.Id, TagListDefaults.FollowGroupId, StringComparison.OrdinalIgnoreCase)) {
				group.IsFollow = true;
				group.Name = "Followed";
			}

			if (group.Id.IsBlank()) {
				group.Id = Guid.NewGuid().ToString("N");
			}

			foreach (HighlightRuleState rule in group.Rules) {
				rule.Tags ??= [];
				if (rule.Id.IsBlank()) {
					rule.Id = Guid.NewGuid().ToString("N");
				}

				if (rule.Color.IsBlank()) {
					rule.Color = TagListDefaults.DefaultColor;
				}

				if (rule.Glyph.IsBlank()) {
					rule.Glyph = TagListDefaults.DefaultGlyph;
				}
			}
		}

		EnsureBookmarkIds(state.BookmarkRoots);
	}

	private static void EnsureBookmarkIds(List<TagBookmarkNodeState> nodes) {
		foreach (TagBookmarkNodeState node in nodes) {
			node.Children ??= [];
			node.Notes ??= string.Empty;
			if (node.Id.IsBlank()) {
				node.Id = Guid.NewGuid().ToString("N");
			}

			EnsureBookmarkIds(node.Children);
		}
	}

	private static bool RemoveBookmarkRecursive(TagBookmarkNodeState parent, TagBookmarkNodeState target) {
		if (parent.Children.Remove(target)) {
			return true;
		}

		foreach (TagBookmarkNodeState child in parent.Children) {
			if (RemoveBookmarkRecursive(child, target)) {
				return true;
			}
		}

		return false;
	}

	private static string UniqueName(IEnumerable<string> existing, string baseName) {
		HashSet<string> names = new(existing, StringComparer.OrdinalIgnoreCase);
		if (!names.Contains(baseName)) {
			return baseName;
		}

		for (int i = 2; i < 1000; i++) {
			string candidate = $"{baseName} {i}";
			if (!names.Contains(candidate)) {
				return candidate;
			}
		}

		return $"{baseName} {Guid.NewGuid():N}";
	}

	private void PersistNow() {
		string module = ModuleType.ToString();
		List<ModuleTagListsState> all = profileService.Model.ModuleTagLists
			.Where(m => !string.Equals(m.Module, module, StringComparison.OrdinalIgnoreCase))
			.ToList();
		all.Add(State);
		profileService.Model.ModuleTagLists = all;
		profileService.ScheduleSave();
	}

	private void RaiseChanged() {
		void Invoke() {
			Changed?.Invoke(this, EventArgs.Empty);
			SyncStateChanged?.Invoke(this, EventArgs.Empty);
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Invoke();
		} else {
			dispatcher.BeginInvoke(Invoke);
		}
	}

	private void RaiseSyncStateChanged() {
		void Invoke() => SyncStateChanged?.Invoke(this, EventArgs.Empty);

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Invoke();
		} else {
			dispatcher.BeginInvoke(Invoke);
		}
	}
}
