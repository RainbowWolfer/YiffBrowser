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
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

public partial class TabOverviewView : UserControl {
	private const string DynamicGroupMenuTag = "DynamicOverviewTabGroupMenuItem";

	private E621MainViewModel? subscribedViewModel;
	private TabGroupItem? editingGroup;
	private bool isUpdatingEditorName;

	public TabOverviewView() {
		InitializeComponent();
		DataContextChanged += TabOverviewView_DataContextChanged;
		Unloaded += TabOverviewView_Unloaded;
	}

	private void TabOverviewView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (subscribedViewModel != null) {
			subscribedViewModel.GroupEditorRequested -= OnGroupEditorRequested;
			subscribedViewModel = null;
		}

		if (e.NewValue is E621MainViewModel vm) {
			subscribedViewModel = vm;
			subscribedViewModel.GroupEditorRequested += OnGroupEditorRequested;
		}
	}

	private void TabOverviewView_Unloaded(object sender, RoutedEventArgs e) {
		OverviewGroupEditorPopup.IsOpen = false;
	}

	private void OnGroupEditorRequested(TabGroupItem group) {
		if (DataContext is not E621MainViewModel vm || !vm.IsTabOverviewVisible) {
			return;
		}

		Dispatcher.BeginInvoke(() => {
			OpenGroupEditor(group, TabOverviewSectionsControl, PlacementMode.MousePoint);
		}, DispatcherPriority.Loaded);
	}

	private void OverviewEditGroupButton_Click(object sender, RoutedEventArgs e) {
		if (sender is Button { Tag: TabGroupItem group } btn) {
			OpenGroupEditor(group, btn, PlacementMode.Bottom);
		}
	}

	private void OpenGroupEditor(TabGroupItem group, FrameworkElement anchor, PlacementMode placement) {
		editingGroup = group;
		isUpdatingEditorName = true;
		try {
			OverviewGroupNameTextBox.Text = group.Name;
		} finally {
			isUpdatingEditorName = false;
		}

		OverviewGroupEditorPopup.PlacementTarget = anchor;
		OverviewGroupEditorPopup.Placement = placement;
		OverviewGroupEditorPopup.IsOpen = true;

		Dispatcher.BeginInvoke(() => {
			UpdateSwatchSelectionVisuals();
			OverviewGroupNameTextBox.Focus();
			OverviewGroupNameTextBox.SelectAll();
		}, DispatcherPriority.Input);
	}

	private void UpdateSwatchSelectionVisuals() {
		string activeHex = editingGroup?.ColorHex ?? string.Empty;
		for (int i = 0; i < OverviewGroupSwatches.Items.Count; i++) {
			if (OverviewGroupSwatches.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter presenter) {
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

	private void OverviewGroupEditorPopup_Closed(object? sender, EventArgs e) {
		editingGroup = null;
	}

	private void OverviewGroupNameTextBox_TextChanged(object sender, TextChangedEventArgs e) {
		if (isUpdatingEditorName || editingGroup == null || DataContext is not E621MainViewModel vm) {
			return;
		}

		vm.RenameGroup(editingGroup, OverviewGroupNameTextBox.Text);
	}

	private void OverviewGroupNameTextBox_KeyDown(object sender, KeyEventArgs e) {
		if (e.Key is Key.Enter or Key.Escape) {
			OverviewGroupEditorPopup.IsOpen = false;
			e.Handled = true;
		}
	}

	private void OverviewGroupColorSwatch_Click(object sender, RoutedEventArgs e) {
		if (editingGroup == null || DataContext is not E621MainViewModel vm) {
			return;
		}

		if (sender is Button { Tag: string hex }) {
			vm.SetGroupColor(editingGroup, hex);
			UpdateSwatchSelectionVisuals();
		}
	}

	private void TabCardButton_ContextMenuOpening(object sender, ContextMenuEventArgs e) {
		if (sender is not Button btn || btn.ContextMenu is not { } menu) {
			return;
		}

		if (btn.DataContext is not PostTabItem tab || DataContext is not E621MainViewModel vm) {
			return;
		}

		for (int i = menu.Items.Count - 1; i >= 0; i--) {
			if (menu.Items[i] is FrameworkElement fe && Equals(fe.Tag, DynamicGroupMenuTag)) {
				menu.Items.RemoveAt(i);
			}
		}

		List<PostTabItem> targets = vm.ResolveOverviewOrBarTargets(tab);
		int insertIndex = Math.Min(2, menu.Items.Count); // Right after "Open" + first Separator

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
				if (targets.All(t => ReferenceEquals(t.Group, grp))) {
					continue;
				}

				candidateCount++;
				TabGroupItem captured = grp;
				MenuItem grpItem = new() {
					Header = PostTabControlView.CreateGroupMenuHeader(grp),
				};
				grpItem.Click += (_, _) => vm.AddTabsToGroup(targets, captured);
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

		menu.Items.Insert(insertIndex, new Separator { Tag = DynamicGroupMenuTag });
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
