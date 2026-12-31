using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsViewModel {
	public bool IsMultiSelecting {
		get => GetProperty(() => IsMultiSelecting);
		set {
			SetProperty(() => IsMultiSelecting, value);
			UpdateMultiSelectingText();
			foreach (PostCardControl item in Items) {
				item.IsSelected = false;
			}
			RaiseSelectionCommandsCanExecuteChanged();
		}
	}

	public string MultiSelectingText {
		get => GetProperty(() => MultiSelectingText);
		set => SetProperty(() => MultiSelectingText, value);
	}

	public ObservableCollection<CommonTagItem> CommonTags { get; } = [];

	public bool IsCommonTagsOpen {
		get => GetProperty(() => IsCommonTagsOpen);
		private set => SetProperty(() => IsCommonTagsOpen, value);
	}

	public bool HasCommonTags => CommonTags.Count > 0;

	public string CommonTagsSummary {
		get => GetProperty(() => CommonTagsSummary);
		private set => SetProperty(() => CommonTagsSummary, value);
	}

	private int lastCommonTagsPostCount;

	public DownloadMode DownloadMode {
		get => GetProperty(() => DownloadMode);
		set {
			if (SetProperty(() => DownloadMode, value)) {
				RaisePropertyChanged(() => DownloadOverlayTitle);
			}
		}
	}

	public DownloadConfigViewModel? DownloadConfig {
		get => GetProperty(() => DownloadConfig);
		set {
			DownloadConfig?.Dispose();
			SetProperty(() => DownloadConfig, value);
			value?.Initialize();
			if (value != null) {
				DownloadDialogRootService?.Object?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
			}
		}
	}

	private void SelectedItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) {
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}

	private void UpdateMultiSelectingText() {
		if (IsMultiSelecting) {
			MultiSelectingText = $"{Items.Count(x => x.IsSelected)}/{Items.Count}";
		} else {
			MultiSelectingText = string.Empty;
		}
	}

	private void RaiseSelectionCommandsCanExecuteChanged() {
		selectAllCommand?.RaiseCanExecuteChanged();
		toggleSelectionCommand?.RaiseCanExecuteChanged();
		clearSelectionCommand?.RaiseCanExecuteChanged();
		downloadPostCommand?.RaiseCanExecuteChanged();
		downloadSelectedCommand?.RaiseCanExecuteChanged();
		openSelectedInNewTabCommand?.RaiseCanExecuteChanged();
		openSelectedInBackgroundTabCommand?.RaiseCanExecuteChanged();
		showCommonTagsCommand?.RaiseCanExecuteChanged();
		downloadCurrentPageCommand?.RaiseCanExecuteChanged();
		selectPostCommand?.RaiseCanExecuteChanged();
		deselectPostCommand?.RaiseCanExecuteChanged();
		SelectionVersion++;
		SelectionChanged?.Invoke(this, EventArgs.Empty);
	}


	private DelegateCommand? selectAllCommand;
	public IDelegateCommand SelectAllCommand => selectAllCommand ??= new(SelectAll, CanSelectAll);
	private void SelectAll() {
		if (!CanSelectAll()) {
			return;
		}

		EnsureMultiSelectingWithoutClearing();
		foreach (PostCardControl item in Items) {
			item.IsSelected = true;
		}
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanSelectAll() => Items.IsNotEmpty();

	private DelegateCommand? toggleSelectionCommand;
	public IDelegateCommand ToggleSelectionCommand => toggleSelectionCommand ??= new(ToggleSelection, CanToggleSelection);
	private void ToggleSelection() {
		if (!CanToggleSelection()) {
			return;
		}

		EnsureMultiSelectingWithoutClearing();
		foreach (PostCardControl item in Items) {
			item.IsSelected = !item.IsSelected;
		}
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanToggleSelection() => IsMultiSelecting && Items.IsNotEmpty();

	private DelegateCommand? clearSelectionCommand;
	public IDelegateCommand ClearSelectionCommand => clearSelectionCommand ??= new(ClearSelection, CanClearSelection);
	private void ClearSelection() {
		if (!CanClearSelection()) {
			return;
		}

		foreach (PostCardControl item in Items) {
			item.IsSelected = false;
		}
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanClearSelection() => IsMultiSelecting && Items.Any(x => x.IsSelected);

	/// <summary>Turns on multi-select without wiping existing item selection flags.</summary>
	private void EnsureMultiSelectingWithoutClearing() {
		if (IsMultiSelecting) {
			return;
		}

		SetProperty(() => IsMultiSelecting, true);
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}

	private DelegateCommand<E621Post?>? openPostCommand;
	public IDelegateCommand OpenPostCommand => openPostCommand ??= new(OpenPost, CanOpenPost);
	private void OpenPost(E621Post? post) {
		if (CanOpenPost(post)) {
			ViewPostDetailDirect(post);
		}
	}
	private bool CanOpenPost(E621Post? post) => post != null;

	private DelegateCommand<E621Post?>? openPostInNewTabCommand;
	public IDelegateCommand OpenPostInNewTabCommand => openPostInNewTabCommand ??= new(post => OpenPostInNewTab(post, activate: true), CanOpenPost);

	private DelegateCommand<E621Post?>? openPostInBackgroundTabCommand;
	public IDelegateCommand OpenPostInBackgroundTabCommand => openPostInBackgroundTabCommand ??= new(post => OpenPostInNewTab(post, activate: false), CanOpenPost);

	internal void OpenPostInNewTab(E621Post? post, bool activate) {
		if (post != null && TabItem != null) {
			TabItem.ParentViewModel.OpenSinglePostInNewTab(post, TabItem, activate);
		}
	}

	private DelegateCommand? openSelectedInNewTabCommand;
	public IDelegateCommand OpenSelectedInNewTabCommand => openSelectedInNewTabCommand ??= new(() => OpenSelectedInNewTab(activate: true), CanDownloadSelected);

	private DelegateCommand? openSelectedInBackgroundTabCommand;
	public IDelegateCommand OpenSelectedInBackgroundTabCommand => openSelectedInBackgroundTabCommand ??= new(() => OpenSelectedInNewTab(activate: false), CanDownloadSelected);

	private void OpenSelectedInNewTab(bool activate) {
		E621Post[] selectedPosts = SelectedItems.Select(x => x.Post).DistinctBy(p => p.ID).ToArray();
		if (selectedPosts.Length > 0 && TabItem != null) {
			TabItem.ParentViewModel.OpenPinnedPostsInNewTab(selectedPosts, TabItem, activate);
		}
	}

	private DelegateCommand<PostCardControl?>? removeFromCollectionCommand;
	public IDelegateCommand RemoveFromCollectionCommand => removeFromCollectionCommand ??= new(RemoveFromCollection, CanRemoveFromCollection);
	private bool CanRemoveFromCollection(PostCardControl? card) => IsCollectionTab && card != null;
	private void RemoveFromCollection(PostCardControl? card) {
		if (!CanRemoveFromCollection(card) || TabItem == null) {
			return;
		}

		List<E621Post> targets = ResolveCardActionTargets(card!);
		int[] targetIds = targets.Select(p => p.ID).ToArray();

		if (IsLocalCollectionTab && TabItem.CollectionId is { } colId) {
			int removed = LocalCollectionService.Get(ModuleType).RemovePosts(colId, targetIds);
			if (removed > 0) {
				TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_RemovedFromCollectionToast, removed));
			}
			return;
		}

		if (IsAdHocPinnedTab) {
			HashSet<int> toRemove = [.. targetIds];
			int removed = TabItem.PinnedPostIds.RemoveAll(toRemove.Contains);
			if (removed > 0) {
				for (int i = TabItem.Posts.Count - 1; i >= 0; i--) {
					if (toRemove.Contains(TabItem.Posts[i].ID)) {
						TabItem.Posts.RemoveAt(i);
					}
				}
				SyncCardsWithTagLists();
				RaiseCollectionHeader();
				RaisePropertyChanged(() => IsEmptyResult);
				TabItem.ParentViewModel.ScheduleSessionSave();
				TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_RemovedPostsToast, removed));
			}
		}
	}

	internal List<E621Post> ResolveCardActionTargets(PostCardControl card) {
		if (card.IsSelected && SelectedItems.Count > 1) {
			return SelectedItems.Select(x => x.Post).DistinctBy(p => p.ID).ToList();
		}
		return [card.Post];
	}

	internal void AddPostsToCollection(IReadOnlyList<E621Post> posts, string collectionId) {
		if (posts.Count == 0 || string.IsNullOrWhiteSpace(collectionId)) {
			return;
		}

		LocalCollectionService service = LocalCollectionService.Get(ModuleType);
		LocalCollection? col = service.FindById(collectionId);
		if (col == null) {
			return;
		}

		int added = service.AddPosts(collectionId, posts.Select(p => p.ID));
		if (added > 0) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_AddedToCollectionToast, added, col.Name));
		} else {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_AlreadyInCollectionToast, col.Name));
		}
	}

	internal void CreateCollectionWithPosts(IReadOnlyList<E621Post> posts, string name) {
		LocalCollectionService service = LocalCollectionService.Get(ModuleType);
		LocalCollection created = service.Create(name, posts.Select(p => p.ID));
		TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_CreatedCollectionToast, created.Name, created.PostCount));
	}

	internal void SavePinnedTabAsCollection(string name) {
		if (TabItem == null || TabItem.PinnedPostIds.Count == 0) {
			return;
		}

		LocalCollectionService service = LocalCollectionService.Get(ModuleType);
		LocalCollection created = service.Create(name, TabItem.PinnedPostIds);
		TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_SavedCollectionToast, created.Name, created.PostCount));
	}

	internal bool ReorderCollectionPosts(IReadOnlyList<int> movingPostIds, int targetPostId, bool insertBefore) {
		if (!CanReorderCollectionCards || TabItem?.CollectionId is not { Length: > 0 } colId) {
			return false;
		}

		return LocalCollectionService.Get(ModuleType).ReorderPosts(colId, movingPostIds, targetPostId, insertBefore);
	}

	private DelegateCommand<PostCardControl?>? moveCollectionPostsToTopCommand;
	public IDelegateCommand MoveCollectionPostsToTopCommand => moveCollectionPostsToTopCommand ??= new(
		card => MoveCollectionPostsToBoundary(card, toStart: true),
		CanMoveCollectionPosts);

	private DelegateCommand<PostCardControl?>? moveCollectionPostsToBottomCommand;
	public IDelegateCommand MoveCollectionPostsToBottomCommand => moveCollectionPostsToBottomCommand ??= new(
		card => MoveCollectionPostsToBoundary(card, toStart: false),
		CanMoveCollectionPosts);

	private bool CanMoveCollectionPosts(PostCardControl? card) => CanReorderCollectionCards && card != null;

	private void MoveCollectionPostsToBoundary(PostCardControl? card, bool toStart) {
		if (!CanMoveCollectionPosts(card) || TabItem?.CollectionId is not { Length: > 0 } colId) {
			return;
		}

		List<E621Post> targets = ResolveCardActionTargets(card!);
		int[] targetIds = targets.Select(p => p.ID).Where(id => id > 0).ToArray();
		_ = LocalCollectionService.Get(ModuleType).MovePostsToBoundary(colId, targetIds, toStart);
	}

	internal void MovePostsToCollection(IReadOnlyList<E621Post> posts, string targetCollectionId) {
		if (!IsLocalCollectionTab
			|| TabItem?.CollectionId is not { Length: > 0 } sourceCollectionId
			|| posts.Count == 0
			|| string.IsNullOrWhiteSpace(targetCollectionId)
			|| string.Equals(sourceCollectionId, targetCollectionId, StringComparison.Ordinal)) {
			return;
		}

		LocalCollectionService service = LocalCollectionService.Get(ModuleType);
		LocalCollection? targetCol = service.FindById(targetCollectionId);
		if (targetCol == null) {
			return;
		}

		(int added, int removed) = service.MovePosts(sourceCollectionId, targetCollectionId, posts.Select(p => p.ID));
		if (removed > 0 || added > 0) {
			int movedCount = Math.Max(added, removed);
			TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_MovedToCollectionToast, movedCount, targetCol.Name));
		}
	}

	internal void MovePostsToNewCollection(IReadOnlyList<E621Post> posts, string name) {
		if (!IsLocalCollectionTab
			|| TabItem?.CollectionId is not { Length: > 0 } sourceCollectionId
			|| posts.Count == 0) {
			return;
		}

		LocalCollectionService service = LocalCollectionService.Get(ModuleType);
		int[] ids = posts.Select(p => p.ID).Where(id => id > 0).Distinct().ToArray();
		LocalCollection created = service.Create(name, ids);
		_ = service.RemovePosts(sourceCollectionId, ids);
		TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_MovedToCollectionToast, created.PostCount, created.Name));
	}

	private DelegateCommand? downloadCurrentCollectionCommand;
	public IDelegateCommand DownloadCurrentCollectionCommand => downloadCurrentCollectionCommand ??= new(
		() => {
			if (TabItem?.CollectionId is { Length: > 0 } colId) {
				_ = TabItem.ParentViewModel.DownloadLocalCollectionAsync(colId);
			}
		},
		() => IsLocalCollectionTab && !string.IsNullOrWhiteSpace(TabItem?.CollectionId));

	private DelegateCommand? bookmarkCurrentPoolCommand;
	public IDelegateCommand BookmarkCurrentPoolCommand => bookmarkCurrentPoolCommand ??= new(
		() => {
			if (IsPoolTab && TabItem?.PoolId is int poolId and > 0) {
				TabItem.ParentViewModel.AddOrFocusPoolBookmark(TabItem.Pool, poolId, CurrentPage);
			}
		},
		() => IsPoolTab && TabItem?.PoolId is > 0);

	private DelegateCommand<PostCardControl?>? removeFromSetCommand;
	public IDelegateCommand RemoveFromSetCommand => removeFromSetCommand ??= new(RemoveFromCurrentSet, CanRemoveFromCurrentSet);
	private bool CanRemoveFromCurrentSet(PostCardControl? card) => IsOwnedSetTab && card != null && TabItem?.SetId is > 0;
	private void RemoveFromCurrentSet(PostCardControl? card) {
		if (!CanRemoveFromCurrentSet(card) || TabItem?.SetId is not int setId) {
			return;
		}

		List<E621Post> targets = ResolveCardActionTargets(card!);
		string setDisplayName = TabItem.PostSet?.DisplayName ?? $"#{setId}";
		_ = PostCurationMenuBuilder.MutateSetWithToastAsync(
			UserPostSetsService.Get(ModuleType),
			setId,
			setDisplayName,
			targets,
			remove: true,
			msg => TabItem.ParentViewModel.ShowToast(msg));
	}

	private DelegateCommand<E621Post?>? downloadPostCommand;
	public IDelegateCommand DownloadPostCommand => downloadPostCommand ??= new(DownloadPost, CanDownloadPost);
	private void DownloadPost(E621Post? post) {
		if (post == null) {
			return;
		}

		string folder = appSettingsService.Model.DownloadFolderPath;
		if (folder.IsBlank()) {
			TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_SetDownloadFolderToast));
			OpenSettings();
			return;
		}

		string? subDirectory = DownloadGroupingHelper.ResolveSubDirectory(
			appSettingsService.Model,
			TabItem.Tags,
			post!);
		string site = E621API.GetHost(ModuleType);
		DownloadService.StartDownloads([new E621PostDownloadable(post!, site, subDirectory)], folder);
	}
	private bool CanDownloadPost(E621Post? post) => post?.File != null && post.File.URL.IsNotBlank();

	internal bool TryResolveDownloadedFilePath(E621Post? post, out string? filePath) {
		filePath = null;
		if (post == null) {
			return false;
		}

		if (post.IsLocalLibraryPost && !string.IsNullOrWhiteSpace(post.LocalFilePath) && System.IO.File.Exists(post.LocalFilePath)) {
			filePath = post.LocalFilePath;
			return true;
		}

		if (post.ID <= 0) {
			return false;
		}

		string site = !string.IsNullOrWhiteSpace(post.LocalSiteHost) ? post.LocalSiteHost! : E621API.GetHost(ModuleType);
		if (DownloadIndexService.IsDownloaded(site, post.ID.ToString(), out string? resolved)
			&& !string.IsNullOrWhiteSpace(resolved)
			&& System.IO.File.Exists(resolved)) {
			filePath = resolved;
			return true;
		}

		TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_DownloadedFileMissingToast));
		return false;
	}

	private DelegateCommand<E621Post?>? openDownloadedFileCommand;
	public IDelegateCommand OpenDownloadedFileCommand => openDownloadedFileCommand ??= new(OpenDownloadedFile, IsPostDownloaded);
	private void OpenDownloadedFile(E621Post? post) {
		if (TryResolveDownloadedFilePath(post, out string? path)) {
			ExplorerFileHelper.TryOpenFile(path);
		}
	}

	private DelegateCommand<E621Post?>? revealDownloadedFileCommand;
	public IDelegateCommand RevealDownloadedFileCommand => revealDownloadedFileCommand ??= new(RevealDownloadedFile, IsPostDownloaded);
	private void RevealDownloadedFile(E621Post? post) {
		if (TryResolveDownloadedFilePath(post, out string? path)) {
			ExplorerFileHelper.TryRevealInExplorer(path);
		}
	}

	private DelegateCommand<PostCardControl?>? selectPostCommand;
	public IDelegateCommand SelectPostCommand => selectPostCommand ??= new(SelectPost, CanSelectPost);
	private void SelectPost(PostCardControl? card) {
		if (!CanSelectPost(card)) {
			return;
		}

		EnsureMultiSelectingWithoutClearing();
		card!.IsSelected = true;
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanSelectPost(PostCardControl? card) => card != null && !card.IsSelected;

	private DelegateCommand<PostCardControl?>? deselectPostCommand;
	public IDelegateCommand DeselectPostCommand => deselectPostCommand ??= new(DeselectPost, CanDeselectPost);
	private void DeselectPost(PostCardControl? card) {
		if (!CanDeselectPost(card)) {
			return;
		}

		card!.IsSelected = false;
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}
	private bool CanDeselectPost(PostCardControl? card) => card != null && card.IsSelected;

	private DelegateCommand<E621Post?>? openPostInBrowserCommand;
	public IDelegateCommand OpenPostInBrowserCommand => openPostInBrowserCommand ??= new(OpenPostInBrowser, CanOpenPostInBrowser);
	private void OpenPostInBrowser(E621Post? post) {
		if (CanOpenPostInBrowser(post)) {
			post!.GetPostLink(ModuleType).OpenInBrowser();
		}
	}
	private bool CanOpenPostInBrowser(E621Post? post) => post != null;

	private DelegateCommand<E621Post?>? reverseSearchSauceNaoCommand;
	public IDelegateCommand ReverseSearchSauceNaoCommand => reverseSearchSauceNaoCommand ??= new(post => ExecuteReverseSearch(ReverseImageSearchEngine.SauceNao, post), CanReverseSearchPost);

	private DelegateCommand<E621Post?>? reverseSearchE621IqdbCommand;
	public IDelegateCommand ReverseSearchE621IqdbCommand => reverseSearchE621IqdbCommand ??= new(post => ExecuteReverseSearch(ReverseImageSearchEngine.E621Iqdb, post), CanReverseSearchPost);

	private DelegateCommand<E621Post?>? reverseSearchGoogleLensCommand;
	public IDelegateCommand ReverseSearchGoogleLensCommand => reverseSearchGoogleLensCommand ??= new(post => ExecuteReverseSearch(ReverseImageSearchEngine.GoogleLens, post), CanReverseSearchPost);

	private DelegateCommand<E621Post?>? reverseSearchYandexCommand;
	public IDelegateCommand ReverseSearchYandexCommand => reverseSearchYandexCommand ??= new(post => ExecuteReverseSearch(ReverseImageSearchEngine.Yandex, post), CanReverseSearchPost);

	private void ExecuteReverseSearch(ReverseImageSearchEngine engine, E621Post? post) =>
		ReverseImageSearchHelper.OpenInBrowser(engine, post, msg => TabItem?.ParentViewModel.ShowToast(msg));

	private static bool CanReverseSearchPost(E621Post? post) => ReverseImageSearchHelper.HasSearchableImageUrl(post);

	private DelegateCommand<E621Post?>? copyPostIdCommand;
	public IDelegateCommand CopyPostIdCommand => copyPostIdCommand ??= new(CopyPostId, CanCopyPostId);
	private void CopyPostId(E621Post? post) {
		if (CanCopyPostId(post)) {
			post!.ID.ToString().CopyToClipboard();
		}
	}
	private bool CanCopyPostId(E621Post? post) => post != null;

	private DelegateCommand<E621Post?>? copyPostLinkCommand;
	public IDelegateCommand CopyPostLinkCommand => copyPostLinkCommand ??= new(CopyPostLink, CanCopyPostLink);
	private void CopyPostLink(E621Post? post) {
		if (CanCopyPostLink(post)) {
			post!.GetPostLink(ModuleType).CopyToClipboard();
		}
	}
	private bool CanCopyPostLink(E621Post? post) => post != null;

	private AsyncCommand<E621Post?>? copyPostImageCommand;
	public ICommand CopyPostImageCommand => copyPostImageCommand ??= new AsyncCommand<E621Post?>(CopyPostImageAsync, p => p != null);
	private Task CopyPostImageAsync(E621Post? post) =>
		PostImageClipboardHelper.CopyPostImageAsync(post, msg => TabItem?.ParentViewModel.ShowToast(msg));

	private DelegateCommand<PostCardControl?>? toggleExemptPostCommand;
	public IDelegateCommand ToggleExemptPostCommand => toggleExemptPostCommand ??= new(ToggleExemptPost, c => c?.Post != null);
	private void ToggleExemptPost(PostCardControl? card) {
		if (card?.Post == null) {
			return;
		}

		List<E621Post> targets = ResolveCardActionTargets(card);
		if (targets.Count == 0) {
			return;
		}

		ExemptPostsService service = ExemptPostsService.Get(ModuleType);
		bool allExempt = targets.All(p => service.IsExempt(p.ID));
		LocalizationService loc = LocalizationService.Instance;

		if (allExempt) {
			int removed = service.UnexemptMany(targets.Select(p => p.ID));
			if (removed > 0) {
				TabItem?.ParentViewModel.ShowToast(removed == 1
					? loc.Format(LocKeys.E621_Posts_UnexemptedSingleToast, targets[0].ID)
					: loc.Format(LocKeys.E621_Posts_UnexemptedMultipleToast, removed));
			}
			return;
		}

		int added = service.ExemptMany(targets);
		if (targets.Count > 1 && IsMultiSelecting) {
			IsMultiSelecting = false;
		}
		if (added > 0) {
			TabItem?.ParentViewModel.ShowToast(added == 1
				? loc.Format(LocKeys.E621_Posts_ExemptedSingleToast, targets[0].ID)
				: loc.Format(LocKeys.E621_Posts_ExemptedMultipleToast, added));
		}
	}

	internal void ToggleExemptPostFromDetail(E621Post post) {
		if (post == null || post.ID <= 0) {
			return;
		}

		ExemptPostsService service = ExemptPostsService.Get(ModuleType);
		LocalizationService loc = LocalizationService.Instance;
		if (service.IsExempt(post.ID)) {
			service.Unexempt(post.ID);
			TabItem?.ParentViewModel.ShowToast(loc.Format(LocKeys.E621_Posts_UnexemptedSingleToast, post.ID));
		} else {
			service.Exempt(post);
			TabItem?.ParentViewModel.ShowToast(loc.Format(LocKeys.E621_Posts_ExemptedSingleToast, post.ID));
		}
	}

	private DelegateCommand<PostCardControl?>? toggleHidePostCommand;
	public IDelegateCommand ToggleHidePostCommand => toggleHidePostCommand ??= new(ToggleHidePost, c => c?.Post != null);
	private void ToggleHidePost(PostCardControl? card) {
		if (card?.Post == null) {
			return;
		}

		List<E621Post> targets = ResolveCardActionTargets(card);
		if (targets.Count == 0) {
			return;
		}

		HiddenPostsService service = HiddenPostsService.Get(ModuleType);
		bool allHidden = targets.All(p => service.IsHidden(p.ID));

		if (allHidden) {
			int unhidden = service.UnhideMany(targets.Select(p => p.ID));
			if (unhidden > 0) {
				LocalizationService loc = LocalizationService.Instance;
				TabItem?.ParentViewModel.ShowToast(unhidden == 1
					? loc.Format(LocKeys.E621_Posts_UnhiddenSingleToast, targets[0].ID)
					: loc.Format(LocKeys.E621_Posts_UnhiddenMultipleToast, unhidden));
			}
			return;
		}

		int hiddenCount = service.HideMany(targets);
		if (targets.Count > 1 && IsMultiSelecting) {
			IsMultiSelecting = false;
		}
		if (hiddenCount > 0) {
			LocalizationService loc = LocalizationService.Instance;
			TabItem?.ParentViewModel.ShowToast(hiddenCount == 1
				? loc.Format(LocKeys.E621_Posts_HiddenSingleToast, targets[0].ID)
				: loc.Format(LocKeys.E621_Posts_HiddenMultipleToast, hiddenCount));
		}
	}

	internal void ToggleHidePostFromDetail(E621Post post) {
		if (post == null || post.ID <= 0) {
			return;
		}

		HiddenPostsService service = HiddenPostsService.Get(ModuleType);
		if (service.IsHidden(post.ID)) {
			service.Unhide(post.ID);
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_UnhiddenSingleToast, post.ID));
			return;
		}

		bool bypassHidden = TabItem != null && HiddenPostsService.ShouldBypassHiddenFilter(TabItem.Kind, TabItem.Tags);
		E621Post? nextPost = null;
		if (!bypassHidden) {
			IList<E621Post> list = NavigationPosts;
			int idx = -1;
			for (int i = 0; i < list.Count; i++) {
				if (list[i].ID == post.ID) {
					idx = i;
					break;
				}
			}

			if (idx >= 0) {
				if (idx + 1 < list.Count) {
					nextPost = list[idx + 1];
				} else if (idx - 1 >= 0) {
					nextPost = list[idx - 1];
				}
			}
		}

		service.Hide(post);
		TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Posts_HiddenSingleToast, post.ID));

		if (!bypassHidden) {
			SyncCardsWithTagLists();
			if (nextPost != null && !service.IsHidden(nextPost.ID)) {
				ViewPostDetailDirect(nextPost);
			} else {
				QuitPostDetailView();
			}
		}
	}

	public bool IsPostSelected(E621Post? post) => FindCard(post)?.IsSelected == true;

	public void SetPostSelected(E621Post? post, bool selected) {
		if (FindCard(post) is not { } card) {
			return;
		}

		if (selected) {
			EnsureMultiSelectingWithoutClearing();
		}
		card.IsSelected = selected;
		UpdateMultiSelectingText();
		RaiseSelectionCommandsCanExecuteChanged();
	}

	private PostCardControl? FindCard(E621Post? post) => post == null ? null : Items.FirstOrDefault(x => x.Post.ID == post.ID);

	private DelegateCommand? downloadSelectedCommand;
	public IDelegateCommand DownloadSelectedCommand => downloadSelectedCommand ??= new(DownloadSelected, CanDownloadSelected);
	private void DownloadSelected() {
		if (CanDownloadSelected()) {
			DownloadMode = DownloadMode.DownloadSelected;
			DownloadConfig = new DownloadSelectedViewModel() {
				ParentViewModel = this,
				Tags = TabItem.Tags,
				AppSettingsDownloadFolder = appSettingsService.Model.DownloadFolderPath,
				Posts = [.. SelectedItems.Select(x => x.Post)],
			};
		}
	}
	private bool CanDownloadSelected() => SelectedItems.IsNotEmpty();

	private DelegateCommand? downloadCurrentPageCommand;
	public IDelegateCommand DownloadCurrentPageCommand => downloadCurrentPageCommand ??= new(DownloadCurrentPage, CanDownloadCurrentPage);
	private void DownloadCurrentPage() {
		if (CanDownloadCurrentPage()) {
			DownloadMode = DownloadMode.DownloadCurrentPage;
			DownloadConfig = new DownloadCurrentPageViewModel() {
				ParentViewModel = this,
				Tags = TabItem.Tags,
				AppSettingsDownloadFolder = appSettingsService.Model.DownloadFolderPath,
				Posts = [.. Items.Select(x => x.Post)],
			};
		}
	}
	private bool CanDownloadCurrentPage() => Items.IsNotEmpty();

	private DelegateCommand? customDownloadCommand;
	public IDelegateCommand CustomDownloadCommand => customDownloadCommand ??= new(CustomDownload, CanCustomDownload);
	private void CustomDownload() {
		if (CanCustomDownload()) {
			int pageLimit = ResolvePostsPerPage();
			bool limitMatchesLoadedTab = loadedPageLimit == pageLimit;
			DownloadMode = DownloadMode.CustomDownload;
			DownloadConfig = new CustomDownloadViewModel(TabItem.Api, pageLimit: pageLimit) {
				ParentViewModel = this,
				Tags = TabItem.Tags,
				AppSettingsDownloadFolder = appSettingsService.Model.DownloadFolderPath,
				CurrentPage = CurrentPage,
				MaxPage = limitMatchesLoadedTab ? MaxPage : 0,
				IsMaxPageKnown = limitMatchesLoadedTab && IsMaxPageKnown,
				PoolId = TabItem.PoolId,
				SetId = TabItem.SetId,
				OrderedPostIds = TabItem.Pool?.PostIDs?.ToArray()
					?? TabItem.PostSet?.PostIds?.ToArray()
					?? (TabItem.PinnedPostIds.Count > 0 ? TabItem.PinnedPostIds.ToArray() : null),
			};
		}
	}
	private bool CanCustomDownload() => true;

	private DelegateCommand? dismissDownloadCommand;
	public IDelegateCommand DismissDownloadCommand => dismissDownloadCommand ??= new(DismissDownload);
	public void DismissDownload() {
		DownloadMode = DownloadMode.None;
		DownloadConfig = null;
		IsCommonTagsOpen = false;
	}

	private DelegateCommand? showCommonTagsCommand;
	public IDelegateCommand ShowCommonTagsCommand => showCommonTagsCommand ??= new(ShowCommonTags, CanShowCommonTags);
	private bool CanShowCommonTags() => SelectedItems.Count >= 1;
	private void ShowCommonTags() {
		E621Post[] selectedPosts = SelectedItems.Select(x => x.Post).DistinctBy(p => p.ID).ToArray();
		if (selectedPosts.Length == 0) {
			return;
		}

		CommonTags.Clear();
		foreach (CommonTagItem item in CommonTagsHelper.ComputeCommonTags(selectedPosts)) {
			CommonTags.Add(item);
		}

		lastCommonTagsPostCount = selectedPosts.Length;
		CommonTagsSummary = LocalizationService.Instance.Format(LocKeys.E621_CommonTags_SummaryFormat, CommonTags.Count, selectedPosts.Length);
		RaisePropertyChanged(() => HasCommonTags);
		searchCommonTagsCommand?.RaiseCanExecuteChanged();
		copyCommonTagsCommand?.RaiseCanExecuteChanged();
		IsCommonTagsOpen = true;
	}

	private DelegateCommand? closeCommonTagsCommand;
	public ICommand CloseCommonTagsCommand => closeCommonTagsCommand ??= new DelegateCommand(() => IsCommonTagsOpen = false);

	private DelegateCommand? selectAllCommonTagsCommand;
	public ICommand SelectAllCommonTagsCommand => selectAllCommonTagsCommand ??= new DelegateCommand(() => {
		foreach (CommonTagItem item in CommonTags) {
			item.IsSelected = true;
		}
	});

	private DelegateCommand? clearCommonTagsSelectionCommand;
	public ICommand ClearCommonTagsSelectionCommand => clearCommonTagsSelectionCommand ??= new DelegateCommand(() => {
		foreach (CommonTagItem item in CommonTags) {
			item.IsSelected = false;
		}
	});

	private DelegateCommand? copyCommonTagsCommand;
	public IDelegateCommand CopyCommonTagsCommand => copyCommonTagsCommand ??= new(CopyCommonTags, () => CommonTags.Count > 0);
	private void CopyCommonTags() {
		string[] tags = GetActiveCommonTagNames();
		if (tags.Length == 0) {
			return;
		}
		string.Join(" ", tags).CopyToClipboard();
		TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_CommonTags_CopiedToast, tags.Length));
	}

	private DelegateCommand? searchCommonTagsCommand;
	public IDelegateCommand SearchCommonTagsCommand => searchCommonTagsCommand ??= new(SearchCommonTags, () => CommonTags.Count > 0);
	private void SearchCommonTags() {
		string[] tags = GetActiveCommonTagNames();
		if (tags.Length == 0) {
			return;
		}
		IsCommonTagsOpen = false;
		TabItem?.ParentViewModel.SearchSubmit(tags);
	}

	private string[] GetActiveCommonTagNames() {
		string[] selected = CommonTags.Where(t => t.IsSelected).Select(t => t.Name).ToArray();
		return selected.Length > 0 ? selected : CommonTags.Select(t => t.Name).ToArray();
	}
}
