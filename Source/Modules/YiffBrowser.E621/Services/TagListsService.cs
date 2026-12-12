using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

internal sealed class TagListsService {
	private static readonly TagListsService e621 = new(ModuleType.E621);
	private static readonly TagListsService e6ai = new(ModuleType.E6AI);
	private static readonly TagListsService e926 = new(ModuleType.E926);

	public static TagListsService Get(ModuleType moduleType) => moduleType switch {
		ModuleType.E621 => e621,
		ModuleType.E6AI => e6ai,
		ModuleType.E926 => e926,
		_ => throw new NotImplementedException(),
	};

	private readonly IAppProfileService profileService = IoC.GetService<IAppProfileService>();
	private readonly E621UserService userService;
	private readonly DebouncedAction saveDebounce;
	private readonly DebouncedAction uploadDebounce;
	private readonly DebouncedAction followUploadDebounce;
	private readonly HashSet<int> revealedPostIds = [];
	private bool loaded;

	private TagListsService(ModuleType moduleType) {
		ModuleType = moduleType;
		userService = E621UserService.GetUserService(moduleType);
		userService.LoginChanged += UserService_LoginChanged;
		saveDebounce = new DebouncedAction(TimeSpan.FromMilliseconds(400), PersistNow);
		uploadDebounce = new DebouncedAction(TimeSpan.FromSeconds(1), () => _ = UploadAccountAsync());
		followUploadDebounce = new DebouncedAction(TimeSpan.FromSeconds(1), () => _ = UploadFollowAsync());
	}

	public ModuleType ModuleType { get; }

	public ModuleTagListsState State { get; private set; } = new();

	public string? AccountSyncError { get; private set; }

	public bool IsAccountUploading { get; private set; }

	public bool IsLoggedIn => userService.LoggedInUser != null;

	public event EventHandler? Changed;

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
		ApplyAccountFromUser(userService.LoggedInUser, notify: false);
		ApplyFollowFromUser(userService.LoggedInUser, notify: false);
		return State;
	}

	public PostTagAppearance Evaluate(E621Post? post) {
		EnsureLoaded();
		return TagListsEvaluator.Evaluate(State, post);
	}

	public bool ShouldHideInGrid(E621Post post, BlacklistDisplayMode mode) => mode == BlacklistDisplayMode.Hide && Evaluate(post).IsBlacklisted;

	public bool IsRevealed(int postId) => revealedPostIds.Contains(postId);

	public void Reveal(int postId) {
		if (revealedPostIds.Add(postId)) {
			RaiseChanged();
		}
	}

	public void NotifyChanged(bool uploadAccount = false, bool uploadFollow = false) {
		EnsureLoaded();
		saveDebounce.Schedule();
		if (uploadAccount && IsLoggedIn) {
			uploadDebounce.Schedule();
		}

		if (uploadFollow && IsLoggedIn) {
			followUploadDebounce.Schedule();
		}

		RaiseChanged();
	}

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
		foreach (TagBlockGroupState group in EnsureLoaded().BlockGroups) {
			int removed = group.Rules.RemoveAll(r => string.Equals(r, normalized, StringComparison.OrdinalIgnoreCase));
			if (removed > 0) {
				changed = true;
				if (group.IsAccount) {
					NotifyChanged(uploadAccount: true);
				}
			}
		}

		if (changed) {
			NotifyChanged();
		}
	}

	public bool ContainsBlockTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		return EnsureLoaded().BlockGroups.Any(g => g.IsEnabled && g.Rules.Any(r => string.Equals(r, normalized, StringComparison.OrdinalIgnoreCase)));
	}

	public HighlightRuleState AddHighlightTag(string tag) {
		string normalized = tag.Trim().ToLowerInvariant();
		HighlightGroupState group = GetDefaultHighlightGroup();
		HighlightRuleState? existing = group.Rules.FirstOrDefault(r =>
			r.Tags.Count == 1 && string.Equals(r.Tags[0], normalized, StringComparison.OrdinalIgnoreCase));
		if (existing != null) {
			return existing;
		}

		return AddHighlightRule(group, normalized, [normalized]);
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
		TagBlockGroupState account = AccountGroup();
		if (userService.LoggedInUser is null) {
			AccountSyncError = "Sign in to sync the account blacklist.";
			RaiseChanged();
			return;
		}

		(string? username, string? apiKey) = IoC.GetService<IE621ProfileService>().GetUser(ModuleType);
		if (username.IsBlank() || apiKey.IsBlank()) {
			AccountSyncError = "Missing login credentials.";
			RaiseChanged();
			return;
		}

		try {
			E621User? user = await userService.Api.GetUserAsync(username, apiKey);
			if (user == null) {
				AccountSyncError = "Unable to load account blacklist.";
				RaiseChanged();
				return;
			}

			ApplyAccountFromUser(user, notify: true, replace: true);
			AccountSyncError = null;
		} catch (Exception ex) {
			AccountSyncError = ex.Message;
			RaiseChanged();
		}
	}

	public async Task UploadAccountAsync() {
		EnsureLoaded();
		if (userService.LoggedInUser?.Name is not string username || username.IsBlank()) {
			return;
		}

		IsAccountUploading = true;
		RaiseChanged();
		try {
			string[] lines = [.. AccountGroup().Rules];
			bool ok = await userService.Api.UploadBlacklistTags(username, lines);
			AccountSyncError = ok ? null : "Failed to upload account blacklist.";
		} catch (Exception ex) {
			AccountSyncError = ex.Message;
		} finally {
			IsAccountUploading = false;
			RaiseChanged();
		}
	}

	public async Task UploadFollowAsync() {
		EnsureLoaded();
		if (userService.LoggedInUser?.Name is not string username || username.IsBlank()) {
			return;
		}

		try {
			string[] tags = [.. FollowGroup().Rules
				.SelectMany(r => r.Tags)
				.Select(t => t.Trim().ToLowerInvariant())
				.Where(t => t.Length > 0)
				.Distinct()];
			bool ok = await userService.Api.UploadFavoriteTags(username, tags);
			AccountSyncError = ok ? null : "Failed to upload followed tags.";
		} catch (Exception ex) {
			AccountSyncError = ex.Message;
		} finally {
			RaiseChanged();
		}
	}

	private void UserService_LoginChanged(E621User? user, E621Post? args) {
		if (!loaded && user == null) {
			return;
		}

		EnsureLoaded();
		ApplyAccountFromUser(user, notify: false, replace: false);
		ApplyFollowFromUser(user, notify: true, replace: false);
	}

	private void ApplyAccountFromUser(E621User? user, bool notify, bool replace = false) {
		TagBlockGroupState account = AccountGroup();
		if (user == null) {
			if (notify) {
				RaiseChanged();
			}

			return;
		}

		string[] serverRules = TagMatcher.SplitLines(user.BlacklistedTags);
		if (replace || account.Rules.Count == 0) {
			account.Rules = [.. serverRules];
		} else {
			HashSet<string> existing = new(account.Rules, StringComparer.OrdinalIgnoreCase);
			foreach (string line in serverRules) {
				if (existing.Add(line)) {
					account.Rules.Add(line);
				}
			}
		}

		AccountSyncError = null;
		saveDebounce.Schedule();
		if (notify) {
			RaiseChanged();
		}
	}

	private void ApplyFollowFromUser(E621User? user, bool notify, bool replace = false) {
		HighlightGroupState follow = FollowGroup();
		if (user == null) {
			if (notify) {
				RaiseChanged();
			}

			return;
		}

		string[] serverTags = SplitFavoriteTags(user.FavoriteTags);
		if (replace) {
			follow.Rules.Clear();
		}

		HashSet<string> existing = new(
			follow.Rules.SelectMany(r => r.Tags),
			StringComparer.OrdinalIgnoreCase);
		foreach (string tag in serverTags) {
			if (existing.Add(tag)) {
				follow.Rules.Add(new HighlightRuleState {
					Name = tag,
					Tags = [tag],
					Color = TagListDefaults.DefaultColor,
					Glyph = TagListDefaults.DefaultGlyph,
				});
			}
		}

		saveDebounce.Schedule();
		if (notify) {
			RaiseChanged();
		}
	}

	private static string[] SplitFavoriteTags(string? value) {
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
		void Invoke() => Changed?.Invoke(this, EventArgs.Empty);

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Invoke();
		} else {
			dispatcher.BeginInvoke(Invoke);
		}
	}
}
