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
	#region Single-Handed Keyboard Navigation (Description / Comments / Relations)

	private static void FocusWithLogicalScope(FrameworkElement target) {
		if (target is not TextBoxBase) {
			InputMethod.SetIsInputMethodEnabled(target, false);
		}
		target.Focusable = true;
		if (FocusManager.GetFocusScope(target) is { } scope) {
			FocusManager.SetFocusedElement(scope, target);
		}
		target.Focus();
		Keyboard.Focus(target);
	}

	internal void FocusKeyboardCursor(FrameworkElement host) {
		regionHostElement = host;
		isKeyboardModeActive = true;
		FocusWithLogicalScope(host);
		EnsureCursorForActiveTab();
	}

	internal void ClearKeyboardCursor() {
		isKeyboardModeActive = false;
		focusedCommentIndex = -1;
		isLoadMoreFocused = false;
		ClearCursorElementOnly();
	}

	internal void ReturnFromTextInput() {
		FrameworkElement focusTarget = regionHostElement ?? this;
		isKeyboardModeActive = true;
		FocusWithLogicalScope(focusTarget);
		if (keyboardFocusedTarget == null) {
			EnsureCursorForActiveTab();
		}
	}

	private void ClearCursorElementOnly() {
		if (keyboardFocusedTarget != null) {
			SetIsKeyboardFocusedItem(keyboardFocusedTarget, false);
			keyboardFocusedTarget = null;
		}
	}

	private void SetCursorTarget(FrameworkElement? element, ScrollViewer? scrollViewer = null) {
		if (ReferenceEquals(keyboardFocusedTarget, element)) {
			if (element != null && scrollViewer != null) {
				LeftHandNavigationHelper.BringElementIntoView(element, scrollViewer, padding: 24.0);
			}
			return;
		}

		ClearCursorElementOnly();
		keyboardFocusedTarget = element;
		if (element != null) {
			SetIsKeyboardFocusedItem(element, true);
			if (scrollViewer != null) {
				LeftHandNavigationHelper.BringElementIntoView(element, scrollViewer, padding: 24.0);
			}
		}
	}

	private void EnsureCursorForActiveTab() {
		switch (SelectedTabIndex) {
			case 0: {
				List<FrameworkElement> targets = CollectDescriptionTargets();
				if (targets.Count > 0) {
					SetCursorTarget(targets[0]);
				}
				break;
			}
			case 1:
				EnsureCommentsCursor();
				break;
			case 2: {
				List<FrameworkElement> targets = CollectRelationTargets();
				if (targets.Count > 0) {
					SetCursorTarget(targets[0], RelationsScrollViewer);
				}
				break;
			}
		}
	}

	private E621CommentViewModel CreateCommentViewModel(E621Comment comment, ModuleType moduleType, int postUploaderId) =>
		new(
			comment,
			moduleType,
			postUploaderId,
			onToast: msg => GetMainViewModel()?.ShowToast(msg),
			onQuoteReply: QuoteCommentIntoDraft,
			onSearchTags: tags => GetMainViewModel()?.OpenSearchTab(tags),
			onOpenPostById: postId => GetMainViewModel()?.OpenPostByIdTab(postId));

	private void QuoteCommentIntoDraft(E621CommentViewModel commentVm) {
		if (!IsLoggedIn || DraftCommentTextBox == null) {
			return;
		}
		string quote = E621CommentViewModel.FormatDTextQuote(
			commentVm.CreatorDisplayName,
			commentVm.Comment.CreatorId,
			commentVm.Comment.Body);
		DraftComment = string.IsNullOrEmpty(DraftComment)
			? quote
			: $"{DraftComment.TrimEnd()}\n\n{quote}";
		DraftCommentTextBox.Focus();
		Keyboard.Focus(DraftCommentTextBox);
		DraftCommentTextBox.CaretIndex = DraftCommentTextBox.Text.Length;
	}

	private void DraftCommentTextBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Return && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control) {
			if (CanPostComment) {
				PostComment_Click(PostCommentButton, new RoutedEventArgs());
			}
			e.Handled = true;
		}
	}

	private void CommentListBoxItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		if (sender is ListBoxItem { DataContext: E621CommentViewModel commentVm } lbi) {
			int idx = Comments.IndexOf(commentVm);
			if (idx >= 0) {
				focusedCommentIndex = idx;
				isLoadMoreFocused = false;
				if (isKeyboardModeActive) {
					SetCursorTarget(lbi);
				}
			}
		} else if (sender is ListBoxItem { DataContext: CommentLoadMoreFooterItem } loadMoreLbi) {
			focusedCommentIndex = -1;
			isLoadMoreFocused = true;
			if (isKeyboardModeActive) {
				SetCursorTarget(loadMoreLbi);
			}
		}
	}

	private void CommentListBoxItem_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (sender is ListBoxItem { DataContext: E621CommentViewModel commentVm } lbi) {
			if (e.OriginalSource is DependencyObject src && IsInteractiveChildForClick(src, lbi)) {
				return;
			}
			int idx = Comments.IndexOf(commentVm);
			if (idx >= 0) {
				focusedCommentIndex = idx;
			}
			OpenCommentContextMenu(commentVm, lbi);
			e.Handled = true;
		}
	}

	internal static int WrapTabIndex(int currentIndex, int delta, int tabCount = 3) =>
		((currentIndex + delta) % tabCount + tabCount) % tabCount;

	internal void CycleActiveTab(int delta) {
		SelectedTabIndex = WrapTabIndex(SelectedTabIndex, delta);
		EnsureRegionKeyboardFocus();
	}

	private void EnsureRegionKeyboardFocus() {
		if (!isKeyboardModeActive) {
			return;
		}
		DependencyObject? focused = Keyboard.FocusedElement as DependencyObject;
		if (ShortcutInputGuard.IsTextInputElement(focused)) {
			return;
		}
		FrameworkElement focusTarget = regionHostElement ?? this;
		if (!IsDescendantOrSelfViaViewHelper(focused, focusTarget)) {
			FocusWithLogicalScope(focusTarget);
		}
	}

	internal void EnsureHostKeyboardFocus(FrameworkElement host) {
		regionHostElement = host;
		isKeyboardModeActive = true;
		DependencyObject? focused = Keyboard.FocusedElement as DependencyObject;
		if (ShortcutInputGuard.IsTextInputElement(focused)) {
			return;
		}
		if (!IsDescendantOrSelfViaViewHelper(focused, host)) {
			FocusWithLogicalScope(host);
		} else if (focused is UIElement focusedUi && focusedUi is not TextBoxBase) {
			InputMethod.SetIsInputMethodEnabled(focusedUi, false);
		}
		if (keyboardFocusedTarget == null) {
			EnsureCursorForActiveTab();
		}
	}

	internal void ActivateFromMouseClick(FrameworkElement host, DependencyObject? clickedSource) {
		if (!IsVisible || !host.IsVisible) {
			return;
		}
		regionHostElement = host;
		isKeyboardModeActive = true;

		if (clickedSource != null && FindAncestorViaViewHelper<ListBoxItem>(clickedSource) is { } clickedLbi
			&& CommentsListBox != null && IsDescendantOrSelfViaViewHelper(clickedLbi, CommentsListBox)) {
			if (clickedLbi.DataContext is E621CommentViewModel commentVm) {
				int idx = Comments.IndexOf(commentVm);
				if (idx >= 0) {
					focusedCommentIndex = idx;
					isLoadMoreFocused = false;
				}
			} else if (clickedLbi.DataContext is CommentLoadMoreFooterItem) {
				focusedCommentIndex = -1;
				isLoadMoreFocused = true;
			}
			if (!IsInteractiveChildForClick(clickedSource, clickedLbi)) {
				SetCursorTarget(clickedLbi);
			}
		}

		DependencyObject? currentFocused = (Keyboard.FocusedElement as DependencyObject)
			?? (Window.GetWindow(host) is { } ownerWin ? FocusManager.GetFocusedElement(ownerWin) as DependencyObject : null);
		if (clickedSource != null
			&& ShouldKeepNativeClickFocus(clickedSource)
			&& IsDescendantOrSelfViaViewHelper(currentFocused, host)
			&& ShortcutInputGuard.IsLiveInputElement(currentFocused)) {
			if (!ShortcutInputGuard.IsTextInputElement(currentFocused) && currentFocused is UIElement nonTextUi) {
				InputMethod.SetIsInputMethodEnabled(nonTextUi, false);
			}
			return;
		}

		FocusWithLogicalScope(host);

		if (keyboardFocusedTarget == null) {
			EnsureCursorForActiveTab();
		}
	}

	private static bool ShouldKeepNativeClickFocus(DependencyObject source) {
		DependencyObject? current = source;
		while (current != null) {
			if (current is TextBoxBase or ButtonBase or System.Windows.Documents.Hyperlink or ScrollBar or FlowDocumentScrollViewer) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}
		return false;
	}

	private static bool IsInteractiveChildForClick(DependencyObject source, DependencyObject stopAt) {
		DependencyObject? current = source;
		while (current != null && !ReferenceEquals(current, stopAt)) {
			if (current is TextBoxBase or ButtonBase or System.Windows.Documents.Hyperlink or ScrollBar) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}
		return false;
	}

	private static T? FindAncestorViaViewHelper<T>(DependencyObject? source) where T : DependencyObject {
		DependencyObject? current = source;
		while (current != null) {
			if (current is T match) {
				return match;
			}
			current = ViewHelper.GetParent(current);
		}
		return null;
	}

	private static bool IsDescendantOrSelfViaViewHelper(DependencyObject? node, DependencyObject ancestor) {
		DependencyObject? current = node;
		while (current != null) {
			if (ReferenceEquals(current, ancestor)) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}
		return false;
	}

	internal bool TryDismissPopup() {
		if (CommentsPaginationPopup is { IsOpen: true } popup) {
			popup.Hide();
			return true;
		}
		return false;
	}

	internal bool HandleKeyboardNavigation(Func<string, bool> matchesAction) {
		isKeyboardModeActive = true;
		if ((matchesAction(ShortcutActions.NavCancel) || matchesAction(ShortcutActions.NavBack)) && TryDismissPopup()) {
			return true;
		}
		if (SelectedTabIndex == 1 && ShowCommentsPaginatorBar
			&& (matchesAction(ShortcutActions.NavLeft) || matchesAction(ShortcutActions.NavRight))) {
			return HandleCommentsNavigation(matchesAction);
		}
		if (matchesAction(ShortcutActions.NavLeft)) {
			CycleActiveTab(-1);
			return true;
		}
		if (matchesAction(ShortcutActions.NavRight)) {
			CycleActiveTab(+1);
			return true;
		}
		return SelectedTabIndex switch {
			0 => HandleDescriptionNavigation(matchesAction),
			1 => HandleCommentsNavigation(matchesAction),
			2 => HandleRelationsNavigation(matchesAction),
			_ => false,
		};
	}

	// ---- Tab 0: Description (Scroll text, Color Palette swatches, Source URLs) ----

	private List<FrameworkElement> CollectDescriptionTargets() {
		List<FrameworkElement> list = [];
		if (DescriptionBorder is { IsVisible: true }) {
			list.Add(DescriptionBorder);
		}
		if (HasPalette) {
			if (CopyAllPaletteButton is { IsVisible: true }) {
				list.Add(CopyAllPaletteButton);
			}
			if (PaletteSwatchesControl != null) {
				CollectVisualChildren<Button>(PaletteSwatchesControl, list);
			}
		}
		if (SourceUrlsListBox != null) {
			for (int i = 0; i < SourceUrlsListBox.Items.Count; i++) {
				if (SourceUrlsListBox.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem { IsVisible: true } lbi) {
					list.Add(lbi);
				}
			}
		}
		return list;
	}

	private bool HandleDescriptionNavigation(Func<string, bool> matchesAction) {
		List<FrameworkElement> targets = CollectDescriptionTargets();
		if (targets.Count == 0) {
			return false;
		}

		int currentIdx = keyboardFocusedTarget != null ? targets.IndexOf(keyboardFocusedTarget) : -1;
		if (currentIdx < 0) {
			SetCursorTarget(targets[0]);
			currentIdx = 0;
		}

		FrameworkElement current = targets[currentIdx];

		if (ReferenceEquals(current, DescriptionBorder)) {
			if (matchesAction(ShortcutActions.NavUp)) {
				LeftHandNavigationHelper.ScrollBy(DescriptionScrollViewer, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
				return true;
			}
			if (matchesAction(ShortcutActions.NavDown)) {
				if (DescriptionScrollViewer != null
					&& DescriptionScrollViewer.ScrollableHeight > 0.5
					&& LeftHandNavigationHelper.GetEffectiveVerticalOffset(DescriptionScrollViewer) < DescriptionScrollViewer.ScrollableHeight - 2.0) {
					LeftHandNavigationHelper.ScrollBy(DescriptionScrollViewer, 0, LeftHandNavigationHelper.DirectionalScrollStep);
					return true;
				}
				if (targets.Count > 1) {
					// Step down into Palette Swatches (prefer first swatch over CopyAll button) or first Source URL.
					FrameworkElement next = targets.FirstOrDefault(t => t is Button b && b.DataContext is PaletteSwatch) ?? targets[1];
					SetCursorTarget(next);
					ScrollSourceIfNeeded(next);
				}
				return true;
			}
			if (matchesAction(ShortcutActions.NavLeft) || matchesAction(ShortcutActions.NavRight)) {
				return true;
			}
		}

		if (matchesAction(ShortcutActions.NavUp)) {
			if (currentIdx > 0) {
				FrameworkElement prev = targets[currentIdx - 1];
				SetCursorTarget(prev);
				ScrollSourceIfNeeded(prev);
			} else {
				LeftHandNavigationHelper.ScrollBy(DescriptionScrollViewer, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavDown)) {
			if (currentIdx < targets.Count - 1) {
				FrameworkElement next = targets[currentIdx + 1];
				SetCursorTarget(next);
				ScrollSourceIfNeeded(next);
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavConfirm)) {
			if (ReferenceEquals(current, CopyAllPaletteButton)) {
				CopyAllPalette_Click(CopyAllPaletteButton, new RoutedEventArgs());
				return true;
			}
			if (current is Button { DataContext: PaletteSwatch } swatchBtn) {
				PaletteSwatch_Click(swatchBtn, new RoutedEventArgs());
				return true;
			}
			if (current is ListBoxItem sourceLbi && LeftHandNavigationHelper.FindFirstVisibleDescendant<SourceHyperLinkButton>(sourceLbi) is { } linkBtn) {
				linkBtn.URL.OpenInBrowser();
				return true;
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavContextMenu)) {
			if (ReferenceEquals(current, DescriptionBorder) && DescriptionDTextView != null) {
				DescriptionDTextView.OpenContextMenuAt(DescriptionBorder);
				return true;
			}
			if (current is ListBoxItem sourceLbi
				&& LeftHandNavigationHelper.FindFirstVisibleDescendant<SourceHyperLinkButton>(sourceLbi) is { } linkBtn
				&& LeftHandNavigationHelper.FindFirstVisibleDescendant<Button>(linkBtn) is { } innerBtn) {
				if (innerBtn.ContextMenu is { } menu) {
					AttachRefocusOnMenuClosed(menu);
				}
				return LeftHandNavigationHelper.TryOpenContextMenu(innerBtn, PlacementMode.Left);
			}
			if (current is Button { DataContext: PaletteSwatch } swatchBtn) {
				PaletteSwatch_Click(swatchBtn, new RoutedEventArgs());
				return true;
			}
			return true;
		}

		return false;
	}

	private void ScrollSourceIfNeeded(FrameworkElement target) {
		if (target is ListBoxItem lbi && SourceUrlsListBox != null) {
			SourceUrlsListBox.ScrollIntoView(lbi.DataContext);
		}
	}

	// ---- Tab 1: Comments (Navigate comments, upvote/downvote/copy via F, Load More, Draft & Post) ----

	private bool IsCommentsPaginatorButton(FrameworkElement? element) =>
		element != null
		&& (ReferenceEquals(element, CommentsPrevPageButton)
			|| ReferenceEquals(element, CommentsPageIndicatorButton)
			|| ReferenceEquals(element, CommentsNextPageButton));

	private List<FrameworkElement> CollectCommentFooterControls() {
		List<FrameworkElement> footer = [];
		if (ShowCommentsPaginatorBar) {
			if (CommentsPrevPageButton is { IsVisible: true, IsEnabled: true }) {
				footer.Add(CommentsPrevPageButton);
			}
			if (CommentsPageIndicatorButton is { IsVisible: true, IsEnabled: true }) {
				footer.Add(CommentsPageIndicatorButton);
			}
			if (CommentsNextPageButton is { IsVisible: true, IsEnabled: true }) {
				footer.Add(CommentsNextPageButton);
			}
		}
		if (DraftCommentTextBox is { IsVisible: true, IsEnabled: true }) {
			footer.Add(DraftCommentTextBox);
		}
		if (PostCommentButton is { IsVisible: true, IsEnabled: true }) {
			footer.Add(PostCommentButton);
		}
		return footer;
	}

	private void EnsureCommentsCursor() {
		if (Comments.Count > 0) {
			FocusCommentAtIndex(focusedCommentIndex >= 0 && focusedCommentIndex < Comments.Count ? focusedCommentIndex : 0);
			return;
		}

		if (HasMoreComments) {
			FocusLoadMoreItem();
			return;
		}

		List<FrameworkElement> footer = CollectCommentFooterControls();
		if (footer.Count > 0) {
			focusedCommentIndex = -1;
			isLoadMoreFocused = false;
			SetCursorTarget(footer[0]);
		}
	}

	private void FocusCommentAtIndex(int index) {
		if (Comments.Count == 0 || CommentsListBox == null) {
			focusedCommentIndex = -1;
			ClearCursorElementOnly();
			return;
		}

		int clamped = Math.Clamp(index, 0, Comments.Count - 1);
		focusedCommentIndex = clamped;
		isLoadMoreFocused = false;
		E621CommentViewModel commentVm = Comments[clamped];
		CommentsListBox.ScrollIntoView(commentVm);
		CommentsListBox.UpdateLayout();

		if (CommentsListBox.ItemContainerGenerator.ContainerFromIndex(clamped) is ListBoxItem container) {
			ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
			SetCursorTarget(container, sv);
		} else {
			_ = Dispatcher.BeginInvoke(() => {
				if (isKeyboardModeActive && SelectedTabIndex == 1 && focusedCommentIndex == clamped
					&& CommentsListBox.ItemContainerGenerator.ContainerFromIndex(clamped) is ListBoxItem delayedContainer) {
					ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
					SetCursorTarget(delayedContainer, sv);
				}
			}, DispatcherPriority.Loaded);
		}
	}

	private void FocusLoadMoreItem() {
		if (!HasMoreComments || CommentsListBox == null) {
			return;
		}

		focusedCommentIndex = -1;
		isLoadMoreFocused = true;
		CommentsListBox.ScrollIntoView(loadMoreFooterItem);
		CommentsListBox.UpdateLayout();

		if (CommentsListBox.ItemContainerGenerator.ContainerFromItem(loadMoreFooterItem) is ListBoxItem container) {
			ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
			SetCursorTarget(container, sv);
		} else {
			_ = Dispatcher.BeginInvoke(() => {
				if (isKeyboardModeActive && SelectedTabIndex == 1 && isLoadMoreFocused
					&& CommentsListBox.ItemContainerGenerator.ContainerFromItem(loadMoreFooterItem) is ListBoxItem delayedContainer) {
					ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
					SetCursorTarget(delayedContainer, sv);
				}
			}, DispatcherPriority.Loaded);
		}
	}

	private bool HandleCommentsNavigation(Func<string, bool> matchesAction) {
		List<FrameworkElement> footer = CollectCommentFooterControls();
		int totalComments = Comments.Count;
		int footerIdx = keyboardFocusedTarget != null ? footer.IndexOf(keyboardFocusedTarget) : -1;
		bool onLoadMore = footerIdx < 0 && isLoadMoreFocused && HasMoreComments;
		bool onComment = footerIdx < 0 && !onLoadMore && focusedCommentIndex >= 0 && focusedCommentIndex < totalComments;

		if (!onComment && !onLoadMore && footerIdx < 0) {
			EnsureCommentsCursor();
			footerIdx = keyboardFocusedTarget != null ? footer.IndexOf(keyboardFocusedTarget) : -1;
			onLoadMore = footerIdx < 0 && isLoadMoreFocused && HasMoreComments;
			onComment = footerIdx < 0 && !onLoadMore && focusedCommentIndex >= 0 && focusedCommentIndex < totalComments;
		}

		if (matchesAction(ShortcutActions.NavLeft)) {
			if (IsCommentsPaginatorMode && ShowCommentsPaginatorBar) {
				if (footerIdx > 0 && IsCommentsPaginatorButton(footer[footerIdx]) && IsCommentsPaginatorButton(footer[footerIdx - 1])) {
					SetCursorTarget(footer[footerIdx - 1]);
					return true;
				}
				if (CanGoPreviousCommentsPage) {
					_ = NavigateCommentsPageAsync(CommentsCurrentPage - 1);
				}
				return true;
			}
			return false;
		}

		if (matchesAction(ShortcutActions.NavRight)) {
			if (IsCommentsPaginatorMode && ShowCommentsPaginatorBar) {
				if (footerIdx >= 0 && footerIdx < footer.Count - 1 && IsCommentsPaginatorButton(footer[footerIdx]) && IsCommentsPaginatorButton(footer[footerIdx + 1])) {
					SetCursorTarget(footer[footerIdx + 1]);
					return true;
				}
				if (CanGoNextCommentsPage) {
					_ = NavigateCommentsPageAsync(CommentsCurrentPage + 1);
				}
				return true;
			}
			return false;
		}

		if (matchesAction(ShortcutActions.NavUp)) {
			if (onComment) {
				if (TryScrollTallFocusedComment(down: false)) {
					return true;
				}
				if (focusedCommentIndex > 0) {
					FocusCommentAtIndex(focusedCommentIndex - 1);
				} else if (CommentsListBox != null) {
					ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
					LeftHandNavigationHelper.ScrollBy(sv, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
				}
				return true;
			}
			if (onLoadMore) {
				if (totalComments > 0) {
					FocusCommentAtIndex(totalComments - 1);
				}
				return true;
			}
			if (footerIdx > 0) {
				SetCursorTarget(footer[footerIdx - 1]);
				return true;
			}
			if (footerIdx == 0) {
				if (HasMoreComments) {
					FocusLoadMoreItem();
				} else if (totalComments > 0) {
					FocusCommentAtIndex(totalComments - 1);
				}
				return true;
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavDown)) {
			if (onComment) {
				if (TryScrollTallFocusedComment(down: true)) {
					return true;
				}
				if (focusedCommentIndex < totalComments - 1) {
					FocusCommentAtIndex(focusedCommentIndex + 1);
				} else if (HasMoreComments) {
					FocusLoadMoreItem();
					if (IsCommentsInfiniteScrollMode && !isLoadingComments && !lastCommentLoadMoreFailed) {
						_ = LoadCommentsPageAsync(targetPage: commentsEndPage + 1, replace: false);
					}
				} else if (footer.Count > 0) {
					focusedCommentIndex = -1;
					isLoadMoreFocused = false;
					SetCursorTarget(footer[0]);
				} else if (CommentsListBox != null) {
					ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
					LeftHandNavigationHelper.ScrollBy(sv, 0, LeftHandNavigationHelper.DirectionalScrollStep);
				}
				return true;
			}
			if (onLoadMore) {
				if (footer.Count > 0) {
					isLoadMoreFocused = false;
					SetCursorTarget(footer[0]);
				}
				return true;
			}
			if (footerIdx >= 0 && footerIdx < footer.Count - 1) {
				SetCursorTarget(footer[footerIdx + 1]);
				return true;
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavConfirm)) {
			if (onLoadMore) {
				LoadMoreComments_Click(this, new RoutedEventArgs());
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, CommentsPrevPageButton) && CanGoPreviousCommentsPage) {
				_ = NavigateCommentsPageAsync(CommentsCurrentPage - 1);
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, CommentsPageIndicatorButton)) {
				CommentsPaginationPopup?.Show();
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, CommentsNextPageButton) && CanGoNextCommentsPage) {
				_ = NavigateCommentsPageAsync(CommentsCurrentPage + 1);
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, DraftCommentTextBox)) {
				DraftCommentTextBox.Focus();
				Keyboard.Focus(DraftCommentTextBox);
				DraftCommentTextBox.CaretIndex = DraftCommentTextBox.Text.Length;
				return true;
			}
			if (ReferenceEquals(keyboardFocusedTarget, PostCommentButton) && CanPostComment) {
				PostComment_Click(PostCommentButton, new RoutedEventArgs());
				return true;
			}
			if (onComment && focusedCommentIndex >= 0 && focusedCommentIndex < totalComments) {
				OpenCommentContextMenu(Comments[focusedCommentIndex], keyboardFocusedTarget);
				return true;
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavContextMenu)) {
			if (onComment && focusedCommentIndex >= 0 && focusedCommentIndex < totalComments) {
				OpenCommentContextMenu(Comments[focusedCommentIndex], keyboardFocusedTarget);
				return true;
			}
			return true;
		}

		return false;
	}

	private bool TryScrollTallFocusedComment(bool down) {
		if (CommentsListBox == null || keyboardFocusedTarget is not ListBoxItem container || !container.IsVisible) {
			return false;
		}
		ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(CommentsListBox);
		if (sv == null || sv.ScrollableHeight <= 0.5) {
			return false;
		}
		try {
			GeneralTransform transform = container.TransformToAncestor(sv);
			Rect bounds = transform.TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
			double effectiveOffset = LeftHandNavigationHelper.GetEffectiveVerticalOffset(sv);
			double pendingDelta = effectiveOffset - sv.VerticalOffset;
			if (down && (bounds.Bottom - pendingDelta) > sv.ViewportHeight + 4.0 && effectiveOffset < sv.ScrollableHeight - 1.0) {
				LeftHandNavigationHelper.ScrollBy(sv, 0, LeftHandNavigationHelper.DirectionalScrollStep);
				return true;
			}
			if (!down && (bounds.Top - pendingDelta) < -4.0 && effectiveOffset > 1.0) {
				LeftHandNavigationHelper.ScrollBy(sv, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
				return true;
			}
		} catch (InvalidOperationException) {
		}
		return false;
	}

	private void OpenCommentContextMenu(E621CommentViewModel commentVm, FrameworkElement? anchor) {
		LocalizationService loc = LocalizationService.Instance;
		ContextMenu menu = new();

		if (commentVm.QuoteReplyCommand.CanExecute(null)) {
			MenuItem quoteItem = new() {
				Header = loc.GetString(LocKeys.E621_Comment_QuoteInReply),
				Command = commentVm.QuoteReplyCommand,
			};
			IconExtension.SetIcon(quoteItem, IconNameEnum.ArrowReply_Regular);
			menu.Items.Add(quoteItem);
		}

		MenuItem copyItem = new() {
			Header = loc.GetString(LocKeys.E621_Comment_CopyComment),
			Command = commentVm.CopyCommentCommand,
		};
		IconExtension.SetIcon(copyItem, IconNameEnum.Copy_Regular);
		menu.Items.Add(copyItem);

		MenuItem toggleRawItem = new() {
			Header = loc.GetString(commentVm.IsRawMode ? LocKeys.E621_DText_ShowFormatted : LocKeys.E621_DText_ShowRawText),
		};
		IconExtension.SetIcon(toggleRawItem, IconNameEnum.TextFont_Regular);
		toggleRawItem.Click += (_, _) => commentVm.IsRawMode = !commentVm.IsRawMode;
		menu.Items.Add(toggleRawItem);

		if (commentVm.HasValidCreatorId || commentVm.UserUploadsSearchTag != null) {
			menu.Items.Add(new Separator());

			MenuItem userMenu = new() { Header = loc.Format(LocKeys.E621_Comment_UserMenuHeader, commentVm.CreatorDisplayName) };
			IconExtension.SetIcon(userMenu, IconNameEnum.Person_Regular);

			MenuItem uploadsItem = new() {
				Header = loc.GetString(LocKeys.E621_Comment_SearchUploads),
				Command = commentVm.SearchUserUploadsCommand,
			};
			IconExtension.SetIcon(uploadsItem, IconNameEnum.ArrowUpload_Regular);
			userMenu.Items.Add(uploadsItem);

			MenuItem favsItem = new() {
				Header = loc.GetString(LocKeys.E621_Comment_SearchFavorites),
				Command = commentVm.SearchUserFavoritesCommand,
			};
			IconExtension.SetIcon(favsItem, IconNameEnum.Heart_Regular);
			userMenu.Items.Add(favsItem);

			if (commentVm.HasAvatarPost) {
				MenuItem avatarPostItem = new() {
					Header = loc.Format(LocKeys.E621_Comment_OpenAvatarPost, commentVm.AvatarPostIdLabel),
					Command = commentVm.OpenAvatarPostCommand,
				};
				IconExtension.SetIcon(avatarPostItem, IconNameEnum.Image_Regular);
				userMenu.Items.Add(avatarPostItem);
			}

			userMenu.Items.Add(new Separator());

			MenuItem copyNameItem = new() {
				Header = loc.GetString(LocKeys.E621_Comment_CopyUsernameMenu),
				Command = commentVm.CopyUsernameCommand,
			};
			IconExtension.SetIcon(copyNameItem, IconNameEnum.Copy_Regular);
			userMenu.Items.Add(copyNameItem);

			if (commentVm.HasValidCreatorId) {
				MenuItem copyIdItem = new() {
					Header = loc.GetString(LocKeys.E621_Comment_CopyUserIdMenu),
					Command = commentVm.CopyUserIdCommand,
				};
				IconExtension.SetIcon(copyIdItem, IconNameEnum.Copy_Regular);
				userMenu.Items.Add(copyIdItem);

				MenuItem openProfileItem = new() {
					Header = loc.GetString(LocKeys.E621_Comment_OpenProfileBrowser),
					Command = commentVm.OpenUserProfileInBrowserCommand,
				};
				IconExtension.SetIcon(openProfileItem, IconNameEnum.Globe_Regular);
				userMenu.Items.Add(openProfileItem);
			}

			menu.Items.Add(userMenu);
		}

		if (commentVm.VoteUpCommand.CanExecute(null) || commentVm.VoteDownCommand.CanExecute(null)) {
			menu.Items.Add(new Separator());

			MenuItem upvoteItem = new() {
				Header = loc.GetString(commentVm.HasVotedUp ? LocKeys.E621_Comment_RemoveUpvote : LocKeys.E621_Comment_UpvoteComment),
				Command = commentVm.VoteUpCommand,
			};
			IconExtension.SetIcon(upvoteItem, IconNameEnum.ChevronUp_Regular);
			menu.Items.Add(upvoteItem);

			MenuItem downvoteItem = new() {
				Header = loc.GetString(commentVm.HasVotedDown ? LocKeys.E621_Comment_RemoveDownvote : LocKeys.E621_Comment_DownvoteComment),
				Command = commentVm.VoteDownCommand,
			};
			IconExtension.SetIcon(downvoteItem, IconNameEnum.ChevronDown_Regular);
			menu.Items.Add(downvoteItem);
		}

		AttachRefocusOnMenuClosed(menu);
		menu.PlacementTarget = anchor ?? (FrameworkElement)CommentsListBox;
		menu.Placement = PlacementMode.Left;
		menu.IsOpen = true;
		menu.Dispatcher.BeginInvoke(() => {
			LeftHandNavigationHelper.TryHandleOpenContextMenu(menu, ShortcutActions.NavDown);
		}, DispatcherPriority.Input);
	}

	// ---- Tab 2: Relations (2D Spatial WASD across Graph button, Parent/Children cards, Pool chips) ----

	private List<FrameworkElement> CollectRelationTargets() {
		List<FrameworkElement> list = [];
		if (OpenRelationsGraphButton is { IsVisible: true, IsEnabled: true }) {
			list.Add(OpenRelationsGraphButton);
		}
		if (ParentItemsControl != null) {
			CollectRelationCards(ParentItemsControl, list);
		}
		if (ChildItemsControl != null) {
			CollectRelationCards(ChildItemsControl, list);
		}
		if (PoolItemsControl != null) {
			CollectVisualChildren<Button>(PoolItemsControl, list);
		}
		return list;
	}

	private static void CollectRelationCards(ItemsControl itemsControl, List<FrameworkElement> result) {
		for (int i = 0; i < itemsControl.Items.Count; i++) {
			if (itemsControl.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter presenter) {
				if (LeftHandNavigationHelper.FindFirstVisibleDescendant<Border>(presenter) is { } card) {
					result.Add(card);
				}
			}
		}
	}

	private bool HandleRelationsNavigation(Func<string, bool> matchesAction) {
		List<FrameworkElement> targets = CollectRelationTargets();
		if (targets.Count == 0) {
			if (matchesAction(ShortcutActions.NavUp)) {
				return LeftHandNavigationHelper.ScrollBy(RelationsScrollViewer, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
			}
			if (matchesAction(ShortcutActions.NavDown)) {
				return LeftHandNavigationHelper.ScrollBy(RelationsScrollViewer, 0, LeftHandNavigationHelper.DirectionalScrollStep);
			}
			return false;
		}

		int currentIdx = keyboardFocusedTarget != null ? targets.IndexOf(keyboardFocusedTarget) : -1;
		if (currentIdx < 0) {
			SetCursorTarget(targets[0], RelationsScrollViewer);
			currentIdx = 0;
		}

		if (matchesAction(ShortcutActions.NavUp)) {
			if (currentIdx > 0) {
				SetCursorTarget(targets[currentIdx - 1], RelationsScrollViewer);
			} else {
				LeftHandNavigationHelper.ScrollBy(RelationsScrollViewer, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavDown)) {
			if (currentIdx < targets.Count - 1) {
				SetCursorTarget(targets[currentIdx + 1], RelationsScrollViewer);
			} else {
				LeftHandNavigationHelper.ScrollBy(RelationsScrollViewer, 0, LeftHandNavigationHelper.DirectionalScrollStep);
			}
			return true;
		}

		if (matchesAction(ShortcutActions.NavContextMenu)) {
			FrameworkElement current = targets[currentIdx];
			if (current.DataContext is RelationNeighborItem neighbor && neighbor.Post.ID > 0) {
				OpenRelationNeighborContextMenu(neighbor, current);
				return true;
			}
		}

		if (matchesAction(ShortcutActions.NavConfirm)) {
			FrameworkElement current = targets[currentIdx];
			if (ReferenceEquals(current, OpenRelationsGraphButton)) {
				OpenRelationsGraph_Click(OpenRelationsGraphButton, new RoutedEventArgs());
				return true;
			}
			if (current.DataContext is RelationNeighborItem neighbor && neighbor.Post.ID > 0) {
				GetMainViewModel()?.OpenRelationsTab(neighbor.Post.ID);
				return true;
			}
			if (current.DataContext is PoolChipItem chip) {
				GetMainViewModel()?.OpenPoolTab(chip.PoolId);
				return true;
			}
			return true;
		}

		return false;
	}

	// ---- Shared Focus Helpers ----

	private void AttachRefocusOnMenuClosed(ContextMenu menu) {
		RoutedEventHandler? handler = null;
		handler = (_, _) => {
			menu.Closed -= handler;
			Dispatcher.BeginInvoke(() => {
				if (isKeyboardModeActive && IsVisible) {
					FrameworkElement focusTarget = regionHostElement ?? this;
					focusTarget.Focusable = true;
					focusTarget.Focus();
					Keyboard.Focus(focusTarget);
				}
			}, DispatcherPriority.Input);
		};
		menu.Closed += handler;
	}

	private static void CollectVisualChildren<T>(DependencyObject root, List<FrameworkElement> result) where T : FrameworkElement {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is T typed && typed.IsVisible && typed.IsEnabled) {
				result.Add(typed);
				continue;
			}
			CollectVisualChildren<T>(child, result);
		}
	}

	#endregion
}
