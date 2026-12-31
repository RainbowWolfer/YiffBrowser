using RW.Common.WPF.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Helpers;

/// <summary>
/// Centralized left-hand keyboard & mouse-button shortcut dispatcher for an <see cref="E621MainView"/>.
/// Handles Global, Navigation & Scroll, Posts Grid, Post Detail, Image Viewer, Video Player,
/// Relations Graph, ContextMenu navigation, and cross-region focus cycling.
/// </summary>
internal sealed class E621ShortcutDispatcher {
	private const double ImagePanStep = 100.0;
	private const double VideoSeekStepSeconds = 5.0;
	private const int VideoVolumeStep = 5;

	private readonly E621MainView mainView;
	private Window? hookedWindow;
	private Border? activeRegionHighlight;
	private Brush? savedRegionBorderBrush;
	private Thickness savedRegionBorderThickness;
	private ModifierKeys tabSwitcherHoldModifiers;

	public E621ShortcutDispatcher(E621MainView mainView) {
		this.mainView = mainView;
	}

	public void Attach(Window window) {
		if (ReferenceEquals(hookedWindow, window)) {
			return;
		}
		Detach();
		hookedWindow = window;
		hookedWindow.PreviewKeyDown += Window_PreviewKeyDown;
		hookedWindow.KeyDown += Window_KeyDown;
		hookedWindow.PreviewKeyUp += Window_PreviewKeyUp;
		hookedWindow.PreviewMouseDown += Window_PreviewMouseDown;
		hookedWindow.Deactivated += Window_Deactivated;
		VideoDisplayer.ForwardedKeyDown += OnForwardedKeyDown;
		VideoDisplayer.ForwardedKeyUp += OnForwardedKeyUp;
		VideoDisplayer.ForwardedMouseDown += OnForwardedMouseDown;
	}

	public void Detach() {
		ClearRegionHighlight();
		tabSwitcherHoldModifiers = ModifierKeys.None;
		if (hookedWindow != null) {
			hookedWindow.PreviewKeyDown -= Window_PreviewKeyDown;
			hookedWindow.KeyDown -= Window_KeyDown;
			hookedWindow.PreviewKeyUp -= Window_PreviewKeyUp;
			hookedWindow.PreviewMouseDown -= Window_PreviewMouseDown;
			hookedWindow.Deactivated -= Window_Deactivated;
			hookedWindow = null;
		}
		VideoDisplayer.ForwardedKeyDown -= OnForwardedKeyDown;
		VideoDisplayer.ForwardedKeyUp -= OnForwardedKeyUp;
		VideoDisplayer.ForwardedMouseDown -= OnForwardedMouseDown;
	}

	private void OnForwardedKeyDown(Window hostWindow, KeyEventArgs e) {
		if (ReferenceEquals(hostWindow, hookedWindow) && !e.Handled) {
			Window_PreviewKeyDown(hostWindow, e);
		}
	}

	private void OnForwardedKeyUp(Window hostWindow, KeyEventArgs e) {
		if (ReferenceEquals(hostWindow, hookedWindow) && !e.Handled) {
			Window_PreviewKeyUp(hostWindow, e);
		}
	}

	private void OnForwardedMouseDown(Window hostWindow, MouseButtonEventArgs e) {
		if (ReferenceEquals(hostWindow, hookedWindow) && !e.Handled) {
			Window_PreviewMouseDown(hostWindow, e);
		}
	}

	private IShortcutService? Service => ShortcutService.Instance;

	private void Window_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Handled || mainView.DataContext is not E621MainViewModel vm || Service is not { } svc) {
			return;
		}

		Key key = ShortcutGesture.ResolveEventKey(e);
		if (key == Key.None) {
			return;
		}

		ModifierKeys mods = ShortcutGesture.NormalizeModifiers(Keyboard.Modifiers);
		bool isRepeat = e.IsRepeat;

		if (DispatchInput(vm, svc,
			match: (scope) => svc.MatchKey(scope, key, mods, isRepeat),
			matchesAction: (id) => svc.MatchesKey(id, key, mods, isRepeat),
			isKey: true,
			key: key,
			mods: mods)) {
			e.Handled = true;
		}
	}

	private void Window_KeyDown(object sender, KeyEventArgs e) {
		if (e.Handled || hookedWindow == null) {
			return;
		}

		// Tunneling PreviewKeyDown does not cross PresentationSource boundaries (e.g. when focus is inside a WPF PopupRoot).
		// Catch unhandled bubbling KeyDown events originating from a separate PresentationSource such as an open Popup.
		Visual? srcVisual = e.OriginalSource as Visual ?? (e.OriginalSource as DependencyObject)?.FindVisualParent<Visual>();
		if (srcVisual != null
			&& !ReferenceEquals(PresentationSource.FromVisual(srcVisual), PresentationSource.FromVisual(hookedWindow))) {
			Window_PreviewKeyDown(sender, e);
		}
	}

	private void Window_PreviewKeyUp(object sender, KeyEventArgs e) {
		if (mainView.DataContext is not E621MainViewModel vm) {
			return;
		}
		if (!vm.IsTabSwitcherVisible) {
			tabSwitcherHoldModifiers = ModifierKeys.None;
			return;
		}
		if (tabSwitcherHoldModifiers != ModifierKeys.None) {
			ModifierKeys currentMods = ShortcutGesture.NormalizeModifiers(Keyboard.Modifiers);
			if ((currentMods & tabSwitcherHoldModifiers) != tabSwitcherHoldModifiers) {
				tabSwitcherHoldModifiers = ModifierKeys.None;
				vm.CommitTabSwitcher();
				e.Handled = true;
			}
		}
	}

	private void Window_Deactivated(object? sender, EventArgs e) {
		tabSwitcherHoldModifiers = ModifierKeys.None;
		if (mainView.DataContext is E621MainViewModel { IsTabSwitcherVisible: true } vm) {
			vm.CancelTabSwitcher();
		}
	}

	private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.Handled || mainView.DataContext is not E621MainViewModel vm || Service is not { } svc) {
			return;
		}

		if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject clicked) {
			bool isInHookedWindow = hookedWindow == null
				|| ReferenceEquals(PresentationSource.FromDependencyObject(clicked), PresentationSource.FromVisual(hookedWindow));
			PostsView? activePostsView = GetActiveTabContent<PostsView>(vm);
			RelationsGraphView? activeRelationsView = GetActiveTabContent<RelationsGraphView>(vm);
			PostDetailView? activeDetailView = ResolveActiveDetailView(activePostsView, activeRelationsView);
			MainDockView? activeDockView = vm is { EffectiveDockPanelShow: true, EffectiveIsDockPanelCollapsed: false }
				? LeftHandNavigationHelper.FindFirstVisibleDescendant<MainDockView>(mainView)
				: null;

			if (activeDetailView != null && IsDescendantOrSelf(clicked, activeDetailView.RightRegionHost)) {
				if (!ReferenceEquals(activeRegionHighlight, activeDetailView.RightRegionHost)) {
					ApplyRegionHighlight(activeDetailView.RightRegionHost);
				}
				DependencyObject clickedTarget = clicked;
				PostDetailView detail = activeDetailView;
				_ = mainView.Dispatcher.BeginInvoke(() => {
					if (ReferenceEquals(activeRegionHighlight, detail.RightRegionHost)
						&& LeftHandNavigationHelper.FindFirstVisibleDescendant<PostDetailDockView>(detail.RightRegionHost) is { } dock) {
						dock.ActivateFromMouseClick(detail.RightRegionHost, clickedTarget);
					}
				}, DispatcherPriority.Input);
			} else if (activeDetailView != null && IsDescendantOrSelf(clicked, activeDetailView.LeftRegionHost)) {
				if (!ReferenceEquals(activeRegionHighlight, activeDetailView.LeftRegionHost)) {
					ApplyRegionHighlight(activeDetailView.LeftRegionHost);
				}
				DependencyObject clickedTarget = clicked;
				PostDetailView detail = activeDetailView;
				_ = mainView.Dispatcher.BeginInvoke(() => {
					if (ReferenceEquals(activeRegionHighlight, detail.LeftRegionHost)
						&& LeftHandNavigationHelper.FindFirstVisibleDescendant<TagsListView>(detail.LeftRegionHost) is { } tagsView) {
						tagsView.ActivateFromMouseClick(clickedTarget);
					}
				}, DispatcherPriority.Input);
			} else if (activeDockView != null && IsDescendantOrSelf(clicked, activeDockView)) {
				Border? dockBorder = activeDockView.Content as Border;
				if (!ReferenceEquals(activeRegionHighlight, dockBorder)) {
					ApplyRegionHighlight(dockBorder);
				}
			} else if (isInHookedWindow && activeRegionHighlight != null && LeftHandNavigationHelper.FindOpenContextMenu() == null) {
				ClearRegionHighlight();
			}
		}

		if (ShortcutGesture.ToShortcutMouseButton(e.ChangedButton) == ShortcutMouseButton.None) {
			return;
		}

		ModifierKeys mods = ShortcutGesture.NormalizeModifiers(Keyboard.Modifiers);
		if (DispatchInput(vm, svc,
			match: (scope) => svc.MatchMouse(scope, e.ChangedButton, mods),
			matchesAction: (id) => svc.MatchesMouse(id, e.ChangedButton, mods),
			isKey: false,
			key: Key.None,
			mods: mods)) {
			e.Handled = true;
		}
	}

	private bool DispatchInput(
		E621MainViewModel vm,
		IShortcutService svc,
		Func<ShortcutScope, IReadOnlyList<ShortcutActionDefinition>> match,
		Func<string, bool> matchesAction,
		bool isKey,
		Key key,
		ModifierKeys mods
	) {
		DependencyObject? focused = Keyboard.FocusedElement as DependencyObject;

		static bool IsBackOrCancel(Func<string, bool> check) =>
			check(ShortcutActions.NavBack) || check(ShortcutActions.NavCancel);

		// 1. Never intercept while a shortcut capture control is recording.
		if (ShortcutInputGuard.IsCapturingShortcut(focused)) {
			return false;
		}

		// 1.5. Always allow F11 / F12 / modifier-based fullscreen toggles regardless of active overlays, context menus, or text inputs.
		if ((matchesAction(ShortcutActions.GlobalToggleFullscreen) || matchesAction(ShortcutActions.GlobalToggleImmersiveFullscreen))
			&& (!isKey || !ShortcutInputGuard.IsTextInputElement(focused) || (key >= Key.F1 && key <= Key.F24) || mods != ModifierKeys.None)) {
			if (LeftHandNavigationHelper.FindOpenContextMenu() is { } activeMenu) {
				activeMenu.IsOpen = false;
			}
			string actionId = matchesAction(ShortcutActions.GlobalToggleImmersiveFullscreen)
				? ShortcutActions.GlobalToggleImmersiveFullscreen
				: ShortcutActions.GlobalToggleFullscreen;
			return ExecuteGlobalAction(vm, actionId, mods);
		}

		// 2. Boss Key / Panic Blur mode.
		if (vm.IsPanicBlurActive) {
			if (matchesAction(ShortcutActions.GlobalBossKey) || IsBackOrCancel(matchesAction) || (isKey && key == Key.Escape)) {
				vm.IsPanicBlurActive = false;
			}
			return true;
		}

		// 2.5. VS-style MRU Tab Switcher overlay (Ctrl+Tab / Ctrl+Shift+Tab).
		if (vm.IsTabSwitcherVisible) {
			if (matchesAction(ShortcutActions.GlobalTabSwitcherNext)
				|| (isKey && key == Key.Tab && !mods.HasFlag(ModifierKeys.Shift))
				|| (isKey && key is Key.Down or Key.S)) {
				vm.StepTabSwitcher(+1);
				return true;
			}
			if (matchesAction(ShortcutActions.GlobalTabSwitcherPrevious)
				|| (isKey && key == Key.Tab && mods.HasFlag(ModifierKeys.Shift))
				|| (isKey && key is Key.Up or Key.W)) {
				vm.StepTabSwitcher(-1);
				return true;
			}
			if (TryExecuteDirectTabJump(vm, matchesAction)) {
				tabSwitcherHoldModifiers = ModifierKeys.None;
				return true;
			}
			if (isKey && key == Key.Delete) {
				vm.CloseTabSwitcherEntry();
				if (!vm.IsTabSwitcherVisible) {
					tabSwitcherHoldModifiers = ModifierKeys.None;
				}
				return true;
			}
			if ((isKey && key is Key.Return or Key.Space) || matchesAction(ShortcutActions.NavConfirm)) {
				tabSwitcherHoldModifiers = ModifierKeys.None;
				vm.CommitTabSwitcher();
				return true;
			}
			if ((isKey && key == Key.Escape) || IsBackOrCancel(matchesAction)) {
				tabSwitcherHoldModifiers = ModifierKeys.None;
				vm.CancelTabSwitcher();
				return true;
			}
			return isKey;
		}

		// 3. Shortcut Cheat Sheet overlay.
		if (vm.IsShortcutCheatSheetVisible) {
			if (isKey && ShortcutInputGuard.IsTextInputElement(focused) && key != Key.Escape && !matchesAction(ShortcutActions.GlobalCheatSheet)) {
				return false;
			}
			if (matchesAction(ShortcutActions.GlobalCheatSheet) || IsBackOrCancel(matchesAction) || (isKey && key == Key.Escape)) {
				vm.IsShortcutCheatSheetVisible = false;
				return true;
			}
			return false;
		}

		// 4. Open ContextMenu gets first-class WASD / Confirm / Back navigation.
		if (LeftHandNavigationHelper.FindOpenContextMenu() is { } openMenu) {
			foreach (string navId in new[] {
				ShortcutActions.NavUp,
				ShortcutActions.NavDown,
				ShortcutActions.NavLeft,
				ShortcutActions.NavRight,
				ShortcutActions.NavConfirm,
				ShortcutActions.NavBack,
				ShortcutActions.NavCancel,
			}) {
				if (matchesAction(navId) && LeftHandNavigationHelper.TryHandleOpenContextMenu(openMenu, navId)) {
					return true;
				}
			}
			return false;
		}

		// 5. Text input suppression guard.
		if (isKey && ShortcutInputGuard.ShouldSuppressForTextInput(focused, key, mods)) {
			return false;
		}

		// If focused inside a text box and Cancel/Escape is pressed, return focus cleanly.
		if (isKey && ShortcutInputGuard.IsTextInputElement(focused) && (matchesAction(ShortcutActions.NavCancel) || key == Key.Escape)) {
			if (LeftHandNavigationHelper.FindAncestor<TagsListView>(focused) is { IsSearchBoxFocused: true } focusedTagsView) {
				focusedTagsView.ReturnFromSearchBox();
				return true;
			}
			if (LeftHandNavigationHelper.FindAncestor<PostDetailDockView>(focused) is { } focusedDockView) {
				focusedDockView.ReturnFromTextInput();
				return true;
			}
			if (vm.SearchPopupService?.Object is { IsOpen: true } searchPopup) {
				searchPopup.Hide();
			}
			if (vm.IsEditTabTagsPopupOpen) {
				vm.CloseEditTabTagsPopup();
			}
			FocusMainContent(vm);
			return true;
		}

		// 6. Global shortcuts.
		foreach (ShortcutActionDefinition def in match(ShortcutScope.Global)) {
			if (ExecuteGlobalAction(vm, def.Id, mods)) {
				return true;
			}
		}

		// 7. Close Tabs confirmation popup.
		if (vm.IsCloseTabsConfirmOpen) {
			if (IsBackOrCancel(matchesAction)) {
				vm.CancelCloseTabsConfirmCommand.Execute(null);
				return true;
			}
			if (matchesAction(ShortcutActions.NavConfirm)) {
				vm.ConfirmCloseTabsCommand.Execute(null);
				return true;
			}
		}

		// 8. Region focus cycling (Tab / Shift+Tab).
		if (matchesAction(ShortcutActions.NavNextRegion)) {
			return CycleFocusRegion(vm, +1);
		}
		if (matchesAction(ShortcutActions.NavPreviousRegion)) {
			return CycleFocusRegion(vm, -1);
		}

		// 9. Resolve active tab / view context.
		PostsView? activePostsView = GetActiveTabContent<PostsView>(vm);
		RelationsGraphView? activeRelationsView = GetActiveTabContent<RelationsGraphView>(vm);
		PostDetailView? activeDetailView = ResolveActiveDetailView(activePostsView, activeRelationsView);

		// Allow panel toggle shortcuts from anywhere inside PostDetailView (or TabOverview bookmarks).
		if (matchesAction(ShortcutActions.DetailToggleLeftPanel)) {
			if (vm.IsTabOverviewVisible) {
				vm.ShowBookmarksPanel = !vm.ShowBookmarksPanel;
				if (!vm.ShowBookmarksPanel && LeftHandNavigationHelper.FindAncestor<BookmarkPaneView>(focused) != null) {
					ClearRegionHighlight();
					FocusMainContent(vm);
				}
				return true;
			}
			if (activeDetailView?.DataContext is PostDetailViewModel detailVm) {
				detailVm.ToggleLeftPanelCommand.Execute(null);
				if (!detailVm.EffectiveLeftPanelExpanded
					&& (IsDescendantOrSelf(focused, activeDetailView.LeftRegionHost)
						|| ReferenceEquals(activeRegionHighlight, activeDetailView.LeftRegionHost))) {
					ClearRegionHighlight();
					FocusMainContent(vm);
				}
				return true;
			}
		}
		if (matchesAction(ShortcutActions.DetailToggleRightPanel) && activeDetailView?.DataContext is PostDetailViewModel rightDetailVm) {
			rightDetailVm.ToggleRightPanelCommand.Execute(null);
			if (!rightDetailVm.EffectiveRightPanelExpanded
				&& (IsDescendantOrSelf(focused, activeDetailView.RightRegionHost)
					|| ReferenceEquals(activeRegionHighlight, activeDetailView.RightRegionHost))) {
				ClearRegionHighlight();
				FocusMainContent(vm);
			}
			return true;
		}
		if (activeDetailView?.DataContext is PostDetailViewModel rightTabDetailVm
			&& TryHandleRightDockTabShortcut(rightTabDetailVm, matchesAction)) {
			return true;
		}

		// 10. Check if keyboard focus is inside a Side Panel / Bottom Dock / Bookmarks Pane.
		FrameworkElement? focusedPanel = FindFocusedSideOrDockPanel(focused, activeDetailView);
		if (focusedPanel != null) {
			// 10a. Dedicated left-hand keyboard cursor & expander navigation for Left Tags panel.
			if (activeDetailView != null && ReferenceEquals(focusedPanel, activeDetailView.LeftRegionHost)
				&& LeftHandNavigationHelper.FindFirstVisibleDescendant<TagsListView>(focusedPanel) is { } tagsListView) {
				if (TryHandleStandaloneScroll(focused, focusedPanel, matchesAction)) {
					return true;
				}
				if (tagsListView.HandleKeyboardNavigation(matchesAction, isKey ? key : Key.None)) {
					return true;
				}
				if (IsBackOrCancel(matchesAction)) {
					tagsListView.ClearKeyboardCursor();
					ClearRegionHighlight();
					FocusMainContent(vm);
					return true;
				}
			}

			// 10b. Right Details panel: full WASD + E + F navigation inside Description / Comments / Relations.
			if (activeDetailView != null && ReferenceEquals(focusedPanel, activeDetailView.RightRegionHost)
				&& LeftHandNavigationHelper.FindFirstVisibleDescendant<PostDetailDockView>(focusedPanel) is { } rightDockView) {
				if (TryHandleStandaloneScroll(focused, focusedPanel, matchesAction)) {
					return true;
				}
				if (rightDockView.HandleKeyboardNavigation(matchesAction)) {
					return true;
				}
				if (IsBackOrCancel(matchesAction)) {
					rightDockView.ClearKeyboardCursor();
					ClearRegionHighlight();
					FocusMainContent(vm);
					return true;
				}
			}

			if (IsBackOrCancel(matchesAction)) {
				ClearRegionHighlight();
				FocusMainContent(vm);
				return true;
			}
			if (TryHandleGenericPanelNavigation(focusedPanel, focused, matchesAction)) {
				return true;
			}
		}

		// 11. Tab Overview active.
		if (vm.IsTabOverviewVisible) {
			if (IsBackOrCancel(matchesAction)) {
				if (vm.IsTabsManageSelecting) {
					vm.IsTabsManageSelecting = false;
					return true;
				}
				if (vm.BackToTabsCommand.CanExecute(null)) {
					vm.BackToTabsCommand.Execute(null);
					return true;
				}
			}
			if (TryHandleStandaloneScroll(focused, mainView.TabOverviewHost, matchesAction)) {
				return true;
			}
			if (TryHandleDirectionalScrollOrList(focused, mainView.TabOverviewHost, matchesAction)) {
				return true;
			}
			return false;
		}

		// 12. Relations Graph tab active.
		if (activeRelationsView != null && activeDetailView == null) {
			RelationsGraphViewModel graphVm = activeRelationsView.ViewModel;
			foreach (ShortcutActionDefinition def in match(ShortcutScope.RelationsGraph)) {
				switch (def.Id) {
					case ShortcutActions.RelationsFitView:
						activeRelationsView.FitToViewFromShortcut();
						return true;
					case ShortcutActions.RelationsResetZoom:
						activeRelationsView.ResetZoomFromShortcut();
						return true;
					case ShortcutActions.RelationsToggleLayout:
						if (graphVm.ToggleOrientationCommand.CanExecute(null)) {
							graphVm.ToggleOrientationCommand.Execute(null);
							return true;
						}
						break;
					case ShortcutActions.RelationsDownloadFocused:
						if (graphVm.FocusedNode is { CanDownload: true } dlNode) {
							graphVm.DownloadPost(dlNode.Post);
							return true;
						}
						break;
					case ShortcutActions.RelationsCopyLink:
						if (graphVm.FocusedNode is { } linkNode) {
							graphVm.CopyPostLink(linkNode.Post);
							return true;
						}
						break;
					case ShortcutActions.RelationsCopyImage:
						if (graphVm.FocusedNode is { } imgNode && !imgNode.Post.HasNoValidURLs()) {
							_ = graphVm.CopyPostImageAsync(imgNode.Post);
							return true;
						}
						break;
					case ShortcutActions.RelationsOpenInBrowser:
						if (graphVm.FocusedNode is { } browserNode) {
							graphVm.OpenPostInBrowser(browserNode.Post);
							return true;
						}
						break;
					case ShortcutActions.RelationsRefresh:
						if (graphVm.RefreshCommand.CanExecute(null)) {
							graphVm.RefreshCommand.Execute(null);
							return true;
						}
						break;
					case ShortcutActions.RelationsZoomIn:
						activeRelationsView.ZoomFromShortcut(+1);
						return true;
					case ShortcutActions.RelationsZoomOut:
						activeRelationsView.ZoomFromShortcut(-1);
						return true;
				}
			}

			// Left-hand node navigation & viewport panning in RelationsGraph.
			const double GraphPanStep = 96;
			if (matchesAction(ShortcutActions.NavUp)) {
				return activeRelationsView.MoveKeyboardCursor(NavDirection.Up);
			}
			if (matchesAction(ShortcutActions.NavDown)) {
				return activeRelationsView.MoveKeyboardCursor(NavDirection.Down);
			}
			if (matchesAction(ShortcutActions.NavLeft)) {
				return activeRelationsView.MoveKeyboardCursor(NavDirection.Left);
			}
			if (matchesAction(ShortcutActions.NavRight)) {
				return activeRelationsView.MoveKeyboardCursor(NavDirection.Right);
			}
			if (matchesAction(ShortcutActions.NavConfirm)) {
				return activeRelationsView.OpenFocusedNode();
			}
			if (matchesAction(ShortcutActions.NavContextMenu)) {
				return activeRelationsView.OpenFocusedNodeContextMenu();
			}
			if (matchesAction(ShortcutActions.NavScrollUp)) {
				activeRelationsView.PanByKeyboard(0, GraphPanStep);
				return true;
			}
			if (matchesAction(ShortcutActions.NavScrollDown)) {
				activeRelationsView.PanByKeyboard(0, -GraphPanStep);
				return true;
			}
			if (matchesAction(ShortcutActions.NavScrollLeft)) {
				activeRelationsView.PanByKeyboard(GraphPanStep, 0);
				return true;
			}
			if (matchesAction(ShortcutActions.NavScrollRight)) {
				activeRelationsView.PanByKeyboard(-GraphPanStep, 0);
				return true;
			}
		}

		// 13. Post Detail view active (Center Media focus).
		if (activeDetailView is { DataContext: PostDetailViewModel postDetailVm }) {
			ImageDisplayer? imageDisplayer = LeftHandNavigationHelper.FindFirstVisibleDescendant<ImageDisplayer>(activeDetailView);
			VideoDisplayer? videoDisplayer = LeftHandNavigationHelper.FindFirstVisibleDescendant<VideoDisplayer>(activeDetailView);

			// 13a. ImageViewer scope.
			if (imageDisplayer != null) {
				foreach (ShortcutActionDefinition def in match(ShortcutScope.ImageViewer)) {
					if (ExecuteImageAction(imageDisplayer, def.Id)) {
						return true;
					}
				}
			}

			// 13b. VideoPlayer scope.
			if (videoDisplayer != null) {
				foreach (ShortcutActionDefinition def in match(ShortcutScope.VideoPlayer)) {
					if (ExecuteVideoAction(videoDisplayer, def.Id)) {
						return true;
					}
				}
			}

			// 13c. PostDetail scope.
			foreach (ShortcutActionDefinition def in match(ShortcutScope.PostDetail)) {
				if (ExecuteDetailAction(postDetailVm, imageDisplayer, videoDisplayer, def.Id)) {
					return true;
				}
			}

			// 13d. Navigation in PostDetail.
			if (IsBackOrCancel(matchesAction)) {
				if (imageDisplayer?.TryEndReadingNote() == true) {
					return true;
				}
				ClearRegionHighlight();
				postDetailVm.ParentViewModel?.QuitPostDetailView();
				_ = mainView.Dispatcher.BeginInvoke(() => EnsureMainContentFocusWhenStranded(vm), DispatcherPriority.Input);
				return true;
			}
			if (matchesAction(ShortcutActions.NavContextMenu)) {
				if (imageDisplayer?.OpenContextMenu() == true) {
					return true;
				}
				if (videoDisplayer?.OpenContextMenu() == true) {
					return true;
				}
			}
			if (TryHandleStandaloneScroll(focused, activeDetailView, matchesAction)) {
				return true;
			}
			return false;
		}

		// 14. Posts Grid view active.
		if (activePostsView != null) {
			PostsViewModel postsVm = activePostsView.ViewModel;
			PostCardListBox listBox = activePostsView.ListBox;

			// 14a. PostsGrid scope.
			foreach (ShortcutActionDefinition def in match(ShortcutScope.PostsGrid)) {
				if (ExecutePostsGridAction(postsVm, def.Id)) {
					return true;
				}
			}

			// 14b. Left-hand navigation in PostsGrid.
			if (matchesAction(ShortcutActions.NavUp)) {
				if (postsVm.TryStepUpFromFooterByKeyboard(listBox)) {
					return true;
				}
				return listBox.MoveKeyboardCursor(NavDirection.Up);
			}
			if (matchesAction(ShortcutActions.NavDown)) {
				if (listBox.MoveKeyboardCursor(NavDirection.Down)) {
					return true;
				}
				return postsVm.TryAdvanceFromBottomByKeyboard(listBox);
			}
			if (matchesAction(ShortcutActions.NavLeft)) {
				return listBox.MoveKeyboardCursor(NavDirection.Left);
			}
			if (matchesAction(ShortcutActions.NavRight)) {
				return listBox.MoveKeyboardCursor(NavDirection.Right);
			}
			if (matchesAction(ShortcutActions.NavConfirm)) {
				return postsVm.OpenFocusedPost();
			}
			if (matchesAction(ShortcutActions.NavContextMenu)) {
				return listBox.OpenCursorContextMenu();
			}
			if (matchesAction(ShortcutActions.NavForward)) {
				if (postsVm.OpenLastViewedPostCommand.CanExecute(null)) {
					postsVm.OpenLastViewedPostCommand.Execute(null);
					return true;
				}
				return false;
			}
			if (IsBackOrCancel(matchesAction)) {
				if (postsVm.TryDismissOverlay()) {
					return true;
				}
				if (postsVm.IsMultiSelecting) {
					postsVm.IsMultiSelecting = false;
					return true;
				}
				if (listBox.KeyboardCursorIndex >= 0) {
					listBox.ClearKeyboardCursor();
					return true;
				}
				return false;
			}

			// 14c. Standalone ScrollViewer scrolling in PostsGrid (doesn't change cursor).
			if (TryHandleStandaloneScroll(listBox.ScrollViewer, matchesAction)) {
				return true;
			}
		}

		// 15. Fallback ScrollViewer / List navigation anywhere in the main window.
		if (TryHandleStandaloneScroll(focused, mainView, matchesAction)) {
			return true;
		}
		if (TryHandleDirectionalScrollOrList(focused, mainView, matchesAction)) {
			return true;
		}

		return false;
	}

	#region Scope Executors

	private bool ExecuteGlobalAction(E621MainViewModel vm, string actionId, ModifierKeys mods) {
		switch (actionId) {
			case ShortcutActions.GlobalBossKey:
				vm.IsPanicBlurActive = !vm.IsPanicBlurActive;
				return true;
			case ShortcutActions.GlobalToggleFullscreen:
				vm.ToggleFullscreenCommand.Execute(null);
				return true;
			case ShortcutActions.GlobalToggleImmersiveFullscreen:
				vm.ToggleImmersiveFullscreenCommand.Execute(null);
				return true;
			case ShortcutActions.GlobalCheatSheet:
				vm.IsShortcutCheatSheetVisible = !vm.IsShortcutCheatSheetVisible;
				return true;
			case ShortcutActions.GlobalSearch:
				vm.ShowSearchPopup();
				return true;
			case ShortcutActions.GlobalEditTabTags:
				return vm.OpenEditTagsForActiveTab();
			case ShortcutActions.GlobalNewTab:
				vm.NewTabCommand.Execute(null);
				return true;
			case ShortcutActions.GlobalPasteQuickOpen:
				vm.PasteQuickOpenCommand.Execute(null);
				return true;
			case ShortcutActions.GlobalCloseTab:
				vm.CloseActiveTab();
				return true;
			case ShortcutActions.GlobalReopenClosedTab:
				vm.RestoreLatestClosedTab();
				return true;
			case ShortcutActions.GlobalTabSwitcherNext:
				return OpenTabSwitcher(vm, +1, mods);
			case ShortcutActions.GlobalTabSwitcherPrevious:
				return OpenTabSwitcher(vm, -1, mods);
			case ShortcutActions.GlobalNextTab:
				vm.SelectNextTab();
				return true;
			case ShortcutActions.GlobalPreviousTab:
				vm.SelectPreviousTab();
				return true;
			case ShortcutActions.GlobalSwitchToTab1:
				vm.SelectTabByNumber(1);
				return true;
			case ShortcutActions.GlobalSwitchToTab2:
				vm.SelectTabByNumber(2);
				return true;
			case ShortcutActions.GlobalSwitchToTab3:
				vm.SelectTabByNumber(3);
				return true;
			case ShortcutActions.GlobalSwitchToTab4:
				vm.SelectTabByNumber(4);
				return true;
			case ShortcutActions.GlobalSwitchToTab5:
				vm.SelectTabByNumber(5);
				return true;
			case ShortcutActions.GlobalSwitchToTab6:
				vm.SelectTabByNumber(6);
				return true;
			case ShortcutActions.GlobalSwitchToTab7:
				vm.SelectTabByNumber(7);
				return true;
			case ShortcutActions.GlobalSwitchToTab8:
				vm.SelectTabByNumber(8);
				return true;
			case ShortcutActions.GlobalSwitchToLastTab:
				vm.SelectLastTab();
				return true;
			case ShortcutActions.GlobalTabOverview:
				vm.ToggleTabOverview();
				return true;
			case ShortcutActions.GlobalOpenDownloads:
				vm.OpenDownloadCommand.Execute(null);
				return true;
			case ShortcutActions.GlobalOpenDownloadsLibrary:
				vm.OpenDownloadsLibraryCommand.Execute(null);
				return true;
			case ShortcutActions.GlobalOpenSubscriptions:
				vm.OpenSubscriptionsCommand.Execute(null);
				return true;
			case ShortcutActions.GlobalOpenSettings:
				if (vm.ShowAppSettingsDialogCommand.CanExecute(null)) {
					vm.ShowAppSettingsDialogCommand.Execute(null);
				}
				return true;
			case ShortcutActions.GlobalSwitchTheme:
				vm.SwitchThemeCommand.Execute(null);
				return true;
			case ShortcutActions.GlobalOpenTagsPanel:
				vm.OpenTagsManagementPanelCommand.Execute(null);
				FocusDockPanelSoon();
				return true;
			case ShortcutActions.GlobalOpenPoolsPanel:
				vm.OpenPoolsPanelCommand.Execute(null);
				FocusDockPanelSoon();
				return true;
			case ShortcutActions.GlobalOpenSearchHistoryPanel:
				vm.OpenSearchHistoryPanelCommand.Execute(null);
				FocusDockPanelSoon();
				return true;
			case ShortcutActions.GlobalOpenClosedTabsPanel:
				vm.OpenClosedTabsPanelCommand.Execute(null);
				FocusDockPanelSoon();
				return true;
			case ShortcutActions.GlobalOpenCollectionsPanel:
				vm.OpenCollectionsPanelCommand.Execute(null);
				FocusDockPanelSoon();
				return true;
			case ShortcutActions.GlobalOpenViewedHistoryPanel:
				vm.OpenViewedHistoryPanelCommand.Execute(null);
				FocusDockPanelSoon();
				return true;
			case ShortcutActions.GlobalToggleDockCollapse:
				vm.ToggleDockCollapse();
				if (vm.EffectiveIsDockPanelCollapsed) {
					DependencyObject? currentFocused = Keyboard.FocusedElement as DependencyObject;
					if (LeftHandNavigationHelper.FindAncestor<MainDockView>(currentFocused) != null
						|| (activeRegionHighlight != null && LeftHandNavigationHelper.FindAncestor<MainDockView>(activeRegionHighlight) != null)) {
						ClearRegionHighlight();
						FocusMainContent(vm);
					}
				}
				return true;
			default:
				return false;
		}
	}

	private bool OpenTabSwitcher(E621MainViewModel vm, int delta, ModifierKeys mods) {
		if (!vm.StepTabSwitcher(delta)) {
			return false;
		}

		ModifierKeys nonShift = mods & ~ModifierKeys.Shift;
		tabSwitcherHoldModifiers = nonShift != ModifierKeys.None ? nonShift : mods;

		// Ensure the WPF window owns keyboard focus so PreviewKeyUp reliably sees Ctrl release
		// even if a text box or Flyleaf native HWND previously had focus.
		InputMethod.SetIsInputMethodEnabled(mainView, false);
		mainView.Focusable = true;
		mainView.Focus();
		Keyboard.Focus(mainView);
		return true;
	}

	private static bool TryExecuteDirectTabJump(E621MainViewModel vm, Func<string, bool> matchesAction) {
		if (matchesAction(ShortcutActions.GlobalSwitchToTab1)) { vm.SelectTabByNumber(1); return true; }
		if (matchesAction(ShortcutActions.GlobalSwitchToTab2)) { vm.SelectTabByNumber(2); return true; }
		if (matchesAction(ShortcutActions.GlobalSwitchToTab3)) { vm.SelectTabByNumber(3); return true; }
		if (matchesAction(ShortcutActions.GlobalSwitchToTab4)) { vm.SelectTabByNumber(4); return true; }
		if (matchesAction(ShortcutActions.GlobalSwitchToTab5)) { vm.SelectTabByNumber(5); return true; }
		if (matchesAction(ShortcutActions.GlobalSwitchToTab6)) { vm.SelectTabByNumber(6); return true; }
		if (matchesAction(ShortcutActions.GlobalSwitchToTab7)) { vm.SelectTabByNumber(7); return true; }
		if (matchesAction(ShortcutActions.GlobalSwitchToTab8)) { vm.SelectTabByNumber(8); return true; }
		if (matchesAction(ShortcutActions.GlobalSwitchToLastTab)) { vm.SelectLastTab(); return true; }
		return false;
	}

	private static bool ExecutePostsGridAction(PostsViewModel vm, string actionId) {
		switch (actionId) {
			case ShortcutActions.PostsToggleSelectCard:
				return vm.ToggleSelectFocusedCard();
			case ShortcutActions.PostsToggleMultiSelect:
				vm.IsMultiSelecting = !vm.IsMultiSelecting;
				return true;
			case ShortcutActions.PostsSelectAll:
				if (!vm.IsMultiSelecting) {
					vm.IsMultiSelecting = true;
				}
				if (vm.SelectAllCommand.CanExecute(null)) {
					vm.SelectAllCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.PostsInvertSelection:
				if (!vm.IsMultiSelecting) {
					vm.IsMultiSelecting = true;
				}
				if (vm.ToggleSelectionCommand.CanExecute(null)) {
					vm.ToggleSelectionCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.PostsClearSelection:
				if (vm.ClearSelectionCommand.CanExecute(null)) {
					vm.ClearSelectionCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.PostsPreviousPage:
				if (!vm.IsPaginatorMode) {
					return false;
				}
				if (vm.CanGoLeft && vm.PreviousPageCommand.CanExecute(null)) {
					vm.PreviousPageCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.PostsNextPage:
				if (!vm.IsPaginatorMode) {
					return false;
				}
				if (vm.NextPageCommand.CanExecute(null)) {
					vm.NextPageCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.PostsJumpPage:
				return vm.OpenJumpPagePopup();
			case ShortcutActions.PostsQuickFilter:
				return vm.OpenQuickFilterPopup();
			case ShortcutActions.PostsRefresh:
				if (vm.RefreshCommand.CanExecute(null)) {
					vm.RefreshCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.PostsDownload:
				return vm.DownloadFocusedOrSelected();
			case ShortcutActions.PostsLocateLastViewed:
				if (vm.LocateLastViewedCommand.CanExecute(null)) {
					vm.LocateLastViewedCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.PostsCopyLink:
				return vm.CopyFocusedPostLink();
			case ShortcutActions.PostsCopyImage:
				return vm.CopyFocusedPostImage();
			case ShortcutActions.PostsOpenInBrowser:
				return vm.OpenFocusedPostInBrowser();
			default:
				return false;
		}
	}

	private static bool ExecuteDetailAction(
		PostDetailViewModel vm,
		ImageDisplayer? imageDisplayer,
		VideoDisplayer? videoDisplayer,
		string actionId
	) {
		switch (actionId) {
			case ShortcutActions.DetailPreviousPost:
				vm.ParentViewModel?.PreviousPost();
				return true;
			case ShortcutActions.DetailNextPost:
				vm.ParentViewModel?.NextPost();
				return true;
			case ShortcutActions.DetailToggleLeftPanel:
				vm.ToggleLeftPanelCommand.Execute(null);
				return true;
			case ShortcutActions.DetailToggleRightPanel:
				vm.ToggleRightPanelCommand.Execute(null);
				return true;
			case ShortcutActions.DetailToggleSlidePanel:
				vm.ToggleSlidePanel();
				return true;
			case ShortcutActions.DetailToggleSlideshow:
				vm.ToggleSlideshowCommand.Execute(null);
				return true;
			case ShortcutActions.DetailToggleNotes:
				if (vm.HasNotes) {
					vm.ShowNotes = !vm.ShowNotes;
					return true;
				}
				return false;
			case ShortcutActions.DetailToggleFavorite:
				if (vm.ToggleFavoriteCommand.CanExecute(null)) {
					vm.ToggleFavoriteCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.DetailVoteUp:
				if (vm.VoteUpCommand.CanExecute(null)) {
					vm.VoteUpCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.DetailVoteDown:
				if (vm.VoteDownCommand.CanExecute(null)) {
					vm.VoteDownCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.DetailDownload:
				if (vm.DownloadPostCommand.CanExecute(null)) {
					vm.DownloadPostCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.DetailToggleSelect:
				vm.IsCurrentPostSelected = !vm.IsCurrentPostSelected;
				return true;
			case ShortcutActions.DetailCopyUrl:
				if (vm.CopyPostUrlCommand.CanExecute(null)) {
					vm.CopyPostUrlCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.DetailOpenInBrowser:
				if (vm.OpenPostInBrowserCommand.CanExecute(null)) {
					vm.OpenPostInBrowserCommand.Execute(null);
					return true;
				}
				return false;
			case ShortcutActions.DetailReload:
				if (vm.ReloadPostDetailCommand.CanExecute(null)) {
					vm.ReloadPostDetailCommand.Execute(null);
					return true;
				}
				if (imageDisplayer?.ReloadCommand.CanExecute(null) == true) {
					imageDisplayer.ReloadCommand.Execute(null);
					return true;
				}
				if (videoDisplayer?.ReloadCommand.CanExecute(null) == true) {
					videoDisplayer.ReloadCommand.Execute(null);
					return true;
				}
				return false;
			default:
				return false;
		}
	}

	private static bool ExecuteImageAction(ImageDisplayer displayer, string actionId) {
		switch (actionId) {
			case ShortcutActions.ImageZoomIn:
				displayer.ZoomIn();
				return true;
			case ShortcutActions.ImageZoomOut:
				displayer.ZoomOut();
				return true;
			case ShortcutActions.ImagePanUp:
				displayer.PanBySmooth(0, ImagePanStep);
				return true;
			case ShortcutActions.ImagePanDown:
				displayer.PanBySmooth(0, -ImagePanStep);
				return true;
			case ShortcutActions.ImagePanLeft:
				displayer.PanBySmooth(ImagePanStep, 0);
				return true;
			case ShortcutActions.ImagePanRight:
				displayer.PanBySmooth(-ImagePanStep, 0);
				return true;
			case ShortcutActions.ImageToggleFitActual:
				displayer.ToggleFitOrActual();
				return true;
			case ShortcutActions.ImageFitToWindow:
				displayer.FitToWindow();
				return true;
			case ShortcutActions.ImageFitWidth:
				displayer.ToggleFitWidthMode();
				return true;
			case ShortcutActions.ImageActualSize:
				displayer.ActualSize();
				return true;
			case ShortcutActions.ImageRotateLeft:
				displayer.RotateLeft();
				return true;
			case ShortcutActions.ImageRotateRight:
				displayer.RotateRight();
				return true;
			case ShortcutActions.ImageFlipHorizontal:
				displayer.ToggleFlipHorizontal();
				return true;
			case ShortcutActions.ImageFlipVertical:
				displayer.ToggleFlipVertical();
				return true;
			case ShortcutActions.ImageCopyImage:
				if (displayer.CopyImageCommand.CanExecute(null)) {
					displayer.CopyImageCommand.Execute(null);
					return true;
				}
				return false;
			default:
				return false;
		}
	}

	private static bool ExecuteVideoAction(VideoDisplayer displayer, string actionId) {
		switch (actionId) {
			case ShortcutActions.VideoPlayPause:
				displayer.TogglePlayPause();
				return true;
			case ShortcutActions.VideoSeekBackward:
				displayer.SeekBySeconds(-VideoSeekStepSeconds);
				return true;
			case ShortcutActions.VideoSeekForward:
				displayer.SeekBySeconds(VideoSeekStepSeconds);
				return true;
			case ShortcutActions.VideoPreviousFrame:
				displayer.StepFrame(-1);
				return true;
			case ShortcutActions.VideoNextFrame:
				displayer.StepFrame(1);
				return true;
			case ShortcutActions.VideoVolumeUp:
				displayer.AdjustVolume(VideoVolumeStep);
				return true;
			case ShortcutActions.VideoVolumeDown:
				displayer.AdjustVolume(-VideoVolumeStep);
				return true;
			case ShortcutActions.VideoToggleMute:
				displayer.ToggleMute();
				return true;
			case ShortcutActions.VideoToggleLoop:
				displayer.ToggleLoop();
				return true;
			case ShortcutActions.VideoToggleReverse:
				displayer.ToggleReversePlayback();
				return true;
			case ShortcutActions.VideoSpeedDown:
				displayer.AdjustPlaybackSpeed(-1);
				return true;
			case ShortcutActions.VideoSpeedUp:
				displayer.AdjustPlaybackSpeed(1);
				return true;
			case ShortcutActions.VideoSpeedReset:
				displayer.ResetPlaybackSpeed();
				return true;
			case ShortcutActions.VideoToggleAbLoop:
				displayer.CycleAbLoop();
				return true;
			case ShortcutActions.VideoToggleControls:
				displayer.ToggleControlsVisibility();
				return true;
			case ShortcutActions.VideoCopyFrame:
				return displayer.CopyCurrentFrame();
			default:
				return false;
		}
	}

	#endregion

	#region Panel & Scroll Helpers

	private static bool TryHandleRightDockTabShortcut(PostDetailViewModel vm, Func<string, bool> matchesAction) {
		if (matchesAction(ShortcutActions.DetailRightTabDescription)) {
			vm.EnsureRightDockVisible();
			vm.RightDockTabIndex = 0;
			return true;
		}
		if (matchesAction(ShortcutActions.DetailRightTabComments)) {
			vm.EnsureRightDockVisible();
			vm.RightDockTabIndex = 1;
			return true;
		}
		if (matchesAction(ShortcutActions.DetailRightTabRelations)) {
			vm.EnsureRightDockVisible();
			vm.RightDockTabIndex = 2;
			return true;
		}
		if (matchesAction(ShortcutActions.DetailPreviousRightTab)) {
			vm.EnsureRightDockVisible();
			vm.RightDockTabIndex = (vm.RightDockTabIndex + 2) % 3;
			return true;
		}
		if (matchesAction(ShortcutActions.DetailNextRightTab)) {
			vm.EnsureRightDockVisible();
			vm.RightDockTabIndex = (vm.RightDockTabIndex + 1) % 3;
			return true;
		}
		return false;
	}

	private static bool TryHandleGenericPanelNavigation(
		FrameworkElement panel,
		DependencyObject? focused,
		Func<string, bool> matchesAction
	) {
		if (TryHandleStandaloneScroll(focused, panel, matchesAction)) {
			return true;
		}

		ListBox? listBox = LeftHandNavigationHelper.FindAncestor<ListBox>(focused)
			?? LeftHandNavigationHelper.FindFirstVisibleDescendant<ListBox>(panel);

		if (listBox != null && listBox.Items.Count > 0) {
			if (matchesAction(ShortcutActions.NavUp)) {
				return LeftHandNavigationHelper.TryNavigateListBox(listBox, NavDirection.Up);
			}
			if (matchesAction(ShortcutActions.NavDown)) {
				return LeftHandNavigationHelper.TryNavigateListBox(listBox, NavDirection.Down);
			}
			if (matchesAction(ShortcutActions.NavContextMenu)) {
				FrameworkElement? target = listBox.SelectedItem != null
					? listBox.ItemContainerGenerator.ContainerFromItem(listBox.SelectedItem) as FrameworkElement
					: listBox;
				return LeftHandNavigationHelper.TryOpenContextMenu(target ?? listBox, PlacementMode.Right);
			}
		}

		return TryHandleDirectionalScrollOrList(focused, panel, matchesAction);
	}

	private static bool TryHandleStandaloneScroll(
		DependencyObject? focused,
		DependencyObject? fallbackRoot,
		Func<string, bool> matchesAction
	) {
		ScrollViewer? sv = LeftHandNavigationHelper.FindActiveScrollViewer(focused, fallbackRoot);
		return TryHandleStandaloneScroll(sv, matchesAction);
	}

	private static bool TryHandleStandaloneScroll(ScrollViewer? sv, Func<string, bool> matchesAction) {
		if (sv == null) {
			return false;
		}
		if (matchesAction(ShortcutActions.NavScrollUp)) {
			return LeftHandNavigationHelper.ScrollBy(sv, 0, -LeftHandNavigationHelper.StandaloneScrollStep);
		}
		if (matchesAction(ShortcutActions.NavScrollDown)) {
			return LeftHandNavigationHelper.ScrollBy(sv, 0, LeftHandNavigationHelper.StandaloneScrollStep);
		}
		if (matchesAction(ShortcutActions.NavScrollLeft)) {
			return LeftHandNavigationHelper.ScrollBy(sv, -LeftHandNavigationHelper.StandaloneScrollStep, 0);
		}
		if (matchesAction(ShortcutActions.NavScrollRight)) {
			return LeftHandNavigationHelper.ScrollBy(sv, LeftHandNavigationHelper.StandaloneScrollStep, 0);
		}
		if (matchesAction(ShortcutActions.NavScrollTop)) {
			return LeftHandNavigationHelper.ScrollToTop(sv, smooth: true);
		}
		if (matchesAction(ShortcutActions.NavScrollBottom)) {
			return LeftHandNavigationHelper.ScrollToBottom(sv, smooth: true);
		}
		return false;
	}

	private static bool TryHandleDirectionalScrollOrList(
		DependencyObject? focused,
		DependencyObject? fallbackRoot,
		Func<string, bool> matchesAction
	) {
		ScrollViewer? sv = LeftHandNavigationHelper.FindActiveScrollViewer(focused, fallbackRoot);
		if (sv == null) {
			return false;
		}
		if (matchesAction(ShortcutActions.NavUp)) {
			return LeftHandNavigationHelper.ScrollBy(sv, 0, -LeftHandNavigationHelper.DirectionalScrollStep);
		}
		if (matchesAction(ShortcutActions.NavDown)) {
			return LeftHandNavigationHelper.ScrollBy(sv, 0, LeftHandNavigationHelper.DirectionalScrollStep);
		}
		if (matchesAction(ShortcutActions.NavLeft)) {
			return LeftHandNavigationHelper.ScrollBy(sv, -LeftHandNavigationHelper.DirectionalScrollStep, 0);
		}
		if (matchesAction(ShortcutActions.NavRight)) {
			return LeftHandNavigationHelper.ScrollBy(sv, LeftHandNavigationHelper.DirectionalScrollStep, 0);
		}
		return false;
	}

	#endregion

	#region Cross-Region Focus Cycling

	private bool CycleFocusRegion(E621MainViewModel vm, int delta) {
		List<(FrameworkElement Target, Border? Highlight)> regions = CollectVisibleRegions(vm);
		if (regions.Count == 0) {
			return false;
		}

		DependencyObject? focused = Keyboard.FocusedElement as DependencyObject;
		int currentIdx = -1;
		for (int i = 0; i < regions.Count; i++) {
			if (IsDescendantOrSelf(focused, regions[i].Target)) {
				currentIdx = i;
				break;
			}
		}

		if (currentIdx < 0 && activeRegionHighlight != null) {
			for (int i = 0; i < regions.Count; i++) {
				if (ReferenceEquals(regions[i].Highlight, activeRegionHighlight)) {
					currentIdx = i;
					break;
				}
			}
		}

		// When focus is on the window/toolbar, the user is effectively already in the center content region,
		// so Tab (+1) steps visually Left -> Center -> Right (and Shift+Tab steps Right -> Center -> Left).
		int fallbackIdx = 0;
		for (int i = 0; i < regions.Count; i++) {
			if (regions[i].Target.Name == "CenterMediaHost") {
				fallbackIdx = i;
				break;
			}
		}

		int effectiveIdx = currentIdx >= 0 ? currentIdx : fallbackIdx;
		int nextIdx = (effectiveIdx + delta + regions.Count) % regions.Count;

		var (target, highlight) = regions[nextIdx];
		FocusRegion(target, highlight);
		return true;
	}

	private List<(FrameworkElement Target, Border? Highlight)> CollectVisibleRegions(E621MainViewModel vm) {
		List<(FrameworkElement Target, Border? Highlight)> list = [];

		PostsView? activePostsView = GetActiveTabContent<PostsView>(vm);
		RelationsGraphView? activeRelationsView = GetActiveTabContent<RelationsGraphView>(vm);
		PostDetailView? activeDetailView = ResolveActiveDetailView(activePostsView, activeRelationsView);

		if (activeDetailView != null) {
			// Natural visual Left -> Center -> Right order so Tab always moves left-to-right!
			if (activeDetailView.DataContext is PostDetailViewModel detailVm) {
				if (detailVm.EffectiveLeftPanelExpanded && activeDetailView.LeftRegionHost.ActualWidth > 10) {
					list.Add((activeDetailView.LeftRegionHost, activeDetailView.LeftRegionHost));
				}
				list.Add((activeDetailView.CenterRegionHost, activeDetailView.CenterRegionHost));
				if (detailVm.EffectiveRightPanelExpanded && activeDetailView.RightRegionHost.ActualWidth > 10) {
					list.Add((activeDetailView.RightRegionHost, activeDetailView.RightRegionHost));
				}
			} else {
				list.Add((activeDetailView.CenterRegionHost, activeDetailView.CenterRegionHost));
			}
		} else if (activeRelationsView != null) {
			list.Add((activeRelationsView.ViewportElement, null));
		} else if (activePostsView != null) {
			list.Add((activePostsView.ListBox, null));
		} else if (vm.IsTabOverviewVisible) {
			list.Add((mainView.TabOverviewHost, null));
		}

		if (vm.EffectiveDockPanelShow && !vm.EffectiveIsDockPanelCollapsed) {
			MainDockView? dockView = LeftHandNavigationHelper.FindFirstVisibleDescendant<MainDockView>(mainView);
			if (dockView != null) {
				Border? dockBorder = dockView.Content as Border;
				list.Add((dockView, dockBorder));
			}
		}

		return list;
	}

	private void FocusRegion(FrameworkElement target, Border? highlightBorder) {
		ApplyRegionHighlight(highlightBorder);

		if (target is PostCardListBox postListBox) {
			postListBox.EnsureKeyboardCursor(bringIntoView: true, focusContainer: true);
			return;
		}

		if (LeftHandNavigationHelper.FindFirstVisibleDescendant<TagsListView>(target) is { } tagsListView) {
			tagsListView.FocusKeyboardCursor(resetIfNone: true);
			return;
		}

		if (LeftHandNavigationHelper.FindFirstVisibleDescendant<PostDetailDockView>(target) is { } rightDockView) {
			rightDockView.FocusKeyboardCursor(target);
			return;
		}

		if (LeftHandNavigationHelper.FindFirstVisibleDescendant<ListBox>(target) is { } listBox && listBox.Items.Count > 0) {
			InputMethod.SetIsInputMethodEnabled(listBox, false);
			if (listBox.SelectedIndex < 0) {
				listBox.SelectedIndex = 0;
			}
			if (listBox.ItemContainerGenerator.ContainerFromIndex(listBox.SelectedIndex) is FrameworkElement itemContainer) {
				if (itemContainer is not TextBoxBase) {
					InputMethod.SetIsInputMethodEnabled(itemContainer, false);
				}
				itemContainer.Focus();
				Keyboard.Focus(itemContainer);
				return;
			}
			listBox.Focus();
			Keyboard.Focus(listBox);
			return;
		}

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

	private void FocusMainContent(E621MainViewModel vm) {
		ClearRegionHighlight();
		PostsView? activePostsView = GetActiveTabContent<PostsView>(vm);
		RelationsGraphView? activeRelationsView = GetActiveTabContent<RelationsGraphView>(vm);
		PostDetailView? activeDetailView = ResolveActiveDetailView(activePostsView, activeRelationsView);
		if (activeDetailView != null) {
			InputMethod.SetIsInputMethodEnabled(activeDetailView.CenterRegionHost, false);
			activeDetailView.CenterRegionHost.Focusable = true;
			if (FocusManager.GetFocusScope(activeDetailView.CenterRegionHost) is { } centerScope) {
				FocusManager.SetFocusedElement(centerScope, activeDetailView.CenterRegionHost);
			}
			activeDetailView.CenterRegionHost.Focus();
			Keyboard.Focus(activeDetailView.CenterRegionHost);
			return;
		}
		if (activeRelationsView != null) {
			activeRelationsView.FocusCanvas();
			return;
		}
		if (activePostsView != null) {
			activePostsView.ListBox.EnsureKeyboardCursor(bringIntoView: false, focusContainer: true);
			return;
		}

		InputMethod.SetIsInputMethodEnabled(mainView, false);
		mainView.Focusable = true;
		mainView.Focus();
		Keyboard.Focus(mainView);
	}

	internal void EnsureMainContentFocusWhenStranded(E621MainViewModel vm) {
		if (activeRegionHighlight != null && !ShortcutInputGuard.IsLiveInputElement(activeRegionHighlight)) {
			ClearRegionHighlight();
		}
		if (LeftHandNavigationHelper.FindOpenContextMenu() != null) {
			return;
		}
		DependencyObject? focused = Keyboard.FocusedElement as DependencyObject;
		if (!ShortcutInputGuard.IsLiveInputElement(focused)
			|| ReferenceEquals(focused, hookedWindow)
			|| ReferenceEquals(focused, mainView)) {
			FocusMainContent(vm);
		}
	}

	private static PostDetailView? ResolveActiveDetailView(PostsView? activePostsView, RelationsGraphView? activeRelationsView) {
		if (activePostsView?.ViewModel.CurrentHasPost == true) {
			return LeftHandNavigationHelper.FindFirstVisibleDescendant<PostDetailView>(activePostsView);
		}
		if (activeRelationsView?.ViewModel.HasOpenDetail == true) {
			return LeftHandNavigationHelper.FindFirstVisibleDescendant<PostDetailView>(activeRelationsView);
		}
		return null;
	}

	private void FocusDockPanelSoon() {
		mainView.Dispatcher.BeginInvoke(() => {
			if (LeftHandNavigationHelper.FindFirstVisibleDescendant<MainDockView>(mainView) is { } dockView) {
				FocusRegion(dockView, dockView.Content as Border);
			}
		}, DispatcherPriority.Loaded);
	}

	private void ApplyRegionHighlight(Border? border) {
		ClearRegionHighlight();
		if (border == null) {
			return;
		}

		activeRegionHighlight = border;
		savedRegionBorderBrush = border.BorderBrush;
		savedRegionBorderThickness = border.BorderThickness;
		border.SetResourceReference(Border.BorderBrushProperty, "PrimaryBrush");
		border.BorderThickness = new Thickness(1.5);
	}

	private void ClearRegionHighlight() {
		if (activeRegionHighlight != null) {
			if (LeftHandNavigationHelper.FindFirstVisibleDescendant<TagsListView>(activeRegionHighlight) is { } prevTagsView) {
				prevTagsView.ClearKeyboardCursor();
			}
			if (LeftHandNavigationHelper.FindFirstVisibleDescendant<PostDetailDockView>(activeRegionHighlight) is { } prevRightDock) {
				prevRightDock.ClearKeyboardCursor();
			}
			activeRegionHighlight.BorderBrush = savedRegionBorderBrush;
			activeRegionHighlight.BorderThickness = savedRegionBorderThickness;
			activeRegionHighlight = null;
			savedRegionBorderBrush = null;
		}
	}

	private FrameworkElement? FindFocusedSideOrDockPanel(DependencyObject? focused, PostDetailView? activeDetailView) {
		bool isLeftExpanded = activeDetailView != null
			&& activeDetailView.DataContext is PostDetailViewModel { EffectiveLeftPanelExpanded: true }
			&& activeDetailView.LeftRegionHost.ActualWidth > 10;
		bool isRightExpanded = activeDetailView != null
			&& activeDetailView.DataContext is PostDetailViewModel { EffectiveRightPanelExpanded: true }
			&& activeDetailView.RightRegionHost.ActualWidth > 10;
		E621MainViewModel? mainVm = mainView.DataContext as E621MainViewModel;
		bool isDockExpanded = mainVm is { EffectiveDockPanelShow: true, EffectiveIsDockPanelCollapsed: false };
		bool isBookmarksVisible = mainVm is { IsTabOverviewVisible: true, ShowBookmarksPanel: true };

		if (activeRegionHighlight != null && activeDetailView != null) {
			if ((ReferenceEquals(activeRegionHighlight, activeDetailView.LeftRegionHost) && !isLeftExpanded)
				|| (ReferenceEquals(activeRegionHighlight, activeDetailView.RightRegionHost) && !isRightExpanded)) {
				ClearRegionHighlight();
			}
		}

		if (focused != null) {
			if (activeDetailView != null) {
				if (isLeftExpanded && IsDescendantOrSelf(focused, activeDetailView.LeftRegionHost)) {
					return activeDetailView.LeftRegionHost;
				}
				if (isRightExpanded && IsDescendantOrSelf(focused, activeDetailView.RightRegionHost)) {
					return activeDetailView.RightRegionHost;
				}
			}
			if (isDockExpanded && LeftHandNavigationHelper.FindAncestor<MainDockView>(focused) is { } dockView) {
				return dockView;
			}
			if (isBookmarksVisible && LeftHandNavigationHelper.FindAncestor<BookmarkPaneView>(focused) is { } bookmarkPane) {
				return bookmarkPane;
			}
		}

		// Keep visual focus ring (activeRegionHighlight) and WASD routing strictly unified:
		// whenever a side panel visibly owns the active region highlight border and focus is not inside an active
		// text input elsewhere, self-heal keyboard focus back into that side panel and route WASD to it.
		if (activeDetailView != null && activeRegionHighlight is { IsVisible: true } highlight
			&& !ShortcutInputGuard.IsTextInputElement(focused)) {
			if (isRightExpanded && ReferenceEquals(highlight, activeDetailView.RightRegionHost)) {
				EnsureKeyboardFocusInsideHighlight(highlight);
				return highlight;
			}
			if (isLeftExpanded && ReferenceEquals(highlight, activeDetailView.LeftRegionHost)) {
				EnsureKeyboardFocusInsideHighlight(highlight);
				return highlight;
			}
		}
		if (isDockExpanded && activeRegionHighlight is { IsVisible: true } dockHighlight
			&& !ShortcutInputGuard.IsTextInputElement(focused)
			&& LeftHandNavigationHelper.FindAncestor<MainDockView>(dockHighlight) is { } highlightedDockView) {
			return highlightedDockView;
		}
		return null;
	}

	private static void EnsureKeyboardFocusInsideHighlight(Border highlight) {
		DependencyObject? focused = Keyboard.FocusedElement as DependencyObject;
		if (IsDescendantOrSelf(focused, highlight) && ShortcutInputGuard.IsLiveInputElement(focused)) {
			if (!ShortcutInputGuard.IsTextInputElement(focused) && focused is UIElement nonTextUi) {
				InputMethod.SetIsInputMethodEnabled(nonTextUi, false);
			}
			return;
		}

		if (LeftHandNavigationHelper.FindFirstVisibleDescendant<TagsListView>(highlight) is { } tagsListView) {
			tagsListView.FocusKeyboardCursor(resetIfNone: false);
			return;
		}

		if (LeftHandNavigationHelper.FindFirstVisibleDescendant<PostDetailDockView>(highlight) is { } rightDockView) {
			rightDockView.EnsureHostKeyboardFocus(highlight);
			return;
		}

		InputMethod.SetIsInputMethodEnabled(highlight, false);
		highlight.Focusable = true;
		if (FocusManager.GetFocusScope(highlight) is { } scope) {
			FocusManager.SetFocusedElement(scope, highlight);
		}
		highlight.Focus();
		Keyboard.Focus(highlight);
	}

	private T? GetActiveTabContent<T>(E621MainViewModel vm) where T : DependencyObject {
		if (vm.IsTabOverviewVisible) {
			return null;
		}
		return LeftHandNavigationHelper.FindFirstVisibleDescendant<T>(mainView);
	}

	private static bool IsDescendantOrSelf(DependencyObject? node, DependencyObject ancestor) {
		DependencyObject? current = node;
		while (current != null) {
			if (ReferenceEquals(current, ancestor)) {
				return true;
			}
			current = ViewHelper.GetParent(current);
		}
		return false;
	}

	#endregion
}
