using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal class BookmarkNode : BindableBase {
	public BookmarkNode() {
		Children.CollectionChanged += OnChildrenCollectionChanged;
	}

	private void OnChildrenCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
		RefreshFolderUnreadRollup();

	public BookmarkNode? Parent { get; set; }

	public ObservableCollection<BookmarkNode> Children { get; } = [];

	public string Name {
		get => GetProperty(() => Name);
		set {
			SetProperty(() => Name, value);
			RaisePropertyChanged(() => DisplayText);
		}
	}

	/// <summary>Null (when <see cref="PoolId"/> is also null) means folder; non-null means a saved search tab.</summary>
	public string[]? Tags {
		get => GetProperty(() => Tags);
		set {
			SetProperty(() => Tags, value);
			RaisePropertyChanged(() => IsFolder);
			RaisePropertyChanged(() => IsBookmark);
			RaisePropertyChanged(() => IsSearchBookmark);
			RaisePropertyChanged(() => DisplayText);
		}
	}

	public int? PoolId {
		get => GetProperty(() => PoolId);
		set {
			SetProperty(() => PoolId, value);
			RaisePropertyChanged(() => IsPoolBookmark);
			RaisePropertyChanged(() => IsSearchBookmark);
			RaisePropertyChanged(() => IsFolder);
			RaisePropertyChanged(() => IsBookmark);
			RaisePropertyChanged(() => DisplayText);
		}
	}

	public int Page {
		get => GetProperty(() => Page);
		set {
			SetProperty(() => Page, Math.Max(1, value));
			RaisePropertyChanged(() => DisplayText);
		}
	}

	public int? LastSeenMaxPostId {
		get => GetProperty(() => LastSeenMaxPostId);
		set => SetProperty(() => LastSeenMaxPostId, value);
	}

	public int? LastSeenPostCount {
		get => GetProperty(() => LastSeenPostCount);
		set => SetProperty(() => LastSeenPostCount, value);
	}

	public int UnreadNewCount {
		get => GetProperty(() => UnreadNewCount);
		set {
			int clamped = Math.Max(0, value);
			if (SetProperty(() => UnreadNewCount, clamped)) {
				RaisePropertyChanged(() => EffectiveUnreadCount);
				RaisePropertyChanged(() => HasUnreadNewPosts);
				RaisePropertyChanged(() => UnreadBadgeText);
				Parent?.RefreshFolderUnreadRollup();
			}
		}
	}

	public bool IsPoolBookmark => PoolId is > 0;
	public bool IsFolder => !IsPoolBookmark && Tags == null;
	public bool IsBookmark => IsPoolBookmark || Tags != null;
	public bool IsSearchBookmark => !IsPoolBookmark && Tags != null;

	public int FolderUnreadCount => IsFolder
		? Children.Sum(static c => c.EffectiveUnreadCount)
		: 0;

	public int EffectiveUnreadCount => IsFolder ? FolderUnreadCount : UnreadNewCount;
	public bool HasUnreadNewPosts => EffectiveUnreadCount > 0;
	public string UnreadBadgeText {
		get {
			int count = EffectiveUnreadCount;
			if (count <= 0) {
				return string.Empty;
			}
			return count > 99 ? "+99" : $"+{count}";
		}
	}

	public void RefreshFolderUnreadRollup() {
		RaisePropertyChanged(() => FolderUnreadCount);
		RaisePropertyChanged(() => EffectiveUnreadCount);
		RaisePropertyChanged(() => HasUnreadNewPosts);
		RaisePropertyChanged(() => UnreadBadgeText);
		Parent?.RefreshFolderUnreadRollup();
	}

	public string DisplayText {
		get {
			if (IsFolder) {
				return Name;
			}

			LocalizationService loc = LocalizationService.Instance;
			if (IsPoolBookmark) {
				string poolTitle = Name.IsNotBlank() ? Name : $"Pool #{PoolId}";
				return Page > 1
					? loc.Format(LocKeys.E621_ClosedTabs_RecordWithPageFormat, poolTitle, Page)
					: poolTitle;
			}

			string tags = Tags is { Length: > 0 } ? string.Join(" ", Tags) : loc.GetString(LocKeys.E621_ClosedTabs_EmptyTags);
			return loc.Format(LocKeys.E621_ClosedTabs_RecordWithPageFormat, tags, Page);
		}
	}

	public void RefreshLocalization() {
		RaisePropertyChanged(() => DisplayText);
		foreach (BookmarkNode child in Children) {
			child.RefreshLocalization();
		}
	}

	public bool IsRenamePopupOpen {
		get => GetProperty(() => IsRenamePopupOpen);
		set => SetProperty(() => IsRenamePopupOpen, value);
	}

	public bool IsEditPopupOpen {
		get => GetProperty(() => IsEditPopupOpen);
		set => SetProperty(() => IsEditPopupOpen, value);
	}

	public string DraftName {
		get => GetProperty(() => DraftName);
		set => SetProperty(() => DraftName, value);
	}

	public string DraftTagsText {
		get => GetProperty(() => DraftTagsText);
		set => SetProperty(() => DraftTagsText, value);
	}

	public int DraftPage {
		get => GetProperty(() => DraftPage);
		set => SetProperty(() => DraftPage, Math.Max(1, value));
	}

	public static BookmarkNode CreateFolder(string name, BookmarkNode? parent = null) => new() {
		Name = name,
		Tags = null,
		PoolId = null,
		Page = 1,
		Parent = parent,
	};

	public static BookmarkNode CreateBookmark(
		string[] tags,
		int page,
		string? name = null,
		BookmarkNode? parent = null,
		int? lastSeenMaxPostId = null) {
		string[] safeTags = tags ?? [];
		return new BookmarkNode {
			Name = name ?? (safeTags.Length > 0 ? string.Join(" ", safeTags) : LocalizationService.Instance.GetString(LocKeys.E621_Bookmarks_BookmarkFallback)),
			Tags = safeTags,
			PoolId = null,
			Page = Math.Max(1, page),
			LastSeenMaxPostId = lastSeenMaxPostId is > 0 ? lastSeenMaxPostId : null,
			Parent = parent,
		};
	}

	public static BookmarkNode CreatePoolBookmark(
		int poolId,
		string? poolName,
		int page = 1,
		int? lastSeenPostCount = null,
		int? lastSeenMaxPostId = null,
		BookmarkNode? parent = null) {
		string cleanName = poolName.IsNotBlank()
			? poolName!.Replace('_', ' ').Trim()
			: $"Pool #{poolId}";
		return new BookmarkNode {
			Name = cleanName,
			Tags = null,
			PoolId = poolId,
			Page = Math.Max(1, page),
			LastSeenPostCount = lastSeenPostCount is >= 0 ? lastSeenPostCount : null,
			LastSeenMaxPostId = lastSeenMaxPostId is > 0 ? lastSeenMaxPostId : null,
			Parent = parent,
		};
	}

	public BookmarkNodeState ToState() => new() {
		Name = Name,
		Tags = Tags,
		PoolId = PoolId,
		Page = Page,
		LastSeenMaxPostId = LastSeenMaxPostId,
		LastSeenPostCount = LastSeenPostCount,
		UnreadNewCount = IsBookmark ? UnreadNewCount : 0,
		Children = Children.Select(static c => c.ToState()).ToList(),
	};

	public static BookmarkNode FromState(BookmarkNodeState state, BookmarkNode? parent = null) {
		bool isPool = state.PoolId is > 0;
		string fallbackName = isPool
			? $"Pool #{state.PoolId}"
			: state.Tags is { Length: > 0 }
				? string.Join(" ", state.Tags)
				: LocalizationService.Instance.GetString(LocKeys.E621_Bookmarks_FolderFallback);

		BookmarkNode node = new() {
			Name = state.Name.IsNotBlank() ? state.Name : fallbackName,
			Tags = isPool ? null : state.Tags,
			PoolId = isPool ? state.PoolId : null,
			Page = Math.Max(1, state.Page),
			LastSeenMaxPostId = state.LastSeenMaxPostId is > 0 ? state.LastSeenMaxPostId : null,
			LastSeenPostCount = state.LastSeenPostCount is >= 0 ? state.LastSeenPostCount : null,
			UnreadNewCount = (isPool || state.Tags != null) ? Math.Max(0, state.UnreadNewCount) : 0,
			Parent = parent,
		};
		foreach (BookmarkNodeState child in state.Children ?? []) {
			node.Children.Add(FromState(child, node));
		}
		node.RefreshFolderUnreadRollup();
		return node;
	}
}
