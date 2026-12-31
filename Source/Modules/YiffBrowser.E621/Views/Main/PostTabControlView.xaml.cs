using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

public partial class PostTabControlView : UserControl {
	private const string DynamicGroupMenuTag = "DynamicTabGroupMenuItem";

	private E621MainViewModel? subscribedViewModel;
	private TabGroupItem? editingGroup;
	private bool isUpdatingEditorName;

	private readonly DispatcherTimer hoverOpenTimer;
	private readonly DispatcherTimer hoverCloseTimer;
	private TabGroupItem? pendingHoverGroup;
	private FrameworkElement? pendingHoverAnchor;
	private TabGroupItem? activeHoverGroup;

	public PostTabControlView() {
		InitializeComponent();

		hoverOpenTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
		hoverOpenTimer.Tick += HoverOpenTimer_Tick;

		hoverCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
		hoverCloseTimer.Tick += HoverCloseTimer_Tick;

		MainTabControl.GroupPillLeftClicked += MainTabControl_GroupPillLeftClicked;
		MainTabControl.GroupPillRightClicked += MainTabControl_GroupPillRightClicked;
		MainTabControl.GroupPillMouseEntered += MainTabControl_GroupPillMouseEntered;
		MainTabControl.GroupPillMouseLeft += MainTabControl_GroupPillMouseLeft;

		DataContextChanged += PostTabControlView_DataContextChanged;
		Unloaded += PostTabControlView_Unloaded;
	}

	private void PostTabControlView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (subscribedViewModel != null) {
			subscribedViewModel.GroupEditorRequested -= OnGroupEditorRequested;
			subscribedViewModel = null;
		}

		if (e.NewValue is E621MainViewModel vm) {
			subscribedViewModel = vm;
			subscribedViewModel.GroupEditorRequested += OnGroupEditorRequested;
		}
	}

	private void PostTabControlView_Unloaded(object sender, RoutedEventArgs e) {
		hoverOpenTimer.Stop();
		hoverCloseTimer.Stop();
		GroupHoverPreviewPopup.IsOpen = false;
		GroupEditorPopup.IsOpen = false;
	}

	internal FrameworkElement? GetTabHeaderElement(PostTabItem tab) =>
		MainTabControl.ItemContainerGenerator.ContainerFromItem(tab) as FrameworkElement;

	private FrameworkElement? FindGroupPillForGroup(TabGroupItem group) {
		if (DataContext is not E621MainViewModel vm) {
			return null;
		}

		PostTabItem? firstTab = vm.Tabs.FirstOrDefault(t => ReferenceEquals(t.Group, group));
		if (firstTab == null) {
			return null;
		}

		if (MainTabControl.ItemContainerGenerator.ContainerFromItem(firstTab) is TabItemEx container) {
			if (container.Template?.FindName("PART_GroupPill", container) is FrameworkElement pill && pill.IsVisible) {
				return pill;
			}
			return container;
		}

		return null;
	}

	private PlacementMode GetPopupPlacementForDock() => MainTabControl.TabStripPlacement switch {
		Dock.Bottom => PlacementMode.Top,
		Dock.Left => PlacementMode.Right,
		Dock.Right => PlacementMode.Left,
		_ => PlacementMode.Bottom,
	};

	private void OnGroupEditorRequested(TabGroupItem group) {
		if (DataContext is not E621MainViewModel vm || vm.IsTabOverviewVisible) {
			return;
		}

		Dispatcher.BeginInvoke(() => {
			FrameworkElement? anchor = FindGroupPillForGroup(group) ?? (FrameworkElement)MainTabControl;
			OpenGroupEditor(group, anchor);
		}, DispatcherPriority.Loaded);
	}

	private void MainTabControl_GroupPillLeftClicked(TabItemEx item, FrameworkElement pill) {
		CloseHoverPreviewImmediately();
		if (DataContext is E621MainViewModel vm && item.DataContext is PostTabItem tab && tab.Group is { } group) {
			vm.ToggleGroupCollapsed(group);
		}
	}

	private void MainTabControl_GroupPillRightClicked(TabItemEx item, FrameworkElement pill) {
		CloseHoverPreviewImmediately();
		if (item.DataContext is PostTabItem tab && tab.Group is { } group) {
			OpenGroupEditor(group, pill);
		}
	}

	private void OpenGroupEditor(TabGroupItem group, FrameworkElement anchor) {
		CloseHoverPreviewImmediately();
		editingGroup = group;

		isUpdatingEditorName = true;
		try {
			GroupEditorNameTextBox.Text = group.Name;
		} finally {
			isUpdatingEditorName = false;
		}

		GroupEditorCollapseText.Text = LocalizationService.Instance.GetString(
			group.IsCollapsed ? LocKeys.E621_TabGroups_ExpandGroup : LocKeys.E621_TabGroups_CollapseGroup);
		GroupEditorCollapseIcon.Icon = group.IsCollapsed ? IconNameEnum.ChevronDown_Regular : IconNameEnum.ChevronUp_Regular;

		GroupEditorPopup.PlacementTarget = anchor;
		GroupEditorPopup.Placement = GetPopupPlacementForDock();
		GroupEditorPopup.IsOpen = true;

		Dispatcher.BeginInvoke(() => {
			UpdateSwatchSelectionVisuals();
			GroupEditorNameTextBox.Focus();
			GroupEditorNameTextBox.SelectAll();
		}, DispatcherPriority.Input);
	}

	private void UpdateSwatchSelectionVisuals() {
		string activeHex = editingGroup?.ColorHex ?? string.Empty;
		for (int i = 0; i < GroupEditorSwatches.Items.Count; i++) {
			if (GroupEditorSwatches.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter presenter) {
				presenter.ApplyTemplate();
				if (FindVisualChild<Button>(presenter) is { } btn && btn.Tag is string hex) {
					bool isSelected = string.Equals(hex, activeHex, StringComparison.OrdinalIgnoreCase);
					if (FindVisualChild<Ellipse>(btn, "SelectionRing") is { } ring) {
						ring.Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
					}
					if (FindVisualChild<FrameworkElement>(btn, "SelectionCheck") is { } check) {
						check.Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
					}
				}
			}
		}
	}

	private void GroupEditorPopup_Closed(object? sender, EventArgs e) {
		editingGroup = null;
		_ = Dispatcher.BeginInvoke(() => {
			YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(Window.GetWindow(this));
		}, DispatcherPriority.Input);
	}

	private void GroupEditorNameTextBox_TextChanged(object sender, TextChangedEventArgs e) {
		if (isUpdatingEditorName || editingGroup == null || DataContext is not E621MainViewModel vm) {
			return;
		}

		vm.RenameGroup(editingGroup, GroupEditorNameTextBox.Text);
	}

	private void GroupEditorNameTextBox_KeyDown(object sender, KeyEventArgs e) {
		if (e.Key is Key.Enter or Key.Escape) {
			GroupEditorPopup.IsOpen = false;
			e.Handled = true;
		}
	}

	private void GroupColorSwatch_Click(object sender, RoutedEventArgs e) {
		if (editingGroup == null || DataContext is not E621MainViewModel vm) {
			return;
		}

		if (sender is Button { Tag: string hex }) {
			vm.SetGroupColor(editingGroup, hex);
			UpdateSwatchSelectionVisuals();
		}
	}

	private void GroupEditorNewTab_Click(object sender, RoutedEventArgs e) {
		TabGroupItem? group = editingGroup;
		GroupEditorPopup.IsOpen = false;
		if (group != null && DataContext is E621MainViewModel vm) {
			vm.NewTabInGroup(group);
		}
	}

	private void GroupEditorToggleCollapse_Click(object sender, RoutedEventArgs e) {
		TabGroupItem? group = editingGroup;
		GroupEditorPopup.IsOpen = false;
		if (group != null && DataContext is E621MainViewModel vm) {
			vm.ToggleGroupCollapsed(group);
		}
	}

	private void GroupEditorUngroup_Click(object sender, RoutedEventArgs e) {
		TabGroupItem? group = editingGroup;
		GroupEditorPopup.IsOpen = false;
		if (group != null && DataContext is E621MainViewModel vm) {
			vm.Ungroup(group);
		}
	}

	private void GroupEditorCloseGroup_Click(object sender, RoutedEventArgs e) {
		TabGroupItem? group = editingGroup;
		GroupEditorPopup.IsOpen = false;
		if (group != null && DataContext is E621MainViewModel vm) {
			vm.CloseGroup(group);
		}
	}

	// ---- Collapsed Group Hover Preview ----

	private void MainTabControl_GroupPillMouseEntered(TabItemEx item, FrameworkElement pill) {
		if (GroupEditorPopup.IsOpen) {
			return;
		}

		if (item.DataContext is PostTabItem tab && tab.Group is { IsCollapsed: true } group) {
			hoverCloseTimer.Stop();
			if (GroupHoverPreviewPopup.IsOpen && ReferenceEquals(activeHoverGroup, group)) {
				return;
			}

			pendingHoverGroup = group;
			pendingHoverAnchor = pill;
			hoverOpenTimer.Stop();
			hoverOpenTimer.Start();
		}
	}

	private void MainTabControl_GroupPillMouseLeft(TabItemEx item, FrameworkElement pill) {
		hoverOpenTimer.Stop();
		if (GroupHoverPreviewPopup.IsOpen) {
			hoverCloseTimer.Stop();
			hoverCloseTimer.Start();
		}
	}

	private void HoverOpenTimer_Tick(object? sender, EventArgs e) {
		hoverOpenTimer.Stop();
		if (GroupEditorPopup.IsOpen || pendingHoverGroup == null || pendingHoverAnchor == null || DataContext is not E621MainViewModel vm) {
			return;
		}

		if (!pendingHoverGroup.IsCollapsed || !pendingHoverAnchor.IsMouseOver) {
			return;
		}

		IReadOnlyList<PostTabItem> members = vm.GetTabsInGroup(pendingHoverGroup);
		if (members.Count == 0) {
			return;
		}

		activeHoverGroup = pendingHoverGroup;
		GroupHoverHeaderBorder.Background = pendingHoverGroup.AccentBrush;
		GroupHoverTitleText.Text = pendingHoverGroup.DisplayName;
		GroupHoverTitleText.Foreground = pendingHoverGroup.PillForegroundBrush;
		GroupHoverCountText.Text = pendingHoverGroup.CountLabel;
		GroupHoverCountText.Foreground = pendingHoverGroup.PillForegroundBrush;
		GroupHoverTabsList.ItemsSource = members;

		GroupHoverPreviewPopup.PlacementTarget = pendingHoverAnchor;
		GroupHoverPreviewPopup.Placement = GetPopupPlacementForDock();
		GroupHoverPreviewPopup.IsOpen = true;
	}

	private void HoverCloseTimer_Tick(object? sender, EventArgs e) {
		hoverCloseTimer.Stop();
		if (GroupHoverPreviewBorder.IsMouseOver || pendingHoverAnchor?.IsMouseOver == true) {
			return;
		}
		CloseHoverPreviewImmediately();
	}

	private void GroupHoverPreviewBorder_MouseEnter(object sender, MouseEventArgs e) {
		hoverCloseTimer.Stop();
	}

	private void GroupHoverPreviewBorder_MouseLeave(object sender, MouseEventArgs e) {
		hoverCloseTimer.Stop();
		hoverCloseTimer.Start();
	}

	private void CloseHoverPreviewImmediately() {
		hoverOpenTimer.Stop();
		hoverCloseTimer.Stop();
		activeHoverGroup = null;
		pendingHoverGroup = null;
		pendingHoverAnchor = null;
		GroupHoverPreviewPopup.IsOpen = false;
	}

	private void GroupHoverTabItem_Click(object sender, MouseButtonEventArgs e) {
		if (sender is FrameworkElement { Tag: PostTabItem tab } && DataContext is E621MainViewModel vm) {
			CloseHoverPreviewImmediately();
			vm.ActivateTabFromGroupPreview(tab);
			e.Handled = true;
		}
	}

	private void GroupHoverCloseTab_Click(object sender, RoutedEventArgs e) {
		e.Handled = true;
		if (sender is Button { Tag: PostTabItem tab } && DataContext is E621MainViewModel vm) {
			TabGroupItem? group = activeHoverGroup;
			if (vm.CloseTabCommand.CanExecute(tab)) {
				vm.CloseTabCommand.Execute(tab);
			}

			if (group != null) {
				IReadOnlyList<PostTabItem> remaining = vm.GetTabsInGroup(group);
				if (remaining.Count == 0 || !group.IsCollapsed) {
					CloseHoverPreviewImmediately();
				} else {
					GroupHoverCountText.Text = group.CountLabel;
					GroupHoverTabsList.ItemsSource = remaining;
				}
			}
		}
	}

	// ---- Dynamic Tab ContextMenu Group Entries ----

	private void TabItem_ContextMenuOpening(object sender, ContextMenuEventArgs e) {
		if (sender is not TabItemEx tabItem || tabItem.ContextMenu is not { } menu) {
			return;
		}

		if (tabItem.DataContext is not PostTabItem tab || DataContext is not E621MainViewModel vm) {
			return;
		}

		// Clean up previously injected dynamic group menu items.
		for (int i = menu.Items.Count - 1; i >= 0; i--) {
			if (menu.Items[i] is FrameworkElement fe && Equals(fe.Tag, DynamicGroupMenuTag)) {
				menu.Items.RemoveAt(i);
			}
		}

		List<PostTabItem> targets = vm.ResolveTabBarTargets(tab);
		int insertIndex = Math.Min(2, menu.Items.Count); // Right after "New Tab" and "Clone Tab"

		menu.Items.Insert(insertIndex++, new Separator { Tag = DynamicGroupMenuTag });

		LocalizationService loc = LocalizationService.Instance;
		string newGroupHeader = targets.Count > 1
			? loc.Format(LocKeys.E621_TabGroups_AddMultipleToNewGroup, targets.Count)
			: loc.GetString(LocKeys.E621_TabGroups_AddSingleToNewGroup);
		MenuItem newGroupItem = new() {
			Header = newGroupHeader,
			Tag = DynamicGroupMenuTag,
		};
		IconExtension.SetIcon(newGroupItem, IconNameEnum.AddCircle_Regular);
		newGroupItem.Click += (_, _) => vm.CreateGroupFromTabs(targets, openEditor: true);
		menu.Items.Insert(insertIndex++, newGroupItem);

		if (vm.TabGroups.Count > 0) {
			MenuItem addToGroupMenu = new() {
				Header = loc.GetString(LocKeys.E621_TabGroups_AddToGroup),
				Tag = DynamicGroupMenuTag,
			};
			IconExtension.SetIcon(addToGroupMenu, IconNameEnum.Folder_Regular);

			int candidateCount = 0;
			foreach (TabGroupItem grp in vm.TabGroups) {
				bool allAlreadyInGroup = targets.All(t => ReferenceEquals(t.Group, grp));
				if (allAlreadyInGroup) {
					continue;
				}

				candidateCount++;
				TabGroupItem capturedGroup = grp;
				MenuItem grpItem = new() {
					Header = CreateGroupMenuHeader(grp),
				};
				grpItem.Click += (_, _) => vm.AddTabsToGroup(targets, capturedGroup);
				addToGroupMenu.Items.Add(grpItem);
			}

			if (candidateCount > 0) {
				menu.Items.Insert(insertIndex++, addToGroupMenu);
			}
		}

		if (targets.Any(t => t.Group != null)) {
			MenuItem removeItem = new() {
				Header = loc.GetString(targets.Count > 1 ? LocKeys.E621_TabGroups_RemoveMultipleFromGroup : LocKeys.E621_TabGroups_RemoveSingleFromGroup),
				Tag = DynamicGroupMenuTag,
			};
			IconExtension.SetIcon(removeItem, IconNameEnum.SubtractCircle_Regular);
			removeItem.Click += (_, _) => vm.RemoveTabsFromGroup(targets);
			menu.Items.Insert(insertIndex++, removeItem);
		}

		if (vm.CanSubscribeToTab(tab)) {
			bool subscribed = vm.IsTabSubscribed(tab);
			MenuItem subTabItem = new() {
				Header = loc.GetString(subscribed ? LocKeys.E621_Tabs_UnsubscribeTab : LocKeys.E621_Tabs_SubscribeTab),
				Tag = DynamicGroupMenuTag,
			};
			IconExtension.SetIcon(subTabItem, subscribed ? IconNameEnum.Rss_Filled : IconNameEnum.Rss_Regular);
			subTabItem.Click += (_, _) => vm.ToggleTabSubscription(tab);
			menu.Items.Insert(insertIndex++, subTabItem);
		}
	}

	internal static UIElement CreateGroupMenuHeader(TabGroupItem group) {
		StackPanel panel = new() { Orientation = Orientation.Horizontal };
		panel.Children.Add(new Ellipse {
			Width = 10,
			Height = 10,
			Fill = group.AccentBrush,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0, 0, 8, 0),
		});
		panel.Children.Add(new TextBlock {
			Text = $"{group.DisplayName} ({group.TabCount})",
			VerticalAlignment = VerticalAlignment.Center,
		});
		return panel;
	}

	private static T? FindVisualChild<T>(DependencyObject parent, string? name = null) where T : DependencyObject {
		int count = VisualTreeHelper.GetChildrenCount(parent);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(parent, i);
			if (child is T typed && (name == null || (child is FrameworkElement fe && fe.Name == name))) {
				return typed;
			}
			T? nested = FindVisualChild<T>(child, name);
			if (nested != null) {
				return nested;
			}
		}
		return null;
	}
}
