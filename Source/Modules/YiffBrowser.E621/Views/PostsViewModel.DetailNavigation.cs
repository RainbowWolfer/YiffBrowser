using DevExpress.Mvvm;
using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsViewModel {
	public E621Post? CurrentPost {
		get => GetProperty(() => CurrentPost);
		set {
			E621Post? previous = GetProperty(() => CurrentPost);
			if (previous != null && (value == null || value.ID != previous.ID)) {
				tagLists?.Hide(previous.ID);
			}
			if (value != null && (previous == null || previous.ID != value.ID)) {
				tagLists?.Hide(value.ID);
			}

			SetProperty(() => CurrentPost, value);
			if (value != null) {
				SessionStatsService.Instance.RecordPostViewed(value, ModuleType);
			}
			RaisePropertyChanged(() => CurrentHasPost);
			detailVideoPlaying = false;
			SyncTabDetailIndicator();
			CurrentPostChanged?.Invoke(this, value);
			if (!isRestoringDetailSession && previous?.ID != value?.ID) {
				TabItem?.ParentViewModel.ScheduleSessionSave();
			}
		}
	}

	private bool detailVideoPlaying;
	private bool isRestoringDetailSession;
	private bool hasCompletedInitialLoad;
	private PostDetailViewModel? detailViewModel;
	private PostDetailSessionState? pendingDetailRestore;

	internal void AttachDetailViewModel(PostDetailViewModel vm) {
		detailViewModel = vm;
		if (pendingDetailRestore != null) {
			vm.SetPendingRestoreSession(pendingDetailRestore);
		}
	}

	internal void DetachDetailViewModel(PostDetailViewModel vm) {
		if (ReferenceEquals(detailViewModel, vm)) {
			detailViewModel = null;
		}
	}

	internal void SetDetailVideoPlaying(bool playing) {
		if (CurrentPost?.GetFileType().IsVideo() != true) {
			playing = false;
		}
		if (detailVideoPlaying == playing) {
			return;
		}
		detailVideoPlaying = playing;
		SyncTabDetailIndicator();
	}

	private void SyncTabDetailIndicator() => TabItem?.UpdateDetailIndicator(CurrentPost, detailVideoPlaying);

	public E621Post? LastViewedPost {
		get => GetProperty(() => LastViewedPost);
		set => SetProperty(() => LastViewedPost, value);
	}

	public bool CurrentHasPost => CurrentPost != null;

	private DelegateCommand<E621Post?>? viewPostDetailCommand;
	public ICommand ViewPostDetailCommand => viewPostDetailCommand ??= new DelegateCommand<E621Post?>(ViewPostDetail);
	private DelegateCommand<E621Post?>? viewPostDetailCommandDirect;
	public ICommand ViewPostDetailCommandDirect => viewPostDetailCommandDirect ??= new DelegateCommand<E621Post?>(ViewPostDetailDirect);

	private void ViewPostDetail(E621Post? post) {
		if (IsMultiSelecting) {
			return;
		}
		ViewPostDetailDirect(post);
	}

	private void ViewPostDetailDirect(E621Post? post) {
		LastViewedPost = post;
		CurrentPost = post;
		NotifyPostOpenedForSubscriptions(post);
	}

	public int CommentsTabRequestVersion { get; private set; }

	public void OpenPostComments(E621Post post) {
		CommentsTabRequestVersion++;
		RaisePropertyChanged(nameof(CommentsTabRequestVersion));
		ViewPostDetailDirect(post);
	}

	private DelegateCommand? quitPostDetailViewCommand;
	public ICommand QuitPostDetailViewCommand => quitPostDetailViewCommand ??= new DelegateCommand(QuitPostDetailView);
	public void QuitPostDetailView() {
		E621Post? leaving = CurrentPost;
		CurrentPost = null;
		ScheduleRestoreGridFocusAfterDetailExit(leaving);
	}

	private void ScheduleRestoreGridFocusAfterDetailExit(E621Post? leaving) {
		if (DispatcherService?.Dispatcher is not { } dispatcher) {
			return;
		}

		void ApplyFocus(bool bringIntoView, bool guardExistingInput) {
			if (disposed || CurrentPost != null || PostsListBoxService?.Object is not { } listBox) {
				return;
			}
			if (guardExistingInput
				&& (ShortcutInputGuard.IsTextInputElement(Keyboard.FocusedElement as DependencyObject)
					|| LeftHandNavigationHelper.FindOpenContextMenu() != null)) {
				return;
			}

			YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(
				Window.GetWindow(listBox),
				reclaimFromOwnedWindow: true);

			if (listBox.IsVisible) {
				listBox.UpdateLayout();
			}

			PostCardControl? item = FindCard(leaving);
			if (item != null) {
				listBox.SetKeyboardCursorToItem(item, bringIntoView: bringIntoView, focusContainer: true);
			} else if (!listBox.EnsureKeyboardCursor(bringIntoView: false, focusContainer: true) && listBox.IsVisible) {
				listBox.Focusable = true;
				listBox.Focus();
				Keyboard.Focus(listBox);
			}
		}

		_ = dispatcher.BeginInvoke(() => ApplyFocus(bringIntoView: true, guardExistingInput: false), DispatcherPriority.Loaded);
		_ = dispatcher.BeginInvoke(() => ApplyFocus(bringIntoView: false, guardExistingInput: true), DispatcherPriority.Input);
	}

	internal PostCardControl? GetFocusedPostCard() {
		if (PostsListBoxService?.Object is not { } listBox) {
			return null;
		}
		if (listBox.GetKeyboardCursorItem() is PostCardControl current) {
			return current;
		}
		if (listBox.EnsureKeyboardCursor(bringIntoView: true, focusContainer: true)
			&& listBox.GetKeyboardCursorItem() is PostCardControl ensured) {
			return ensured;
		}
		return null;
	}

	internal bool TryAdvanceFromBottomByKeyboard(PostCardListBox listBox) {
		if (!IsInfiniteScrollMode) {
			return false;
		}

		if (listBox.ScrollViewer is { } sv) {
			LeftHandNavigationHelper.ScrollBy(sv, 0, LeftHandNavigationHelper.DirectionalScrollStep);
		}

		if (!HasMorePagesToAppend && !LastAppendFailed) {
			return false;
		}

		if (!IsInfiniteBatchPaused && !LastAppendFailed) {
			if (!IsAppendingPosts) {
				_ = AppendNextPageAsync(manualTrigger: false, advanceKeyboardCursorOnComplete: true);
			}
			return true;
		}

		if (ShowInfiniteScrollFooter) {
			IsFooterKeyboardFocused = true;
			if (listBox.ScrollViewer is { } viewer) {
				LeftHandNavigationHelper.ScrollToBottom(viewer);
			}
			return true;
		}

		return false;
	}

	internal bool TryStepUpFromFooterByKeyboard(PostCardListBox listBox) {
		if (!IsFooterKeyboardFocused) {
			return false;
		}
		IsFooterKeyboardFocused = false;
		if (listBox.KeyboardCursorIndex >= 0 && listBox.KeyboardCursorIndex < listBox.Items.Count) {
			listBox.SetKeyboardCursorIndex(listBox.KeyboardCursorIndex, bringIntoView: true, focusContainer: true);
		} else if (listBox.Items.Count > 0) {
			listBox.SetKeyboardCursorIndex(listBox.Items.Count - 1, bringIntoView: true, focusContainer: true);
		}
		return true;
	}

	internal bool OpenFocusedPost() {
		if (IsFooterKeyboardFocused && CanClickInfiniteScrollFooter) {
			_ = AppendNextPageAsync(manualTrigger: true, advanceKeyboardCursorOnComplete: true);
			return true;
		}
		if (GetFocusedPostCard() is { Post: { } post }) {
			ViewPostDetailDirect(post);
			return true;
		}
		return false;
	}

	internal bool ToggleSelectFocusedCard() {
		if (GetFocusedPostCard() is not { } card) {
			return false;
		}
		if (!IsMultiSelecting) {
			IsMultiSelecting = true;
		}
		card.IsSelected = !card.IsSelected;
		return true;
	}

	internal bool DownloadFocusedOrSelected() {
		if (IsMultiSelecting && SelectedItems.Count > 0 && CanDownloadSelected()) {
			DownloadSelected();
			return true;
		}
		if (GetFocusedPostCard() is { Post: { } post } && DownloadPostCommand.CanExecute(post)) {
			DownloadPostCommand.Execute(post);
			return true;
		}
		return false;
	}

	internal bool CopyFocusedPostLink() {
		if (GetFocusedPostCard() is { Post: { } post } && CopyPostLinkCommand.CanExecute(post)) {
			CopyPostLinkCommand.Execute(post);
			return true;
		}
		return false;
	}

	internal bool CopyFocusedPostImage() {
		if (GetFocusedPostCard() is { Post: { } post } && CopyPostImageCommand.CanExecute(post)) {
			CopyPostImageCommand.Execute(post);
			return true;
		}
		return false;
	}

	internal bool OpenFocusedPostInBrowser() {
		if (GetFocusedPostCard() is { Post: { } post } && OpenPostInBrowserCommand.CanExecute(post)) {
			OpenPostInBrowserCommand.Execute(post);
			return true;
		}
		return false;
	}

	internal bool OpenJumpPagePopup() {
		if (PaginationButtonPopupService?.Object is { } popup) {
			if (popup.SourceButton is { IsVisible: false } hiddenButton && Window.GetWindow(hiddenButton) is { } hostWin) {
				popup.PlacementTarget = hostWin;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
				popup.HorizontalOffset = Math.Max(16, (hostWin.ActualWidth - 420) * 0.5);
				popup.VerticalOffset = 24;
			} else if (popup.SourceButton != null) {
				popup.PlacementTarget = popup.SourceButton;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
				popup.VerticalOffset = 8;
			}
			popup.Show();
			return true;
		}
		return false;
	}

	internal bool OpenQuickFilterPopup() {
		if (QuickFilterButtonPopupService?.Object is { } popup) {
			if (popup.SourceButton is { IsVisible: false } hiddenButton && Window.GetWindow(hiddenButton) is { } hostWin) {
				popup.PlacementTarget = hostWin;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Relative;
				popup.HorizontalOffset = Math.Max(16, (hostWin.ActualWidth - 310) * 0.5);
				popup.VerticalOffset = 24;
			} else if (popup.SourceButton != null) {
				popup.PlacementTarget = popup.SourceButton;
				popup.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
				popup.VerticalOffset = 8;
			}
			popup.Show();
			return true;
		}
		return false;
	}

	internal bool TryDismissOverlay() {
		if (IsCommonTagsOpen) {
			IsCommonTagsOpen = false;
			return true;
		}
		if (DownloadMode != DownloadMode.None) {
			DismissDownloadCommand.Execute(null);
			return true;
		}
		if (QuickFilterButtonPopupService?.Object is { IsOpen: true } quickFilterPopup) {
			quickFilterPopup.Hide();
			return true;
		}
		if (PaginationButtonPopupService?.Object is { IsOpen: true } popup) {
			popup.Hide();
			return true;
		}
		return false;
	}


	internal IList<E621Post> NavigationPosts => VisiblePosts.Count > 0 ? VisiblePosts : TabItem.Posts;

	private DelegateCommand? nextPostCommand;
	public IDelegateCommand NextPostCommand => nextPostCommand ??= new(NextPost, CanNextPost);
	public void NextPost() {
		if (!CanNextPost()) {
			return;
		}
		IList<E621Post> list = NavigationPosts;
		if (list.Count == 0) {
			return;
		}

		int index = -1;
		for (int i = 0; i < list.Count; i++) {
			if (list[i].ID == CurrentPost.ID) {
				index = i;
				break;
			}
		}
		int targetIndex = index + 1;
		if (targetIndex >= list.Count) {
			if (IsInfiniteScrollMode) {
				if (HasMorePagesToAppend) {
					_ = AdvanceToNextPostAcrossPageBoundaryAsync(CurrentPost.ID);
				} else if (!IsAppendingPosts) {
					TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_EndOfPosts));
				}
				return;
			}
			targetIndex = 0;
		}

		ViewPostDetailDirect(list[targetIndex]);
	}

	private async Task AdvanceToNextPostAcrossPageBoundaryAsync(int triggerPostId) {
		if (IsAppendingPosts) {
			return;
		}
		bool appended = await AppendNextPageAsync(manualTrigger: true);
		if (disposed || CurrentPost?.ID != triggerPostId) {
			return;
		}

		IList<E621Post> updated = NavigationPosts;
		int idx = -1;
		for (int i = 0; i < updated.Count; i++) {
			if (updated[i].ID == triggerPostId) {
				idx = i;
				break;
			}
		}

		if (appended && idx >= 0 && idx + 1 < updated.Count) {
			ViewPostDetailDirect(updated[idx + 1]);
		} else if (!HasMorePagesToAppend) {
			TabItem?.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_Posts_EndOfPosts));
		}
	}
	[MemberNotNullWhen(true, nameof(CurrentPost))]
	private bool CanNextPost() => CurrentPost != null && NavigationPosts.Count > 0;


	private DelegateCommand? previousPostCommand;
	public IDelegateCommand PreviousPostCommand => previousPostCommand ??= new(PreviousPost, CanPreviousPost);
	public void PreviousPost() {
		if (!CanPreviousPost()) {
			return;
		}
		IList<E621Post> list = NavigationPosts;
		if (list.Count == 0) {
			return;
		}

		int index = -1;
		for (int i = 0; i < list.Count; i++) {
			if (list[i].ID == CurrentPost.ID) {
				index = i;
				break;
			}
		}
		int targetIndex = index - 1;
		if (targetIndex < 0) {
			if (IsInfiniteScrollMode) {
				return;
			}
			targetIndex = list.Count - 1;
		}

		ViewPostDetailDirect(list[targetIndex]);
	}
	[MemberNotNullWhen(true, nameof(CurrentPost))]
	private bool CanPreviousPost() => CurrentPost != null && NavigationPosts.Count > 0;




	private DelegateCommand? locateLastViewedCommand;
	public IDelegateCommand LocateLastViewedCommand => locateLastViewedCommand ??= new(LocateLastViewed, CanLocateLastViewed);
	private void LocateLastViewed() {
		if (CanLocateLastViewed()) {
			if (Items.FirstOrDefault(x => x.Post.ID == LastViewedPost.ID) is { } found) {
				PostsListBoxService?.Object?.SetKeyboardCursorToItem(found, bringIntoView: true, focusContainer: true);
			}
		}
	}
	[MemberNotNullWhen(true, nameof(LastViewedPost))]
	private bool CanLocateLastViewed() => LastViewedPost != null;

	private DelegateCommand? openLastViewedPostCommand;
	public IDelegateCommand OpenLastViewedPostCommand => openLastViewedPostCommand ??= new(OpenLastViewedPost, CanOpenLastViewedPost);
	private void OpenLastViewedPost() {
		if (CanOpenLastViewedPost()) {
			ViewPostDetailDirect(LastViewedPost);
		}
	}
	[MemberNotNullWhen(true, nameof(LastViewedPost))]
	private bool CanOpenLastViewedPost() => LastViewedPost != null;
}
