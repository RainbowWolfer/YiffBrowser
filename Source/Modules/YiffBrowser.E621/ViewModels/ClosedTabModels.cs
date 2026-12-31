using DevExpress.Mvvm;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

internal sealed class ClosedTabRecord {
	public Guid Id { get; init; } = Guid.NewGuid();
	public string[] Tags { get; init; } = [];
	public int Page { get; init; } = 1;
	public string? PageCursor { get; init; }
	public PostTabKind Kind { get; init; } = PostTabKind.Search;
	public int? PoolId { get; init; }
	public int? SetId { get; init; }
	public int? RelationsRootPostId { get; init; }
	public string? CollectionId { get; init; }
	public string? CustomTitle { get; init; }
	public int[]? PinnedPostIds { get; init; }
	public string? GroupId { get; init; }

	public ClosedTabRecord() { }

	public ClosedTabRecord(PostTabItem tab) {
		Tags = tab.Tags ?? [];
		Page = Math.Max(1, tab.GetContentPage());
		PageCursor = Page > Services.E621API.MaxNumberedPages ? tab.GetPageCursor(Page) : null;
		Kind = tab.Kind;
		PoolId = tab.PoolId;
		SetId = tab.SetId;
		RelationsRootPostId = tab.RelationsRootPostId;
		CollectionId = tab.CollectionId;
		CustomTitle = tab.CustomTitle ?? tab.Title;
		PinnedPostIds = tab.PinnedPostIds.Count > 0 ? [.. tab.PinnedPostIds] : null;
		GroupId = tab.Group?.Id;
	}

	public ClosedTabRecord(string[] tags, int page) {
		Tags = tags ?? [];
		Page = Math.Max(1, page);
	}

	public string DisplayText {
		get {
			string tagsText = TagsDisplay;
			return Kind is PostTabKind.Relations or PostTabKind.Downloads or PostTabKind.Subscriptions
				? tagsText
				: LocalizationService.Instance.Format(LocKeys.E621_ClosedTabs_RecordWithPageFormat, tagsText, Page);
		}
	}

	public string TagsDisplay => Kind switch {
		PostTabKind.Pool when PoolId is int poolId => PostTabTitleHelper.ForPool(poolId),
		PostTabKind.Set when SetId is int setId => PostTabTitleHelper.ForSet(setId),
		PostTabKind.Relations when RelationsRootPostId is int rootId => PostTabTitleHelper.ForRelations(rootId),
		PostTabKind.Collection => PostTabTitleHelper.ForCollection(CustomTitle, PinnedPostIds),
		PostTabKind.Downloads => LocalizationService.Instance.GetString(LocKeys.E621_DownloadsLibrary_TabTitle),
		PostTabKind.Subscriptions => LocalizationService.Instance.GetString(LocKeys.E621_Subscriptions_TabTitle),
		_ => Tags.Length > 0 ? string.Join(" ", Tags) : LocalizationService.Instance.GetString(LocKeys.E621_ClosedTabs_EmptyTags),
	};

	public ClosedTabRecordState ToState() => new() {
		Id = Id,
		Tags = Tags,
		Page = Page,
		PageCursor = PageCursor,
		Kind = (int)Kind,
		PoolId = PoolId,
		SetId = SetId,
		RelationsRootPostId = RelationsRootPostId,
		CollectionId = CollectionId,
		CustomTitle = CustomTitle,
		PinnedPostIds = PinnedPostIds,
		GroupId = GroupId,
	};

	public static ClosedTabRecord FromState(ClosedTabRecordState state) => new() {
		Id = state.Id == Guid.Empty ? Guid.NewGuid() : state.Id,
		Tags = state.Tags ?? [],
		Page = Math.Max(1, state.Page),
		PageCursor = state.PageCursor,
		Kind = Enum.IsDefined(typeof(PostTabKind), state.Kind) ? (PostTabKind)state.Kind : PostTabKind.Search,
		PoolId = state.PoolId,
		SetId = state.SetId,
		RelationsRootPostId = state.RelationsRootPostId,
		CollectionId = state.CollectionId,
		CustomTitle = state.CustomTitle,
		PinnedPostIds = state.PinnedPostIds,
		GroupId = state.GroupId,
	};
}

internal sealed class ClosedTabBatch {
	public Guid Id { get; init; } = Guid.NewGuid();
	public List<ClosedTabRecord> Tabs { get; init; } = [];
	public DateTime ClosedAt { get; init; } = DateTime.Now;

	public string BatchHeader => Tabs.Count == 1
		? Tabs[0].DisplayText
		: LocalizationService.Instance.Format(LocKeys.E621_ClosedTabs_BatchCountFormat, Tabs.Count);

	public ClosedTabBatchState ToState() => new() {
		Id = Id,
		ClosedAt = ClosedAt,
		Tabs = Tabs.Select(t => t.ToState()).ToList(),
	};

	public static ClosedTabBatch FromState(ClosedTabBatchState state) => new() {
		Id = state.Id == Guid.Empty ? Guid.NewGuid() : state.Id,
		ClosedAt = state.ClosedAt == default ? DateTime.Now : state.ClosedAt,
		Tabs = (state.Tabs ?? []).Select(ClosedTabRecord.FromState).ToList(),
	};
}

/// <summary>One closed tab shown inside a batch row. A batch of one uses the same shape.</summary>
internal sealed class ClosedTabLink(ClosedTabBatch batch, ClosedTabRecord record, bool hasPrefix) : System.ComponentModel.INotifyPropertyChanged {
	public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

	public ClosedTabBatch Batch { get; } = batch;
	public ClosedTabRecord Record { get; } = record;
	public string Text => Record.DisplayText;
	public string Prefix => hasPrefix ? ", " : "";

	public void RefreshLocalization() => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Text)));
}

/// <summary>One row per close action on the View All Closed Tabs page.</summary>
internal sealed class ClosedTabGridRow : System.ComponentModel.INotifyPropertyChanged {
	public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

	public ClosedTabGridRow(ClosedTabBatch batch) {
		Batch = batch;
		Links = batch.Tabs.Select((record, index) => new ClosedTabLink(batch, record, index > 0)).ToList();
	}

	public ClosedTabBatch Batch { get; }
	public DateTime ClosedAt => Batch.ClosedAt;
	public IReadOnlyList<ClosedTabLink> Links { get; }
	public int Count => Batch.Tabs.Count;
	public string CountLabel => LocalizationService.Instance.Format(LocKeys.E621_Tabs_CountFormat, Count);
	public string Summary => string.Join(", ", Batch.Tabs.Select(tab => tab.DisplayText));

	public void RefreshLocalization() {
		PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CountLabel)));
		PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Summary)));
		foreach (ClosedTabLink link in Links) {
			link.RefreshLocalization();
		}
	}
}

/// <summary>Menu-bindable entry for hierarchical Recent Closed Tabs menus.</summary>
internal sealed class RecentClosedMenuEntry : BindableBase {
	public string Header {
		get => GetProperty(() => Header);
		set => SetProperty(() => Header, value);
	}

	public ICommand? Command {
		get => GetProperty(() => Command);
		set => SetProperty(() => Command, value);
	}

	public object? Parameter {
		get => GetProperty(() => Parameter);
		set => SetProperty(() => Parameter, value);
	}

	public bool IsSeparator {
		get => GetProperty(() => IsSeparator);
		set => SetProperty(() => IsSeparator, value);
	}

	public IconNameEnum Icon {
		get => GetProperty(() => Icon);
		set => SetProperty(() => Icon, value);
	}

	public ObservableCollection<RecentClosedMenuEntry> Children { get; } = [];
}
