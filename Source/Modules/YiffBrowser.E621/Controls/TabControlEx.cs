using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace YiffBrowser.E621.Controls;

internal class TabControlEx : TabControl {

	internal event Action<TabItemEx, FrameworkElement>? GroupPillLeftClicked;
	internal event Action<TabItemEx, FrameworkElement>? GroupPillRightClicked;
	internal event Action<TabItemEx, FrameworkElement>? GroupPillMouseEntered;
	internal event Action<TabItemEx, FrameworkElement>? GroupPillMouseLeft;

	internal void NotifyGroupPillLeftClick(TabItemEx item, FrameworkElement pill) => GroupPillLeftClicked?.Invoke(item, pill);
	internal void NotifyGroupPillRightClick(TabItemEx item, FrameworkElement pill) => GroupPillRightClicked?.Invoke(item, pill);
	internal void NotifyGroupPillMouseEnter(TabItemEx item, FrameworkElement pill) => GroupPillMouseEntered?.Invoke(item, pill);
	internal void NotifyGroupPillMouseLeave(TabItemEx item, FrameworkElement pill) => GroupPillMouseLeft?.Invoke(item, pill);

	internal static FrameworkElement? FindGroupPill(DependencyObject? source, DependencyObject stopAt) {
		DependencyObject? current = source;
		while (current != null && !ReferenceEquals(current, stopAt)) {
			if (current is FrameworkElement fe && (fe.Name == "PART_GroupPill" || Equals(fe.Tag, "TabGroupPill"))) {
				return fe;
			}
			current = ViewHelper.GetParent(current);
		}
		return null;
	}

	public static readonly DependencyProperty SelectedItemsProperty = DependencyProperty.Register(
		nameof(SelectedItems),
		typeof(IEnumerable<object>),
		typeof(TabControlEx),
		new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault)
	);

	public IEnumerable<object> SelectedItems {
		get => (IEnumerable<object>)GetValue(SelectedItemsProperty);
		set => SetValue(SelectedItemsProperty, value);
	}

	public ICommand TabsManageCommand {
		get => (ICommand)GetValue(TabsManageCommandProperty);
		set => SetValue(TabsManageCommandProperty, value);
	}

	public static readonly DependencyProperty TabsManageCommandProperty = DependencyProperty.Register(
		nameof(TabsManageCommand),
		typeof(ICommand),
		typeof(TabControlEx),
		new PropertyMetadata(null)
	);

	public ICommand? NewTabCommand {
		get => (ICommand?)GetValue(NewTabCommandProperty);
		set => SetValue(NewTabCommandProperty, value);
	}

	public static readonly DependencyProperty NewTabCommandProperty = DependencyProperty.Register(
		nameof(NewTabCommand),
		typeof(ICommand),
		typeof(TabControlEx),
		new PropertyMetadata(null)
	);



	public ContextMenu HeaderContextMenu {
		get => (ContextMenu)GetValue(HeaderContextMenuProperty);
		set => SetValue(HeaderContextMenuProperty, value);
	}

	public static readonly DependencyProperty HeaderContextMenuProperty = DependencyProperty.Register(
		nameof(HeaderContextMenu),
		typeof(ContextMenu),
		typeof(TabControlEx),
		new PropertyMetadata(null)
	);




	public DataTemplate TabListItemTemplate {
		get => (DataTemplate)GetValue(TabListItemTemplateProperty);
		set => SetValue(TabListItemTemplateProperty, value);
	}

	public static readonly DependencyProperty TabListItemTemplateProperty = DependencyProperty.Register(
		nameof(TabListItemTemplate),
		typeof(DataTemplate),
		typeof(TabControlEx),
		new PropertyMetadata(null)
	);

	public bool IsTabHeaderHidden {
		get => (bool)GetValue(IsTabHeaderHiddenProperty);
		set => SetValue(IsTabHeaderHiddenProperty, value);
	}

	public static readonly DependencyProperty IsTabHeaderHiddenProperty = DependencyProperty.Register(
		nameof(IsTabHeaderHidden),
		typeof(bool),
		typeof(TabControlEx),
		new PropertyMetadata(false, OnIsTabHeaderHiddenChanged)
	);

	private static void OnIsTabHeaderHiddenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is TabControlEx tabControl && e.NewValue is false) {
			tabControl.ScrollActiveTabIntoViewSoon();
		}
	}

	private TabItemEx? _lastClickedItem;
	private bool _isHandlingInternalSelection; // 逻辑锁
	private bool _isSynchronizingContainerSelection;
	private bool _isContainerSelectionSyncScheduled;

	private ScrollViewerEx? scrollViewer;
	private FrameworkElement? headerPanelBorder;

	public TabControlEx() {
		ItemContainerGenerator.StatusChanged += ItemContainerGenerator_StatusChanged;
	}

	private void ItemContainerGenerator_StatusChanged(object? sender, EventArgs e) {
		if (ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated) {
			SynchronizeContainerSelectionStates();
		}
	}

	internal void ScheduleContainerSelectionSync() {
		if (_isContainerSelectionSyncScheduled) {
			return;
		}
		_isContainerSelectionSyncScheduled = true;
		_ = Dispatcher.BeginInvoke(() => {
			_isContainerSelectionSyncScheduled = false;
			SynchronizeContainerSelectionStates();
		}, DispatcherPriority.Input);
	}

	internal void SynchronizeContainerSelectionStates() {
		if (_isSynchronizingContainerSelection) {
			return;
		}

		_isSynchronizingContainerSelection = true;
		try {
			TabItemEx? activeContainer = SelectedItem != null
				? ItemContainerGenerator.ContainerFromItem(SelectedItem) as TabItemEx
				: null;
			if (activeContainer == null && SelectedIndex >= 0 && SelectedIndex < Items.Count) {
				activeContainer = ItemContainerGenerator.ContainerFromIndex(SelectedIndex) as TabItemEx;
			}

			bool hasAnySecondarySelection = false;
			for (int i = 0; i < Items.Count; i++) {
				if (ItemContainerGenerator.ContainerFromIndex(i) is TabItemEx container) {
					bool shouldBeSelected = ReferenceEquals(container, activeContainer);
					if (container.IsSelected != shouldBeSelected) {
						container.SetCurrentValue(Selector.IsSelectedProperty, shouldBeSelected);
					}
					if (container.IsSelected2) {
						hasAnySecondarySelection = true;
					}
				}
			}

			if (headerPanelBorder is Panel panel) {
				foreach (UIElement child in panel.Children) {
					if (child is TabItemEx container) {
						bool shouldBeSelected = ReferenceEquals(container, activeContainer);
						if (container.IsSelected != shouldBeSelected) {
							container.SetCurrentValue(Selector.IsSelectedProperty, shouldBeSelected);
						}
						if (container.IsSelected2) {
							hasAnySecondarySelection = true;
						}
					}
				}
			}

			if (!_isHandlingInternalSelection && !hasAnySecondarySelection && activeContainer != null) {
				activeContainer.IsSelected2 = true;
				_lastClickedItem ??= activeContainer;
				UpdateSelectedItems();
			}
		} finally {
			_isSynchronizingContainerSelection = false;
		}
	}

	public override void OnApplyTemplate() {
		if (headerPanelBorder != null) {
			headerPanelBorder.MouseDown -= HeaderPanelBorder_MouseDown;
			headerPanelBorder = null;
		}

		base.OnApplyTemplate();

		scrollViewer = GetTemplateChild("tabHeaderScrollViewer") as ScrollViewerEx;

		headerPanelBorder = GetTemplateChild("headerPanel") as FrameworkElement;
		if (headerPanelBorder != null) {
			headerPanelBorder.MouseDown += HeaderPanelBorder_MouseDown;
		}
	}

	private void HeaderPanelBorder_MouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton is MouseButton.Left) {
			ClearAllSecondarySelection();
			UpdateSelectedItems();
		}
	}

	internal void UpdateSelectedItems() {
		List<object> currentSelected = [];
		foreach (object? item in Items) {
			if (ItemContainerGenerator.ContainerFromItem(item) is TabItemEx container && container.IsSelected2) {
				currentSelected.Add(item);
			}
		}

		SelectedItems = currentSelected;
	}

	internal void HandleMultiSelect(TabItemEx currentItem, MultiSelectMode mode, bool willChangeSelection) {
		if (willChangeSelection) {
			_isHandlingInternalSelection = true;
		}
		try {
			int currentIndex = ItemContainerGenerator.IndexFromContainer(currentItem);

			if (mode == MultiSelectMode.None) {
				ClearAllSecondarySelection();
				currentItem.IsSelected2 = true;
				_lastClickedItem = currentItem;
			} else if (mode == MultiSelectMode.Ctrl) {
				EnsureActiveAnchorSelected();
				currentItem.IsSelected2 = !currentItem.IsSelected2;
				_lastClickedItem = currentItem;
			} else if (mode == MultiSelectMode.Shift) {
				EnsureActiveAnchorSelected();
				int anchorIndex = _lastClickedItem != null ? ItemContainerGenerator.IndexFromContainer(_lastClickedItem) : -1;
				if (anchorIndex < 0) {
					currentItem.IsSelected2 = true;
					_lastClickedItem = currentItem;
				} else if (currentIndex >= 0) {
					int start = Math.Min(anchorIndex, currentIndex);
					int end = Math.Max(anchorIndex, currentIndex);

					ClearAllSecondarySelection();
					for (int i = start; i <= end; i++) {
						if (ItemContainerGenerator.ContainerFromIndex(i) is TabItemEx container) {
							container.IsSelected2 = true;
						}
					}
				}
			}
		} finally {
			UpdateSelectedItems();
		}
	}

	internal void EndInternalSelection() => _isHandlingInternalSelection = false;

	private void EnsureActiveAnchorSelected() {
		if (_lastClickedItem != null && ItemContainerGenerator.IndexFromContainer(_lastClickedItem) >= 0) {
			return;
		}
		if (SelectedItem != null && ItemContainerGenerator.ContainerFromItem(SelectedItem) is TabItemEx activeContainer) {
			activeContainer.IsSelected2 = true;
			_lastClickedItem = activeContainer;
		}
	}

	private void ClearAllSecondarySelection() {
		foreach (object? item in Items) {
			if (ItemContainerGenerator.ContainerFromItem(item) is TabItemEx container) {
				container.IsSelected2 = false;
			}
		}
		// 这里不需要单独调 UpdateSelectedItems，因为通常调用它的地方后面会统一调一次
	}

	protected override void OnSelectionChanged(SelectionChangedEventArgs e) {
		base.OnSelectionChanged(e);

		// 如果是多选逻辑触发的切换，跳过清空逻辑
		if (_isHandlingInternalSelection) {
			_isHandlingInternalSelection = false; // 用完即解锁
		} else {
			// 说明是键盘切换、代码切换或普通单击切换
			if (SelectedItem != null) {
				ClearAllSecondarySelection();
				if (ItemContainerGenerator.ContainerFromItem(SelectedItem) is TabItemEx container) {
					container.IsSelected2 = true;
					_lastClickedItem = container;
				}
			}
			UpdateSelectedItems();
		}

		SynchronizeContainerSelectionStates();
		ScrollActiveTabIntoViewSoon();
	}

	private void ScrollActiveTabIntoViewSoon() {
		_ = Dispatcher.BeginInvoke(new Action(() => {
			SynchronizeContainerSelectionStates();
			if (!IsTabHeaderHidden
				&& scrollViewer is { IsVisible: true } sv
				&& SelectedItem != null
				&& ItemContainerGenerator.ContainerFromItem(SelectedItem) is FrameworkElement { IsVisible: true } container
				&& container.IsDescendantOf(sv)) {
				sv.ScrollToElement(container, 10, TabStripPlacement);
			}
		}), DispatcherPriority.Loaded);
	}

	protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e) {
		base.OnItemsChanged(e);
		if (_lastClickedItem != null && ItemContainerGenerator.IndexFromContainer(_lastClickedItem) < 0) {
			_lastClickedItem = null;
		}
		SynchronizeContainerSelectionStates();
		ScheduleContainerSelectionSync();
		// 当标签页被关闭/删除时，同步更新多选列表
		UpdateSelectedItems();
	}

	protected override void OnPreviewKeyDown(KeyEventArgs e) {
		base.OnPreviewKeyDown(e);
		// Tab switching shortcuts are handled centrally by E621ShortcutDispatcher.
	}

	protected override bool IsItemItsOwnContainerOverride(object item) => item is TabItemEx;

	protected override DependencyObject GetContainerForItemOverride() => new TabItemEx();
}

public class TabItemEx : TabItem {

	private FrameworkElement? groupPillElement;

	public bool IsSelected2 {
		get => (bool)GetValue(IsSelected2Property);
		set => SetValue(IsSelected2Property, value);
	}

	public static readonly DependencyProperty IsSelected2Property = DependencyProperty.Register(
		nameof(IsSelected2),
		typeof(bool),
		typeof(TabItemEx),
		new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.Journal, OnIsSelected2Changed)
	);

	private static void OnIsSelected2Changed(DependencyObject d, DependencyPropertyChangedEventArgs e) {

	}

	public override void OnApplyTemplate() {
		if (groupPillElement != null) {
			groupPillElement.MouseEnter -= GroupPill_MouseEnter;
			groupPillElement.MouseLeave -= GroupPill_MouseLeave;
			groupPillElement = null;
		}

		base.OnApplyTemplate();

		groupPillElement = GetTemplateChild("PART_GroupPill") as FrameworkElement;
		if (groupPillElement != null) {
			groupPillElement.MouseEnter += GroupPill_MouseEnter;
			groupPillElement.MouseLeave += GroupPill_MouseLeave;
		}
	}

	private void GroupPill_MouseEnter(object sender, MouseEventArgs e) {
		if (groupPillElement != null && ItemsControl.ItemsControlFromItemContainer(this) is TabControlEx tabControl) {
			tabControl.NotifyGroupPillMouseEnter(this, groupPillElement);
		}
	}

	private void GroupPill_MouseLeave(object sender, MouseEventArgs e) {
		if (groupPillElement != null && ItemsControl.ItemsControlFromItemContainer(this) is TabControlEx tabControl) {
			tabControl.NotifyGroupPillMouseLeave(this, groupPillElement);
		}
	}

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
		TabControlEx? tabControl = ItemsControl.ItemsControlFromItemContainer(this) as TabControlEx;
		if (TabControlEx.FindGroupPill(e.OriginalSource as DependencyObject, this) is { } pill) {
			e.Handled = true;
			tabControl?.NotifyGroupPillLeftClick(this, pill);
			return;
		}

		if (tabControl != null) {
			MultiSelectMode mode = KeyboardHelper.ShiftPressed
				? MultiSelectMode.Shift
				: KeyboardHelper.ControlPressed
					? MultiSelectMode.Ctrl
					: MultiSelectMode.None;
			tabControl.HandleMultiSelect(this, mode, willChangeSelection: true);
		}

		try {
			base.OnMouseLeftButtonDown(e);
		} finally {
			tabControl?.EndInternalSelection();
		}
	}

	protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) {
		TabControlEx? tabControl = ItemsControl.ItemsControlFromItemContainer(this) as TabControlEx;
		if (TabControlEx.FindGroupPill(e.OriginalSource as DependencyObject, this) is { } pill) {
			e.Handled = true;
			tabControl?.NotifyGroupPillRightClick(this, pill);
			return;
		}

		if (tabControl != null) {
			// 逻辑：如果当前项已经是 IsSelected2，则保持多选状态不变
			// 如果当前项不是 IsSelected2，则清空其他，只选自己
			if (!IsSelected2) {
				tabControl.HandleMultiSelect(this, MultiSelectMode.None, willChangeSelection: false);
			}
		}

		base.OnMouseRightButtonDown(e);
	}

	protected override void OnSelected(RoutedEventArgs e) {
		base.OnSelected(e);
		TabControlEx? tabControl = ItemsControl.ItemsControlFromItemContainer(this) as TabControlEx
			?? this.FindVisualParent<TabControlEx>();
		tabControl?.ScheduleContainerSelectionSync();
	}

	protected override void OnContextMenuOpening(ContextMenuEventArgs e) {
		if (TabControlEx.FindGroupPill(e.OriginalSource as DependencyObject, this) != null) {
			e.Handled = true;
			return;
		}
		base.OnContextMenuOpening(e);
	}

	protected override void OnContextMenuClosing(ContextMenuEventArgs e) => base.OnContextMenuClosing(e);
}

internal enum MultiSelectMode { None, Ctrl, Shift }