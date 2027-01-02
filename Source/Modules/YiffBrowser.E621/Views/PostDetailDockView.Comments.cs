using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

public partial class PostDetailDockView : UserControl, INotifyPropertyChanged {
	public bool HasComments => Comments.Count > 0;
	public bool IsCommentsEmpty => !LoadingStatus.ShowLoading && Comments.Count == 0 && string.IsNullOrEmpty(LoadingStatus.ErrorMessage);
	public int DisplayCommentCount => Math.Max(Post?.CommentCount ?? 0, Comments.Count);
	public bool HasDisplayCommentCount => DisplayCommentCount > 0;
	public bool IsLoggedIn => ModuleType is ModuleType moduleType && E621UserService.GetUserService(moduleType).LoggedInUser != null;
	public bool HasMoreComments { get; private set; }
	public bool IsLoadingComments => isLoadingComments;
	public bool IsNotLoadingComments => !isLoadingComments;
	public bool IsLoadingMoreComments => isLoadingMoreComments;
	public bool IsNotLoadingMoreComments => !isLoadingMoreComments;
	public string LoadMoreCommentsText {
		get {
			if (isLoadingMoreComments) {
				return LocalizationService.Instance.GetString(LocKeys.E621_DockView_LoadingMoreComments);
			}
			if (lastCommentLoadMoreFailed) {
				return LocalizationService.Instance.GetString(LocKeys.E621_DockView_LoadMoreCommentsRetry);
			}
			return LocalizationService.Instance.GetString(LocKeys.E621_DockView_LoadMoreComments);
		}
	}

	public static ListPaginationMode EffectiveCommentsPaginationMode =>
		AppSettingsService.Instance?.Model.CommentsPaginationMode ?? ListPaginationMode.Paginator;

	public static int EffectiveCommentPageSize =>
		AppSettingsModel.NormalizeCommentsPerPage(AppSettingsService.Instance?.Model.CommentsPerPage ?? AppSettingsModel.DefaultCommentsPerPage);

	public bool IsCommentsPaginatorMode => EffectiveCommentsPaginationMode == ListPaginationMode.Paginator;
	public bool IsCommentsInfiniteScrollMode => EffectiveCommentsPaginationMode == ListPaginationMode.InfiniteScroll;

	public int CommentsCurrentPage => Math.Max(1, commentsCurrentPage);

	public int CommentsMaxPage => CalculateCommentsMaxPage(
		Post?.CommentCount ?? 0,
		loadedCommentPageSize > 0 ? loadedCommentPageSize : EffectiveCommentPageSize,
		CommentsCurrentPage,
		knownExactMaxCommentsPage,
		lastCommentsBatchWasFull);

	public double CommentsMaxPageDouble => Math.Max(1, CommentsMaxPage);

	public int CommentsPaginatorIndex {
		get => CommentsCurrentPage;
		set {
			int clamped = Math.Clamp(value, 1, Math.Max(1, CommentsMaxPage));
			if (commentsCurrentPage != clamped) {
				commentsCurrentPage = clamped;
				commentsJumpInputPage = clamped;
				RaiseCommentUi();
			}
		}
	}

	public int CommentsJumpInputPage {
		get => commentsJumpInputPage;
		set {
			int clamped = Math.Clamp(value, 1, Math.Max(1, CommentsMaxPage));
			if (commentsJumpInputPage != clamped) {
				commentsJumpInputPage = clamped;
				Raise(nameof(CommentsJumpInputPage));
				Raise(nameof(CanJumpCommentsPage));
			}
		}
	}

	public bool CanGoPreviousCommentsPage => IsCommentsPaginatorMode && !isLoadingComments && CommentsCurrentPage > 1;
	public bool CanGoNextCommentsPage => IsCommentsPaginatorMode && !isLoadingComments && CommentsCurrentPage < CommentsMaxPage;
	public bool CanJumpCommentsPage => IsCommentsPaginatorMode && !isLoadingComments && CommentsJumpInputPage >= 1 && CommentsJumpInputPage <= CommentsMaxPage;

	public bool ShowCommentsPaginatorBar =>
		IsCommentsPaginatorMode
		&& (HasComments || isLoadingComments)
		&& (CommentsMaxPage > 1 || CommentsCurrentPage > 1);

	public string CommentsPageButtonText =>
		(Post?.CommentCount ?? 0) > 0 || knownExactMaxCommentsPage.HasValue
			? LocalizationService.Instance.Format(LocKeys.E621_DockView_CommentsPageFormat, CommentsCurrentPage, CommentsMaxPage)
			: LocalizationService.Instance.Format(LocKeys.E621_DockView_CommentsPageUnknownMaxFormat, CommentsCurrentPage);

	internal static int CalculateCommentsMaxPage(
		int postCommentCount,
		int pageSize,
		int currentPage,
		int? knownExactMaxPage,
		bool lastPageWasFull
	) {
		int normalizedSize = Math.Max(1, pageSize);
		int current = Math.Max(1, currentPage);
		if (knownExactMaxPage is int exact and >= 1) {
			return Math.Min(E621API.MaxNumberedPages, Math.Max(1, exact));
		}

		if (postCommentCount > 0) {
			int estimated = (int)Math.Ceiling(postCommentCount / (double)normalizedSize);
			if (lastPageWasFull && current >= estimated && postCommentCount < current * normalizedSize) {
				return Math.Clamp(current + 1, 1, E621API.MaxNumberedPages);
			}
			return Math.Clamp(Math.Max(current, estimated), 1, E621API.MaxNumberedPages);
		}

		return Math.Clamp(current + (lastPageWasFull ? 1 : 0), 1, E621API.MaxNumberedPages);
	}

	public bool CanPostComment => IsLoggedIn && DraftComment.IsNotBlank() && !isPostingComment;

	private string draftComment = string.Empty;
	public string DraftComment {
		get => draftComment;
		set {
			if (draftComment == value) {
				return;
			}

			draftComment = value;
			Raise(nameof(DraftComment));
			Raise(nameof(CanPostComment));
		}
	}

	private string? commentPostError;
	public string? CommentPostError {
		get => commentPostError;
		set {
			commentPostError = value;
			Raise(nameof(CommentPostError));
		}
	}

	private int commentsLoadedForPostId;

	private void LoadCommentsIfVisible() {
		if (CommentsTab is { IsSelected: true }) {
			LoadComments();
		}
	}

	private void ClearComments() {
		CancelAndDisposeCts(ref comment_cts);
		foreach (E621CommentViewModel item in Comments) {
			item.Dispose();
		}
		Comments.Clear();
		commentsStartPage = 1;
		commentsEndPage = 0;
		commentsCurrentPage = 1;
		commentsJumpInputPage = 1;
		knownExactMaxCommentsPage = null;
		lastCommentsBatchWasFull = false;
		lastCommentLoadMoreFailed = false;
		SetHasMoreComments(false);
		CommentPostError = null;
		DraftComment = string.Empty;
		LoadingStatus.Done();
		RaiseCommentUi();
	}

	private void SetHasMoreComments(bool value) {
		bool showFooter = value && IsCommentsInfiniteScrollMode;
		HasMoreComments = showFooter;
		if (showFooter) {
			if (!CommentListItems.Contains(loadMoreFooterItem)) {
				CommentListItems.Add(loadMoreFooterItem);
			}
		} else {
			isLoadMoreFocused = false;
			if (CommentListItems.Contains(loadMoreFooterItem)) {
				CommentListItems.Remove(loadMoreFooterItem);
			}
		}
	}

	private void RaiseCommentUi() {
		Raise(nameof(HasComments));
		Raise(nameof(IsCommentsEmpty));
		Raise(nameof(DisplayCommentCount));
		Raise(nameof(HasDisplayCommentCount));
		Raise(nameof(IsLoggedIn));
		Raise(nameof(HasMoreComments));
		Raise(nameof(IsLoadingComments));
		Raise(nameof(IsNotLoadingComments));
		Raise(nameof(IsLoadingMoreComments));
		Raise(nameof(IsNotLoadingMoreComments));
		Raise(nameof(LoadMoreCommentsText));
		Raise(nameof(IsCommentsPaginatorMode));
		Raise(nameof(IsCommentsInfiniteScrollMode));
		Raise(nameof(CommentsCurrentPage));
		Raise(nameof(CommentsMaxPage));
		Raise(nameof(CommentsMaxPageDouble));
		Raise(nameof(CommentsPaginatorIndex));
		Raise(nameof(CommentsJumpInputPage));
		Raise(nameof(CanGoPreviousCommentsPage));
		Raise(nameof(CanGoNextCommentsPage));
		Raise(nameof(CanJumpCommentsPage));
		Raise(nameof(ShowCommentsPaginatorBar));
		Raise(nameof(CommentsPageButtonText));
		Raise(nameof(CanPostComment));
		Raise(nameof(CanReloadActiveDockTab));
	}

	private async void LoadComments() {
		if (ModuleType is null || Post is null) {
			return;
		}

		if (commentsLoadedForPostId == Post.ID) {
			RaiseCommentUi();
			return;
		}

		await LoadCommentsPageAsync(targetPage: 1, replace: true);
	}

	private async void LoadMoreComments_Click(object sender, RoutedEventArgs e) {
		if (IsCommentsInfiniteScrollMode && HasMoreComments && !isLoadingComments) {
			await LoadCommentsPageAsync(targetPage: commentsEndPage + 1, replace: false);
		}
	}

	private void CommentsListBox_ScrollChanged(object sender, ScrollChangedEventArgs e) {
		if (!IsCommentsInfiniteScrollMode || !HasMoreComments || isLoadingComments || lastCommentLoadMoreFailed) {
			return;
		}
		if (e.VerticalChange <= 0 || e.ExtentHeight <= 0) {
			return;
		}
		const double threshold = 160.0;
		if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - threshold) {
			_ = LoadCommentsPageAsync(targetPage: commentsEndPage + 1, replace: false);
		}
	}

	private async void CommentsPrevPage_Click(object sender, RoutedEventArgs e) {
		if (CanGoPreviousCommentsPage) {
			await NavigateCommentsPageAsync(CommentsCurrentPage - 1);
		}
	}

	private async void CommentsNextPage_Click(object sender, RoutedEventArgs e) {
		if (CanGoNextCommentsPage) {
			await NavigateCommentsPageAsync(CommentsCurrentPage + 1);
		}
	}

	private async void CommentsPaginationControl_PageUpdated(object sender, YiffBrowser.BaseFramework.Controls.ValueEventArgs<int> e) {
		if (IsCommentsPaginatorMode && !isLoadingComments && e.Info >= 1) {
			CommentsPaginationPopup?.Hide();
			await NavigateCommentsPageAsync(e.Info);
		}
	}

	private async void CommentsJumpPage_Click(object sender, RoutedEventArgs e) {
		if (CanJumpCommentsPage) {
			int target = CommentsJumpInputPage;
			CommentsPaginationPopup?.Hide();
			await NavigateCommentsPageAsync(target);
		}
	}

	private async Task NavigateCommentsPageAsync(int page) {
		int clamped = Math.Clamp(page, 1, Math.Max(1, CommentsMaxPage));
		await LoadCommentsPageAsync(targetPage: clamped, replace: true, resetScroll: true);
	}

	private void ResetCommentsScrollToTop() {
		if (CommentsListBox == null) {
			return;
		}
		ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
		if (sv != null) {
			LeftHandNavigationHelper.ScrollToTop(sv);
		} else if (Comments.Count > 0) {
			CommentsListBox.ScrollIntoView(Comments[0]);
		}
	}

	private bool isLoadingComments;
	private bool isLoadingMoreComments;

	private async Task LoadCommentsPageAsync(int targetPage, bool replace, bool resetScroll = false) {
		E621Post? targetPost = Post;
		if (ModuleType is not ModuleType moduleType || targetPost is null) {
			return;
		}

		CancelAndDisposeCts(ref comment_cts);
		CancellationTokenSource newCts = new();
		comment_cts = newCts;
		CancellationToken token = newCts.Token;

		int pageSize = EffectiveCommentPageSize;
		ListPaginationMode activeMode = EffectiveCommentsPaginationMode;
		int requestedPage = Math.Max(1, targetPage);
		int previousCount = Comments.Count;
		bool wasFocusedOnLoadMore = !replace && isKeyboardModeActive && isLoadMoreFocused;
		isLoadingComments = true;
		isLoadingMoreComments = !replace;
		lastCommentLoadMoreFailed = false;
		try {
			if (replace) {
				LoadingStatus.Initialize();
			}
			RaiseCommentUi();

			if (replace) {
				foreach (E621CommentViewModel item in Comments) {
					item.Dispose();
				}
				Comments.Clear();
				focusedCommentIndex = -1;
				commentsStartPage = requestedPage;
				commentsEndPage = 0;
				commentsCurrentPage = requestedPage;
				commentsJumpInputPage = requestedPage;
				SetHasMoreComments(false);
				if (resetScroll) {
					ResetCommentsScrollToTop();
				}
			}

			E621Comment[] comments = await E621API.GetAPI(moduleType)
				.GetCommentsAsync(targetPost.ID, requestedPage, pageSize, token);

			token.ThrowIfCancellationRequested();
			if (!ReferenceEquals(Post, targetPost) || ModuleType != moduleType) {
				return;
			}

			// If Paginator jumped past stale deleted comments, step back to the actual final page.
			if (replace && requestedPage > 1 && comments.Length == 0) {
				knownExactMaxCommentsPage = requestedPage - 1;
				isLoadingComments = false;
				isLoadingMoreComments = false;
				await LoadCommentsPageAsync(targetPage: requestedPage - 1, replace: true, resetScroll: resetScroll);
				return;
			}

			// Comments posted meanwhile shift page offsets, so the next page can repeat entries.
			HashSet<int> known = [.. Comments.Select(c => c.Comment.Id)];
			foreach (E621Comment item in comments) {
				if (known.Add(item.Id)) {
					Comments.Add(CreateCommentViewModel(item, moduleType, targetPost.UploaderId));
				}
			}

			loadedCommentsMode = activeMode;
			loadedCommentPageSize = pageSize;
			commentsEndPage = requestedPage;
			commentsCurrentPage = requestedPage;
			commentsJumpInputPage = requestedPage;
			lastCommentsBatchWasFull = comments.Length >= pageSize;
			if (comments.Length < pageSize) {
				knownExactMaxCommentsPage = comments.Length == 0 && requestedPage > 1
					? requestedPage - 1
					: requestedPage;
			}

			bool moreAvailable = comments.Length >= pageSize
				&& (!knownExactMaxCommentsPage.HasValue || requestedPage < knownExactMaxCommentsPage.Value);
			SetHasMoreComments(moreAvailable);

			int minimumObservedTotal = replace
				? ((requestedPage - 1) * pageSize) + comments.Length
				: Comments.Count;
			if (targetPost.CommentCount < minimumObservedTotal) {
				targetPost.CommentCount = minimumObservedTotal;
			}

			if (!token.IsCancellationRequested) {
				commentsLoadedForPostId = targetPost.ID;
				if (replace) {
					LoadingStatus.Done();
					if (resetScroll) {
						_ = Dispatcher.BeginInvoke(ResetCommentsScrollToTop, DispatcherPriority.Loaded);
					}
				}
				RaiseCommentUi();
				if (wasFocusedOnLoadMore && Comments.Count > previousCount) {
					isLoadMoreFocused = false;
					_ = Dispatcher.BeginInvoke(() => {
						if (isKeyboardModeActive && SelectedTabIndex == 1 && Comments.Count > previousCount) {
							FocusCommentAtIndex(previousCount);
						}
					}, DispatcherPriority.Loaded);
				} else if (isKeyboardModeActive && SelectedTabIndex == 1 && focusedCommentIndex < 0 && !isLoadMoreFocused && Comments.Count > 0) {
					_ = Dispatcher.BeginInvoke(() => {
						if (isKeyboardModeActive && SelectedTabIndex == 1 && focusedCommentIndex < 0 && !isLoadMoreFocused && Comments.Count > 0) {
							EnsureCommentsCursor();
						}
					}, DispatcherPriority.Loaded);
				}
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!token.IsCancellationRequested && ReferenceEquals(Post, targetPost)) {
				if (replace) {
					LoadingStatus.ErrorClose(ex);
				} else {
					lastCommentLoadMoreFailed = true;
					GetMainViewModel()?.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_DockView_LoadMoreFailedToast));
				}
				Log.Error(ex, "Failed to load comments");
				RaiseCommentUi();
			}
		} finally {
			if (ReferenceEquals(comment_cts, newCts)) {
				isLoadingComments = false;
				isLoadingMoreComments = false;
				RaiseCommentUi();
			}
		}
	}

	private async void PostComment_Click(object sender, RoutedEventArgs e) {
		E621Post? targetPost = Post;
		if (!CanPostComment || ModuleType is not ModuleType moduleType || targetPost is null) {
			return;
		}

		string body = DraftComment.Trim();
		isPostingComment = true;
		CommentPostError = null;
		Raise(nameof(CanPostComment));
		try {
			E621Comment? created = await E621API.GetAPI(moduleType)
				.PostCommentAsync(targetPost.ID, body);
			if (created == null) {
				if (ReferenceEquals(Post, targetPost)) {
					CommentPostError = LocalizationService.Instance.GetString(LocKeys.E621_DockView_PostCommentFailed);
				}
				return;
			}

			targetPost.CommentCount = Math.Max(targetPost.CommentCount + 1, ReferenceEquals(Post, targetPost) ? Comments.Count + 1 : targetPost.CommentCount + 1);
			if (ReferenceEquals(Post, targetPost)) {
				Comments.Insert(0, CreateCommentViewModel(created, moduleType, targetPost.UploaderId));
				DraftComment = string.Empty;
				RaiseCommentUi();
			}
		} catch (Exception ex) {
			if (ReferenceEquals(Post, targetPost)) {
				CommentPostError = ex.Message;
			}
			Log.Error(ex, "Failed to post comment");
		} finally {
			isPostingComment = false;
			Raise(nameof(CanPostComment));
		}
	}

}

public sealed class CommentLoadMoreFooterItem;
