using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace YiffBrowser.BaseFramework.Shortcuts;

public enum NavDirection {
	Up,
	Down,
	Left,
	Right,
}

public static class LeftHandNavigationHelper {
	public const double DirectionalScrollStep = 140.0;
	public const double StandaloneScrollStep = 240.0;
	public const double SmoothScrollDecayRate = 20.0;
	private const double SmoothScrollSnapEpsilon = 0.5;
	private const double ExternalScrollCancelThreshold = 1.5;

	private static readonly Type HcScrollViewerType = typeof(HandyControl.Controls.ScrollViewer);
	private static readonly FieldInfo? HcCurrentVerticalOffsetDpField = HcScrollViewerType.GetField(
		"CurrentVerticalOffsetProperty",
		BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.FlattenHierarchy);
	private static readonly FieldInfo? HcCurrentHorizontalOffsetDpField = HcScrollViewerType.GetField(
		"CurrentHorizontalOffsetProperty",
		BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.FlattenHierarchy);
	private static readonly FieldInfo? HcTotalVerticalOffsetField = HcScrollViewerType.GetField(
		"_totalVerticalOffset",
		BindingFlags.Instance | BindingFlags.NonPublic);
	private static readonly FieldInfo? HcTotalHorizontalOffsetField = HcScrollViewerType.GetField(
		"_totalHorizontalOffset",
		BindingFlags.Instance | BindingFlags.NonPublic);
	private static readonly FieldInfo? HcIsRunningField = HcScrollViewerType.GetField(
		"_isRunning",
		BindingFlags.Instance | BindingFlags.NonPublic);

	private static readonly Dictionary<ScrollViewer, SmoothScrollSession> ActiveSmoothSessions = [];
	private static bool renderingHookAttached;

	private sealed class SmoothScrollSession(ScrollViewer scrollViewer) {
		public ScrollViewer ScrollViewer { get; } = scrollViewer;
		public double? TargetVertical { get; set; }
		public double PreviousVertical { get; set; }
		public double LastAppliedVertical { get; set; }
		public double? TargetHorizontal { get; set; }
		public double PreviousHorizontal { get; set; }
		public double LastAppliedHorizontal { get; set; }
		public long LastTimestamp { get; set; } = Stopwatch.GetTimestamp();
		public bool IsApplying { get; set; }
	}

	private static bool contextMenuHooksRegistered;

	/// <summary>
	/// Registers a WPF class handler on <see cref="ContextMenu"/> so left-hand navigation keys
	/// (WASD / E / Q and any rebound Nav shortcuts) work inside open context menus even though
	/// WPF hosts context menus inside a separate PopupRoot HwndSource.
	/// </summary>
	public static void EnsureContextMenuKeyboardHooks() {
		if (contextMenuHooksRegistered) {
			return;
		}
		contextMenuHooksRegistered = true;
		EventManager.RegisterClassHandler(
			typeof(ContextMenu),
			Keyboard.PreviewKeyDownEvent,
			new KeyEventHandler(OnContextMenuPreviewKeyDown),
			handledEventsToo: false);
		EventManager.RegisterClassHandler(
			typeof(ContextMenu),
			Mouse.PreviewMouseDownEvent,
			new MouseButtonEventHandler(OnContextMenuPreviewMouseDown),
			handledEventsToo: false);
		EventManager.RegisterClassHandler(
			typeof(ContextMenu),
			ContextMenu.ClosedEvent,
			new RoutedEventHandler(OnContextMenuClosed),
			handledEventsToo: true);
	}

	private static void OnContextMenuClosed(object sender, RoutedEventArgs e) {
		if (sender is ContextMenu menu) {
			ScheduleRestoreFocusAfterPopupClose(menu.Dispatcher, menu.PlacementTarget);
		}
	}

	private static void ScheduleRestoreFocusAfterPopupClose(Dispatcher dispatcher, DependencyObject? anchor) {
		_ = dispatcher.BeginInvoke(() => {
			if (ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
				return;
			}
			Window? targetWindow = anchor != null ? Window.GetWindow(anchor) : null;
			while (targetWindow is { Owner: { } owner } && targetWindow is not Controls.WindowBase) {
				targetWindow = owner;
			}
			targetWindow ??= Application.Current?.Windows.OfType<Controls.WindowBase>().FirstOrDefault(w => w.IsVisible && w.IsActive);
			if (targetWindow is Controls.WindowBase wb && wb.IsVisible) {
				wb.EnsureValidKeyboardFocus(reclaimFromOwnedWindow: true);
			}
		}, DispatcherPriority.Input);
	}

	private static void OnContextMenuPreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.Handled || sender is not ContextMenu { IsOpen: true } menu || ShortcutService.Instance is not { } svc) {
			return;
		}
		if (ShortcutGesture.ToShortcutMouseButton(e.ChangedButton) == ShortcutMouseButton.None) {
			return;
		}
		ModifierKeys mods = ShortcutGesture.NormalizeModifiers(Keyboard.Modifiers);
		if ((svc.MatchesMouse(ShortcutActions.NavBack, e.ChangedButton, mods)
			|| svc.MatchesMouse(ShortcutActions.NavCancel, e.ChangedButton, mods))
			&& TryHandleOpenContextMenu(menu, ShortcutActions.NavBack)) {
			e.Handled = true;
		}
	}

	private static void OnContextMenuPreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Handled || sender is not ContextMenu { IsOpen: true } menu || ShortcutService.Instance is not { } svc) {
			return;
		}

		Key key = ShortcutGesture.ResolveEventKey(e);
		if (key == Key.None) {
			return;
		}
		ModifierKeys mods = ShortcutGesture.NormalizeModifiers(Keyboard.Modifiers);
		bool isRepeat = e.IsRepeat;

		foreach (string navId in new[] {
			ShortcutActions.NavUp,
			ShortcutActions.NavDown,
			ShortcutActions.NavLeft,
			ShortcutActions.NavRight,
			ShortcutActions.NavConfirm,
			ShortcutActions.NavBack,
			ShortcutActions.NavCancel,
		}) {
			if (svc.MatchesKey(navId, key, mods, isRepeat)) {
				if (TryHandleOpenContextMenu(menu, navId)) {
					e.Handled = true;
				}
				return;
			}
		}
	}

	#region Open ContextMenu Navigation

	public static ContextMenu? FindOpenContextMenu() {
		foreach (PresentationSource source in PresentationSource.CurrentSources) {
			if (source.IsDisposed || source.RootVisual is not DependencyObject root) {
				continue;
			}
			ContextMenu? menu = FindOpenContextMenuInVisualTree(root);
			if (menu != null) {
				return menu;
			}
		}
		return null;
	}

	private static ContextMenu? FindOpenContextMenuInVisualTree(DependencyObject root) {
		if (root is ContextMenu { IsOpen: true, IsVisible: true } cm) {
			return cm;
		}
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			if (FindOpenContextMenuInVisualTree(VisualTreeHelper.GetChild(root, i)) is { } found) {
				return found;
			}
		}
		return null;
	}

	public static bool TryHandleOpenContextMenu(ContextMenu rootMenu, string navActionId) {
		ItemsControl activeContainer = FindDeepestOpenMenuContainer(rootMenu);
		List<MenuItem> items = GetEnabledMenuItems(activeContainer);

		switch (navActionId) {
			case ShortcutActions.NavUp:
			case ShortcutActions.NavDown: {
				if (items.Count == 0) {
					return true;
				}
				int current = FindFocusedOrHighlightedIndex(items);
				int delta = navActionId == ShortcutActions.NavUp ? -1 : 1;
				int next = current < 0
					? (delta > 0 ? 0 : items.Count - 1)
					: (current + delta + items.Count) % items.Count;
				FocusMenuItem(items[next]);
				return true;
			}
			case ShortcutActions.NavRight: {
				MenuItem? current = GetFocusedOrHighlightedItem(items);
				if (current != null && current.HasItems) {
					current.IsSubmenuOpen = true;
					current.Dispatcher.BeginInvoke(() => {
						List<MenuItem> children = GetEnabledMenuItems(current);
						if (children.Count > 0) {
							FocusMenuItem(children[0]);
						}
					}, DispatcherPriority.Input);
				}
				return true;
			}
			case ShortcutActions.NavLeft: {
				if (activeContainer is MenuItem openParent) {
					openParent.IsSubmenuOpen = false;
					FocusMenuItem(openParent);
				} else {
					rootMenu.IsOpen = false;
				}
				return true;
			}
			case ShortcutActions.NavBack:
			case ShortcutActions.NavCancel: {
				if (activeContainer is MenuItem openParent) {
					openParent.IsSubmenuOpen = false;
					FocusMenuItem(openParent);
				} else {
					rootMenu.IsOpen = false;
				}
				return true;
			}
			case ShortcutActions.NavConfirm: {
				MenuItem? current = GetFocusedOrHighlightedItem(items);
				if (current == null) {
					if (items.Count > 0) {
						FocusMenuItem(items[0]);
					}
					return true;
				}
				if (current.HasItems) {
					current.IsSubmenuOpen = true;
					current.Dispatcher.BeginInvoke(() => {
						List<MenuItem> children = GetEnabledMenuItems(current);
						if (children.Count > 0) {
							FocusMenuItem(children[0]);
						}
					}, DispatcherPriority.Input);
					return true;
				}
				InvokeMenuItem(current, rootMenu);
				return true;
			}
			default:
				return false;
		}
	}

	public static bool TryOpenContextMenu(FrameworkElement? target, PlacementMode placement = PlacementMode.Bottom) {
		if (target == null) {
			return false;
		}

		FrameworkElement? host = target;
		ContextMenu? menu = null;
		while (host != null) {
			if (host.ContextMenu != null) {
				menu = host.ContextMenu;
				break;
			}
			host = VisualTreeHelper.GetParent(host) as FrameworkElement ?? LogicalTreeHelper.GetParent(host) as FrameworkElement;
		}

		if (menu == null || host == null) {
			return false;
		}

		menu.PlacementTarget = host;
		menu.Placement = placement;
		menu.IsOpen = true;
		menu.Dispatcher.BeginInvoke(() => {
			List<MenuItem> items = GetEnabledMenuItems(menu);
			if (items.Count > 0) {
				FocusMenuItem(items[0]);
			}
		}, DispatcherPriority.Input);
		return true;
	}

	private static ItemsControl FindDeepestOpenMenuContainer(ItemsControl container) {
		foreach (MenuItem item in GetEnabledMenuItems(container)) {
			if (item.IsSubmenuOpen) {
				return FindDeepestOpenMenuContainer(item);
			}
		}
		return container;
	}

	private static List<MenuItem> GetEnabledMenuItems(ItemsControl container) {
		List<MenuItem> result = [];
		for (int i = 0; i < container.Items.Count; i++) {
			MenuItem? mi = container.Items[i] as MenuItem
				?? container.ItemContainerGenerator.ContainerFromIndex(i) as MenuItem;
			if (mi != null && mi.IsVisible && mi.IsEnabled) {
				result.Add(mi);
			}
		}
		return result;
	}

	private static int FindFocusedOrHighlightedIndex(List<MenuItem> items) {
		for (int i = 0; i < items.Count; i++) {
			if (items[i].IsKeyboardFocused || items[i].IsHighlighted) {
				return i;
			}
		}
		return -1;
	}

	private static MenuItem? GetFocusedOrHighlightedItem(List<MenuItem> items) {
		int idx = FindFocusedOrHighlightedIndex(items);
		return idx >= 0 ? items[idx] : null;
	}

	private static void FocusMenuItem(MenuItem item) {
		item.Focus();
		Keyboard.Focus(item);
	}

	private static void InvokeMenuItem(MenuItem item, ContextMenu rootMenu) {
		if (UIElementAutomationPeer.CreatePeerForElement(item) is IInvokeProvider invoker) {
			invoker.Invoke();
			if (rootMenu.IsOpen && !item.StaysOpenOnClick) {
				rootMenu.IsOpen = false;
			}
			return;
		}

		if (item.IsCheckable) {
			item.IsChecked = !item.IsChecked;
		}
		if (item.Command?.CanExecute(item.CommandParameter) == true) {
			item.Command.Execute(item.CommandParameter);
		}
		item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
		if (!item.StaysOpenOnClick) {
			rootMenu.IsOpen = false;
		}
	}

	#endregion

	#region 2D Spatial Navigation (Masonry / Wrap Grids)

	/// <summary>
	/// Finds the best spatial neighbor for 2D masonry/wrap grid layouts based on rendered bounds.
	/// </summary>
	public static int FindSpatialNeighbor(IReadOnlyList<Rect> bounds, int currentIndex, NavDirection direction) {
		if (bounds.Count == 0) {
			return -1;
		}
		if (currentIndex < 0 || currentIndex >= bounds.Count) {
			return 0;
		}

		Rect current = bounds[currentIndex];
		double cx = current.Left + (current.Width / 2.0);
		double cy = current.Top + (current.Height / 2.0);

		int bestIndex = -1;
		double bestScore = double.MaxValue;

		for (int i = 0; i < bounds.Count; i++) {
			if (i == currentIndex) {
				continue;
			}

			Rect candidate = bounds[i];
			double tx = candidate.Left + (candidate.Width / 2.0);
			double ty = candidate.Top + (candidate.Height / 2.0);

			double primaryDelta;
			double secondaryDelta;
			bool overlapsPerpendicular;

			switch (direction) {
				case NavDirection.Up:
					if (ty >= cy - 4.0) continue;
					primaryDelta = cy - ty;
					secondaryDelta = Math.Abs(tx - cx);
					overlapsPerpendicular = candidate.Right > current.Left + 4.0 && candidate.Left < current.Right - 4.0;
					break;
				case NavDirection.Down:
					if (ty <= cy + 4.0) continue;
					primaryDelta = ty - cy;
					secondaryDelta = Math.Abs(tx - cx);
					overlapsPerpendicular = candidate.Right > current.Left + 4.0 && candidate.Left < current.Right - 4.0;
					break;
				case NavDirection.Left:
					if (tx >= cx - 4.0) continue;
					primaryDelta = cx - tx;
					secondaryDelta = Math.Abs(ty - cy);
					overlapsPerpendicular = candidate.Bottom > current.Top + 4.0 && candidate.Top < current.Bottom - 4.0;
					break;
				case NavDirection.Right:
					if (tx <= cx + 4.0) continue;
					primaryDelta = tx - cx;
					secondaryDelta = Math.Abs(ty - cy);
					overlapsPerpendicular = candidate.Bottom > current.Top + 4.0 && candidate.Top < current.Bottom - 4.0;
					break;
				default:
					continue;
			}

			// Strongly favor candidates in the same column (for Up/Down) or same row (for Left/Right).
			double penaltyWeight = overlapsPerpendicular ? 0.65 : 3.2;
			double score = primaryDelta + (secondaryDelta * penaltyWeight);
			if (!overlapsPerpendicular) {
				score += 400.0;
			}

			if (score < bestScore) {
				bestScore = score;
				bestIndex = i;
			}
		}

		// For Left/Right, if no candidate exists on the same horizontal band, fall back to linear reading order.
		if (bestIndex < 0 && direction is NavDirection.Left or NavDirection.Right) {
			int linear = direction == NavDirection.Left ? currentIndex - 1 : currentIndex + 1;
			if (linear >= 0 && linear < bounds.Count) {
				return linear;
			}
		}

		return bestIndex >= 0 ? bestIndex : currentIndex;
	}

	#endregion

	#region ScrollViewer & Generic ListBox Navigation

	public static ScrollViewer? FindActiveScrollViewer(DependencyObject? start, DependencyObject? fallbackRoot = null) {
		DependencyObject? current = start;
		while (current != null) {
			if (current is ScrollViewer sv && sv.IsVisible && IsScrollable(sv)) {
				return sv;
			}
			current = GetParent(current);
		}

		if (fallbackRoot != null) {
			return FindFirstVisibleScrollable(fallbackRoot);
		}
		return null;
	}

	public static bool IsScrollable(ScrollViewer sv) =>
		sv.ScrollableHeight > 0.5 || sv.ScrollableWidth > 0.5;

	private static ScrollViewer? FindFirstVisibleScrollable(DependencyObject root) {
		if (root is UIElement ui && !ui.IsVisible) {
			return null;
		}
		if (root is ScrollViewer sv && IsScrollable(sv)) {
			return sv;
		}
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			if (FindFirstVisibleScrollable(VisualTreeHelper.GetChild(root, i)) is { } found) {
				return found;
			}
		}
		return null;
	}

	public static bool ScrollBy(ScrollViewer? sv, double deltaX, double deltaY, bool smooth = true) {
		if (sv == null) {
			return false;
		}

		bool moved = false;
		if (Math.Abs(deltaY) > 0.1 && sv.ScrollableHeight > 0.5) {
			double baseY = smooth ? GetEffectiveVerticalOffset(sv) : sv.VerticalOffset;
			double target = Math.Clamp(baseY + deltaY, 0.0, sv.ScrollableHeight);
			if (smooth) {
				SmoothScrollToVerticalOffset(sv, target);
			} else {
				SetVerticalOffset(sv, target);
			}
			moved = true;
		}
		if (Math.Abs(deltaX) > 0.1 && sv.ScrollableWidth > 0.5) {
			double baseX = smooth ? GetEffectiveHorizontalOffset(sv) : sv.HorizontalOffset;
			double target = Math.Clamp(baseX + deltaX, 0.0, sv.ScrollableWidth);
			if (smooth) {
				SmoothScrollToHorizontalOffset(sv, target);
			} else {
				SetHorizontalOffset(sv, target);
			}
			moved = true;
		}
		return moved;
	}

	public static bool ScrollToTop(ScrollViewer? sv, bool smooth = false) {
		if (sv == null) {
			return false;
		}
		bool hadOffset = GetEffectiveVerticalOffset(sv) > 0.1 || GetEffectiveHorizontalOffset(sv) > 0.1;
		if (smooth && CanAnimateScrollViewer(sv)) {
			if (sv.ScrollableHeight > 0.5) {
				SmoothScrollToVerticalOffset(sv, 0.0);
			}
			if (sv.ScrollableWidth > 0.5) {
				SmoothScrollToHorizontalOffset(sv, 0.0);
			}
			return hadOffset || sv.ScrollableHeight > 0.5;
		}
		SetVerticalOffset(sv, 0);
		SetHorizontalOffset(sv, 0);
		sv.ScrollToHome();
		return hadOffset || sv.ScrollableHeight > 0.5;
	}

	public static bool ScrollToBottom(ScrollViewer? sv, bool smooth = false) {
		if (sv == null || sv.ScrollableHeight <= 0.5) {
			return false;
		}
		if (smooth && CanAnimateScrollViewer(sv)) {
			SmoothScrollToVerticalOffset(sv, sv.ScrollableHeight);
		} else {
			SetVerticalOffset(sv, sv.ScrollableHeight);
		}
		return true;
	}

	public static void SetVerticalOffset(ScrollViewer sv, double offset) {
		double clamped = Math.Max(0, offset);
		CancelSmoothVerticalScroll(sv);
		StopHandyControlVerticalAnimation(sv, clamped);
		sv.ScrollToVerticalOffset(clamped);
	}

	public static void SetHorizontalOffset(ScrollViewer sv, double offset) {
		double clamped = Math.Max(0, offset);
		CancelSmoothHorizontalScroll(sv);
		StopHandyControlHorizontalAnimation(sv, clamped);
		sv.ScrollToHorizontalOffset(clamped);
	}

	public static double GetEffectiveVerticalOffset(ScrollViewer sv) =>
		TryGetSmoothVerticalTarget(sv, out double target) ? target : sv.VerticalOffset;

	public static double GetEffectiveHorizontalOffset(ScrollViewer sv) =>
		TryGetSmoothHorizontalTarget(sv, out double target) ? target : sv.HorizontalOffset;

	public static void SmoothScrollToVerticalOffset(ScrollViewer sv, double offset) {
		double clamped = Math.Clamp(offset, 0.0, sv.ScrollableHeight);
		StopHandyControlVerticalAnimation(sv, sv.VerticalOffset);

		if (!CanAnimateScrollViewer(sv) || Math.Abs(clamped - sv.VerticalOffset) <= SmoothScrollSnapEpsilon) {
			CancelSmoothVerticalScroll(sv);
			StopHandyControlVerticalAnimation(sv, clamped);
			sv.ScrollToVerticalOffset(clamped);
			return;
		}

		if (!ActiveSmoothSessions.TryGetValue(sv, out SmoothScrollSession? session)) {
			session = new SmoothScrollSession(sv);
			ActiveSmoothSessions[sv] = session;
			AttachSmoothScrollGuards(sv);
		}
		if (session.TargetVertical == null) {
			session.PreviousVertical = sv.VerticalOffset;
			session.LastAppliedVertical = sv.VerticalOffset;
			if (session.TargetHorizontal == null) {
				session.LastTimestamp = Stopwatch.GetTimestamp();
			}
		}
		session.TargetVertical = clamped;
		EnsureRenderingSubscription();
	}

	public static void SmoothScrollToHorizontalOffset(ScrollViewer sv, double offset) {
		double clamped = Math.Clamp(offset, 0.0, sv.ScrollableWidth);
		StopHandyControlHorizontalAnimation(sv, sv.HorizontalOffset);

		if (!CanAnimateScrollViewer(sv) || Math.Abs(clamped - sv.HorizontalOffset) <= SmoothScrollSnapEpsilon) {
			CancelSmoothHorizontalScroll(sv);
			StopHandyControlHorizontalAnimation(sv, clamped);
			sv.ScrollToHorizontalOffset(clamped);
			return;
		}

		if (!ActiveSmoothSessions.TryGetValue(sv, out SmoothScrollSession? session)) {
			session = new SmoothScrollSession(sv);
			ActiveSmoothSessions[sv] = session;
			AttachSmoothScrollGuards(sv);
		}
		if (session.TargetHorizontal == null) {
			session.PreviousHorizontal = sv.HorizontalOffset;
			session.LastAppliedHorizontal = sv.HorizontalOffset;
			if (session.TargetVertical == null) {
				session.LastTimestamp = Stopwatch.GetTimestamp();
			}
		}
		session.TargetHorizontal = clamped;
		EnsureRenderingSubscription();
	}

	public static void CancelSmoothScroll(ScrollViewer? sv) {
		if (sv == null) {
			return;
		}
		if (ActiveSmoothSessions.Remove(sv)) {
			DetachSmoothScrollGuards(sv);
			UpdateRenderingSubscription();
		}
	}

	public static void CancelSmoothVerticalScroll(ScrollViewer? sv) {
		if (sv == null || !ActiveSmoothSessions.TryGetValue(sv, out SmoothScrollSession? session)) {
			return;
		}
		session.TargetVertical = null;
		if (session.TargetHorizontal == null) {
			CancelSmoothScroll(sv);
		}
	}

	public static void CancelSmoothHorizontalScroll(ScrollViewer? sv) {
		if (sv == null || !ActiveSmoothSessions.TryGetValue(sv, out SmoothScrollSession? session)) {
			return;
		}
		session.TargetHorizontal = null;
		if (session.TargetVertical == null) {
			CancelSmoothScroll(sv);
		}
	}

	public static bool TryGetSmoothVerticalTarget(ScrollViewer? sv, out double targetOffset) {
		if (sv != null && ActiveSmoothSessions.TryGetValue(sv, out SmoothScrollSession? session) && session.TargetVertical is double v) {
			targetOffset = v;
			return true;
		}
		targetOffset = 0.0;
		return false;
	}

	public static bool TryGetSmoothHorizontalTarget(ScrollViewer? sv, out double targetOffset) {
		if (sv != null && ActiveSmoothSessions.TryGetValue(sv, out SmoothScrollSession? session) && session.TargetHorizontal is double h) {
			targetOffset = h;
			return true;
		}
		targetOffset = 0.0;
		return false;
	}

	internal static bool IsSmoothRenderingHookAttached => renderingHookAttached;

	internal static bool AllowHeadlessSmoothScrollForTesting { get; set; }

	public static bool CanAnimateElement(UIElement element) =>
		element.IsVisible || (AllowHeadlessSmoothScrollForTesting && element.Visibility == Visibility.Visible);

	internal static void StepSmoothScrollForTesting(double dtSeconds) => AdvanceAllSmoothSessions(dtSeconds, useFixedDt: true);

	private static bool CanAnimateScrollViewer(ScrollViewer sv) => CanAnimateElement(sv);

	private static void StopHandyControlVerticalAnimation(ScrollViewer sv, double syncOffset) {
		if (sv is not HandyControl.Controls.ScrollViewer hcSv) {
			return;
		}
		if (HcCurrentVerticalOffsetDpField?.GetValue(null) is DependencyProperty vDp) {
			hcSv.BeginAnimation(vDp, null);
			hcSv.SetCurrentValue(vDp, syncOffset);
		}
		HcTotalVerticalOffsetField?.SetValue(hcSv, syncOffset);
		HcIsRunningField?.SetValue(hcSv, false);
	}

	private static void StopHandyControlHorizontalAnimation(ScrollViewer sv, double syncOffset) {
		if (sv is not HandyControl.Controls.ScrollViewer hcSv) {
			return;
		}
		if (HcCurrentHorizontalOffsetDpField?.GetValue(null) is DependencyProperty hDp) {
			hcSv.BeginAnimation(hDp, null);
			hcSv.SetCurrentValue(hDp, syncOffset);
		}
		HcTotalHorizontalOffsetField?.SetValue(hcSv, syncOffset);
		HcIsRunningField?.SetValue(hcSv, false);
	}

	private static void AttachSmoothScrollGuards(ScrollViewer sv) {
		sv.PreviewMouseWheel += OnSmoothScrollViewerUserInput;
		sv.PreviewTouchDown += OnSmoothScrollViewerTouchInput;
		sv.PreviewStylusDown += OnSmoothScrollViewerUserInput;
		sv.Unloaded += OnSmoothScrollViewerUnloaded;
	}

	private static void DetachSmoothScrollGuards(ScrollViewer sv) {
		sv.PreviewMouseWheel -= OnSmoothScrollViewerUserInput;
		sv.PreviewTouchDown -= OnSmoothScrollViewerTouchInput;
		sv.PreviewStylusDown -= OnSmoothScrollViewerUserInput;
		sv.Unloaded -= OnSmoothScrollViewerUnloaded;
	}

	private static void OnSmoothScrollViewerUserInput(object sender, RoutedEventArgs e) =>
		CancelOnUserInput(sender as ScrollViewer);

	private static void OnSmoothScrollViewerTouchInput(object? sender, TouchEventArgs e) =>
		CancelOnUserInput(sender as ScrollViewer);

	private static void CancelOnUserInput(ScrollViewer? sv) {
		if (sv != null) {
			StopHandyControlVerticalAnimation(sv, sv.VerticalOffset);
			StopHandyControlHorizontalAnimation(sv, sv.HorizontalOffset);
			CancelSmoothScroll(sv);
		}
	}

	private static void OnSmoothScrollViewerUnloaded(object sender, RoutedEventArgs e) {
		if (sender is ScrollViewer sv) {
			CancelSmoothScroll(sv);
		}
	}

	private static void EnsureRenderingSubscription() {
		if (!renderingHookAttached && ActiveSmoothSessions.Count > 0) {
			CompositionTarget.Rendering += OnCompositionTargetRendering;
			renderingHookAttached = true;
		}
	}

	private static void UpdateRenderingSubscription() {
		if (renderingHookAttached && ActiveSmoothSessions.Count == 0) {
			CompositionTarget.Rendering -= OnCompositionTargetRendering;
			renderingHookAttached = false;
		}
	}

	private static void OnCompositionTargetRendering(object? sender, EventArgs e) =>
		AdvanceAllSmoothSessions(dtOverrideSeconds: 0.0, useFixedDt: false);

	private static void AdvanceAllSmoothSessions(double dtOverrideSeconds, bool useFixedDt) {
		if (ActiveSmoothSessions.Count == 0) {
			UpdateRenderingSubscription();
			return;
		}

		long now = Stopwatch.GetTimestamp();
		List<ScrollViewer> completedOrCanceled = [];

		foreach ((ScrollViewer sv, SmoothScrollSession session) in ActiveSmoothSessions) {
			if (!CanAnimateScrollViewer(sv)) {
				completedOrCanceled.Add(sv);
				continue;
			}

			double dt = useFixedDt
				? Math.Clamp(dtOverrideSeconds, 0.001, 0.05)
				: Math.Clamp((now - session.LastTimestamp) / (double)Stopwatch.Frequency, 0.001, 0.05);
			session.LastTimestamp = now;
			double factor = 1.0 - Math.Exp(-SmoothScrollDecayRate * dt);

			if (session.TargetVertical is double rawTargetV) {
				double layoutV = sv.VerticalOffset;
				bool matchesV = Math.Abs(layoutV - session.LastAppliedVertical) <= ExternalScrollCancelThreshold
					|| Math.Abs(layoutV - session.PreviousVertical) <= ExternalScrollCancelThreshold;
				if (!session.IsApplying && !matchesV) {
					session.TargetVertical = null;
				} else {
					double currentV = Math.Abs(layoutV - session.LastAppliedVertical) <= ExternalScrollCancelThreshold
						? layoutV
						: session.LastAppliedVertical;
					double clampedV = Math.Clamp(rawTargetV, 0.0, sv.ScrollableHeight);
					session.TargetVertical = clampedV;
					double remainingV = clampedV - currentV;

					if (Math.Abs(remainingV) <= SmoothScrollSnapEpsilon) {
						ApplySmoothVertical(session, currentV, clampedV, syncHandyControl: true);
						session.TargetVertical = null;
					} else {
						double nextV = currentV + (remainingV * factor);
						if (Math.Abs(clampedV - nextV) <= SmoothScrollSnapEpsilon) {
							ApplySmoothVertical(session, currentV, clampedV, syncHandyControl: true);
							session.TargetVertical = null;
						} else {
							ApplySmoothVertical(session, currentV, nextV, syncHandyControl: false);
						}
					}
				}
			}

			if (session.TargetHorizontal is double rawTargetH) {
				double layoutH = sv.HorizontalOffset;
				bool matchesH = Math.Abs(layoutH - session.LastAppliedHorizontal) <= ExternalScrollCancelThreshold
					|| Math.Abs(layoutH - session.PreviousHorizontal) <= ExternalScrollCancelThreshold;
				if (!session.IsApplying && !matchesH) {
					session.TargetHorizontal = null;
				} else {
					double currentH = Math.Abs(layoutH - session.LastAppliedHorizontal) <= ExternalScrollCancelThreshold
						? layoutH
						: session.LastAppliedHorizontal;
					double clampedH = Math.Clamp(rawTargetH, 0.0, sv.ScrollableWidth);
					session.TargetHorizontal = clampedH;
					double remainingH = clampedH - currentH;

					if (Math.Abs(remainingH) <= SmoothScrollSnapEpsilon) {
						ApplySmoothHorizontal(session, currentH, clampedH, syncHandyControl: true);
						session.TargetHorizontal = null;
					} else {
						double nextH = currentH + (remainingH * factor);
						if (Math.Abs(clampedH - nextH) <= SmoothScrollSnapEpsilon) {
							ApplySmoothHorizontal(session, currentH, clampedH, syncHandyControl: true);
							session.TargetHorizontal = null;
						} else {
							ApplySmoothHorizontal(session, currentH, nextH, syncHandyControl: false);
						}
					}
				}
			}

			if (useFixedDt) {
				sv.UpdateLayout();
			}

			if (session.TargetVertical == null && session.TargetHorizontal == null) {
				completedOrCanceled.Add(sv);
			}
		}

		foreach (ScrollViewer sv in completedOrCanceled) {
			if (ActiveSmoothSessions.Remove(sv)) {
				DetachSmoothScrollGuards(sv);
			}
		}

		UpdateRenderingSubscription();
	}

	private static void ApplySmoothVertical(SmoothScrollSession session, double previousOffset, double targetOffset, bool syncHandyControl) {
		session.IsApplying = true;
		try {
			double clamped = Math.Clamp(targetOffset, 0.0, session.ScrollViewer.ScrollableHeight);
			if (syncHandyControl) {
				StopHandyControlVerticalAnimation(session.ScrollViewer, clamped);
			}
			session.PreviousVertical = previousOffset;
			session.LastAppliedVertical = clamped;
			session.ScrollViewer.ScrollToVerticalOffset(clamped);
		} finally {
			session.IsApplying = false;
		}
	}

	private static void ApplySmoothHorizontal(SmoothScrollSession session, double previousOffset, double targetOffset, bool syncHandyControl) {
		session.IsApplying = true;
		try {
			double clamped = Math.Clamp(targetOffset, 0.0, session.ScrollViewer.ScrollableWidth);
			if (syncHandyControl) {
				StopHandyControlHorizontalAnimation(session.ScrollViewer, clamped);
			}
			session.PreviousHorizontal = previousOffset;
			session.LastAppliedHorizontal = clamped;
			session.ScrollViewer.ScrollToHorizontalOffset(clamped);
		} finally {
			session.IsApplying = false;
		}
	}

	public static void BringElementIntoView(FrameworkElement element, ScrollViewer? sv, double padding = 36.0, bool smooth = false) {
		if (sv == null || !element.IsVisible) {
			element.BringIntoView();
			return;
		}

		try {
			GeneralTransform transform = element.TransformToAncestor(sv);
			Rect rect = transform.TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

			double contentTop = sv.VerticalOffset + rect.Top;
			double contentBottom = sv.VerticalOffset + rect.Bottom;
			double baseOffset = smooth && TryGetSmoothVerticalTarget(sv, out double pendingTarget)
				? pendingTarget
				: sv.VerticalOffset;
			double effectivePadding = sv.ViewportHeight > rect.Height
				? Math.Max(0.0, Math.Min(padding, (sv.ViewportHeight - rect.Height) * 0.5))
				: 0.0;

			if (contentTop < baseOffset + effectivePadding) {
				double targetY = Math.Clamp(contentTop - effectivePadding, 0.0, sv.ScrollableHeight);
				if (smooth) {
					SmoothScrollToVerticalOffset(sv, targetY);
				} else {
					SetVerticalOffset(sv, targetY);
				}
			} else if (contentBottom > baseOffset + sv.ViewportHeight - effectivePadding) {
				double targetY = Math.Clamp(contentBottom - sv.ViewportHeight + effectivePadding, 0.0, sv.ScrollableHeight);
				if (smooth) {
					SmoothScrollToVerticalOffset(sv, targetY);
				} else {
					SetVerticalOffset(sv, targetY);
				}
			}
		} catch (InvalidOperationException) {
			element.BringIntoView();
		}
	}

	public static bool TryNavigateListBox(ListBox listBox, NavDirection direction) {
		if (listBox.Items.Count == 0) {
			return false;
		}

		int delta = direction switch {
			NavDirection.Up or NavDirection.Left => -1,
			NavDirection.Down or NavDirection.Right => 1,
			_ => 0,
		};
		if (delta == 0) {
			return false;
		}

		int current = listBox.SelectedIndex;
		int next = current < 0
			? (delta > 0 ? 0 : listBox.Items.Count - 1)
			: Math.Clamp(current + delta, 0, listBox.Items.Count - 1);

		listBox.SelectedIndex = next;
		object? selectedItem = listBox.SelectedItem;
		if (selectedItem != null) {
			listBox.ScrollIntoView(selectedItem);
			if (listBox.ItemContainerGenerator.ContainerFromItem(selectedItem) is FrameworkElement container) {
				container.Focus();
			}
		}
		return true;
	}

	public static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject {
		DependencyObject? current = start;
		while (current != null) {
			if (current is T match) {
				return match;
			}
			current = GetParent(current);
		}
		return null;
	}

	public static T? FindFirstVisibleDescendant<T>(DependencyObject? root) where T : DependencyObject {
		if (root == null) {
			return null;
		}
		if (root is UIElement ui && !ui.IsVisible) {
			return null;
		}
		if (root is T match) {
			return match;
		}
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			if (FindFirstVisibleDescendant<T>(VisualTreeHelper.GetChild(root, i)) is { } found) {
				return found;
			}
		}
		return null;
	}

	private static DependencyObject? GetParent(DependencyObject obj) {
		if (obj is Visual or System.Windows.Media.Media3D.Visual3D) {
			DependencyObject? vp = VisualTreeHelper.GetParent(obj);
			if (vp != null) {
				return vp;
			}
		}
		return LogicalTreeHelper.GetParent(obj);
	}

	#endregion
}
