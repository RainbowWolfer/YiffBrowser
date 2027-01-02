using DevExpress.Mvvm;
using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Controls;

public partial class TagsListView : UserControl {

	public static readonly DependencyProperty IsKeyboardFocusedRowProperty = DependencyProperty.RegisterAttached(
		"IsKeyboardFocusedRow",
		typeof(bool),
		typeof(TagsListView),
		new FrameworkPropertyMetadata(false)
	);

	public static bool GetIsKeyboardFocusedRow(DependencyObject obj) => (bool)obj.GetValue(IsKeyboardFocusedRowProperty);
	public static void SetIsKeyboardFocusedRow(DependencyObject obj, bool value) => obj.SetValue(IsKeyboardFocusedRowProperty, value);

	private DependencyObject? keyboardFocusedElement;
	private string? keyboardFocusedGroupName;
	private string? keyboardFocusedTagText;


	public Tags? Tags {
		get => (Tags)GetValue(TagsProperty);
		set => SetValue(TagsProperty, value);
	}

	public static readonly DependencyProperty TagsProperty = DependencyProperty.Register(
		nameof(Tags),
		typeof(Tags),
		typeof(TagsListView),
		new PropertyMetadata(null, OnTagsChanged)
	);

	private static void OnTagsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((TagsListView)d).Update();

	public E621Post? Post {
		get => (E621Post?)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(TagsListView),
		new PropertyMetadata(null, OnPostChanged)
	);

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((TagsListView)d).ApplyTagListAppearance();

	public ModuleType ModuleType {
		get => (ModuleType)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType),
		typeof(TagsListView),
		new PropertyMetadata(ModuleType.E621, OnModuleTypeChanged)
	);

	private static void OnModuleTypeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		TagsListView view = (TagsListView)d;
		if (view.IsLoaded) {
			view.SubscribeTagLists();
			view.ApplyTagListAppearance();
		}
	}

	public ObservableCollection<TagListItem> Items { get; } = [];
	public CollectionViewSource CollectionViewSource { get; } = new();
	public ICommand SearchTagCommand { get; }
	public WikiPopupViewModel WikiPopup { get; } = new();

	private SubscriptionToken? subscriptionToken;
	private TagListsService? subscribedTagLists;
	private SubscriptionService? subscribedSubscriptions;
	private CancellationTokenSource? wikiCts;

	public TagsListView() {
		SearchTagCommand = new DelegateCommand<TagListItem>(OnSearchTag);
		InitializeComponent();

		CollectionViewSource.Source = Items;
		CollectionViewSource.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TagListItem.Category)));
		TagsListBox.ItemsSource = CollectionViewSource.View;

		TagsSearchBar.SearchStarted += TagsSearchBar_SearchStarted;
		TagsSearchBar.TextChanged += TagsSearchBar_TextChanged;
		TagsSearchBar.PreviewKeyDown += TagsSearchBar_PreviewKeyDown;
		TagsListBox.SelectionChanged += TagsListBox_SelectionChanged;
		TagsListBox.GotKeyboardFocus += TagsListBox_GotKeyboardFocus;

		if (!ViewHelper.IsInDesignerMode) {
			Loaded += TagsListView_Loaded;
			Unloaded += TagsListView_Unloaded;
		}
	}

	private void TagsListView_Loaded(object sender, RoutedEventArgs e) {
		if (IoC.Container != null) {
			subscriptionToken ??= IoC.EventAggregator.GetEvent<ThemeChangedEvent>().Subscribe(OnThemeChanged);
		}
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		SubscribeTagLists();
		ApplyTagListAppearance();
	}

	private void TagsListView_Unloaded(object sender, RoutedEventArgs e) {
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		if (wikiCts is { } oldCts) {
			wikiCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		if (subscriptionToken != null && IoC.Container != null) {
			IoC.EventAggregator.GetEvent<ThemeChangedEvent>().Unsubscribe(subscriptionToken);
			subscriptionToken = null;
		}
		UnsubscribeTagLists();
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) => ApplyTagListAppearance();

	private void SubscribeTagLists() {
		if (IoC.Container == null) {
			return;
		}
		TagListsService service = TagListsService.Get(GetModuleType());
		SubscriptionService subSvc = SubscriptionService.Get(GetModuleType());
		if (ReferenceEquals(subscribedTagLists, service) && ReferenceEquals(subscribedSubscriptions, subSvc)) {
			return;
		}

		UnsubscribeTagLists();
		subscribedTagLists = service;
		subscribedTagLists.Changed += OnTagListsChanged;
		subscribedSubscriptions = subSvc;
		subscribedSubscriptions.Changed += OnTagListsChanged;
	}

	private void UnsubscribeTagLists() {
		if (subscribedTagLists != null) {
			subscribedTagLists.Changed -= OnTagListsChanged;
			subscribedTagLists = null;
		}
		if (subscribedSubscriptions != null) {
			subscribedSubscriptions.Changed -= OnTagListsChanged;
			subscribedSubscriptions = null;
		}
	}

	private void OnTagListsChanged(object? sender, EventArgs e) => ApplyTagListAppearance();

	private void OnThemeChanged(ThemeChangedEventArgs args) {
		foreach (TagListItem item in Items) {
			item.Raise();
		}
	}

	private void TagsSearchBar_SearchStarted(object? sender, ValueEventArgs<string> e) => UpdateSearchCondition();

	private void TagsSearchBar_TextChanged(object sender, TextChangedEventArgs e) => UpdateSearchCondition();

	private void UpdateSearchCondition() {
		string searchText = TagsSearchBar.Text.SafeString().Trim().ToLower();

		if (string.IsNullOrWhiteSpace(searchText)) {
			CollectionViewSource.View.Filter = null;
		} else {
			CollectionViewSource.View.Filter = obj => {
				if (obj is TagListItem item) {
					return item.Text.Contains(searchText, StringComparison.CurrentCultureIgnoreCase);
				}
				return false;
			};
		}

		ClearKeyboardCursor();
	}

	public void ClearSearchTags() {
		TagsSearchBar.Text = string.Empty;
		UpdateSearchCondition();
	}

	private void Update() {
		bool restoreCursorAfterUpdate = (keyboardFocusedElement != null || TagsListBox.IsKeyboardFocusWithin) && !IsSearchBoxFocused;
		ClearKeyboardCursor();
		Items.Clear();
		if (Tags == null) {
			return;
		}

		AddItems(E621TagCategory.Artists, Tags.Artist);
		AddItems(E621TagCategory.Director, Tags.Director);
		AddItems(E621TagCategory.Contributor, Tags.Contributor);
		AddItems(E621TagCategory.Copyrights, Tags.Copyright);
		AddItems(E621TagCategory.Franchise, Tags.Franchise);
		AddItems(E621TagCategory.Characters, Tags.Character);
		AddItems(E621TagCategory.Species, Tags.Species);
		AddItems(E621TagCategory.General, Tags.General);
		AddItems(E621TagCategory.Invalid, Tags.Invalid);
		AddItems(E621TagCategory.Lore, Tags.Lore);
		AddItems(E621TagCategory.Meta, Tags.Meta);
		ApplyTagListAppearance();

		if (restoreCursorAfterUpdate && Items.Count > 0) {
			_ = Dispatcher.BeginInvoke(() => {
				if (IsLoaded && IsVisible && !IsSearchBoxFocused && TagsListBox.IsKeyboardFocusWithin) {
					EnsureKeyboardCursor(bringIntoView: false);
				}
			}, System.Windows.Threading.DispatcherPriority.Loaded);
		}
	}

	private void ApplyTagListAppearance() {
		if (ViewHelper.IsInDesignerMode || IoC.Container == null || Items.Count == 0) {
			return;
		}

		TagListsService service = TagListsService.Get(GetModuleType());
		PostTagAppearance appearance = Post != null
			? service.Evaluate(Post)
			: Tags != null
				? TagListsEvaluator.Evaluate(service.EnsureLoaded(), Tags.GetAllTags(), E621Rating.Safe)
				: PostTagAppearance.Empty;

		Dictionary<string, List<HighlightBadge>> highlightsByTag = TagListsEvaluator.BuildHighlightBadgesByTag(appearance);
		Dictionary<string, List<string>> blockLinesByTag = TagListsEvaluator.BuildBlockLinesByTag(appearance);
		SubscriptionService subService = SubscriptionService.Get(GetModuleType());

		foreach (TagListItem item in Items) {
			highlightsByTag.TryGetValue(item.Text, out List<HighlightBadge>? badges);
			blockLinesByTag.TryGetValue(item.Text, out List<string>? blockLines);
			item.ApplyAppearance(badges, blockLines, subService.IsSubscribedTag(item.Text));
		}
	}

	private void AddItems(E621TagCategory category, List<string>? list) {
		foreach (string item in list ?? []) {
			Items.Add(new TagListItem(category, item));
		}
	}

	private void CopyTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			item.Text.CopyToClipboard();
		}
	}

	private void CopyAllTags_Click(object sender, RoutedEventArgs e) {
		string tags = string.Join(' ', Items.Select(x => x.Text));
		if (tags.IsNotBlank()) {
			tags.CopyToClipboard();
		}
	}

	private void CopyCategoryTags_Click(object sender, RoutedEventArgs e) {
		if (GetContextGroup(sender) is CollectionViewGroup group) {
			string tags = string.Join(' ', group.Items.OfType<TagListItem>().Select(x => x.Text));
			if (tags.IsNotBlank()) {
				tags.CopyToClipboard();
			}
		}
	}

	private void SearchCategoryTags_Click(object sender, RoutedEventArgs e) {
		if (GetContextGroup(sender) is CollectionViewGroup group) {
			string[] tags = [.. group.Items.OfType<TagListItem>().Select(x => x.Text)];
			if (tags.Length > 0) {
				SearchTags(tags);
			}
		}
	}

	private void TagsListBox_SelectionChanged(object sender, SelectionChangedEventArgs e) {
		if (TagsListBox.SelectedIndex != -1) {
			TagsListBox.SelectedIndex = -1;
		}
	}

	private void TagsListBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) {
		if (keyboardFocusedElement == null && IsKeyboardFocusWithin) {
			EnsureKeyboardCursor(bringIntoView: false);
		}
	}

	internal bool IsSearchBoxFocused => TagsSearchBar.IsKeyboardFocusWithin;

	private void TagsSearchBar_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key is Key.Down or Key.Return && Keyboard.Modifiers == ModifierKeys.None) {
			ReturnFromSearchBox();
			e.Handled = true;
		}
	}

	internal void FocusSearchBox() {
		ClearKeyboardCursor();
		InputMethod.SetIsInputMethodEnabled(TagsSearchBar, true);
		TagsSearchBar.Focus();
		Keyboard.Focus(TagsSearchBar);
		TagsSearchBar.SelectAll();
	}

	private void FocusTagsListBox() {
		InputMethod.SetIsInputMethodEnabled(TagsListBox, false);
		TagsListBox.IsTextSearchEnabled = false;
		TagsListBox.Focusable = true;
		if (FocusManager.GetFocusScope(TagsListBox) is { } scope) {
			FocusManager.SetFocusedElement(scope, TagsListBox);
		}
		TagsListBox.Focus();
		Keyboard.Focus(TagsListBox);
	}

	internal void ReturnFromSearchBox() {
		FocusTagsListBox();
		EnsureKeyboardCursor(bringIntoView: true);
	}

	internal void FocusKeyboardCursor(bool resetIfNone = true) {
		FocusTagsListBox();
		if (resetIfNone || keyboardFocusedElement == null) {
			EnsureKeyboardCursor(bringIntoView: true);
		}
	}

	internal void ActivateFromMouseClick(DependencyObject? clickedSource) {
		if (!IsLoaded || !IsVisible) {
			return;
		}
		if (IsDescendantOrSelfViaViewHelper(clickedSource, TagsSearchBar) || IsSearchBoxFocused) {
			return;
		}

		FocusTagsListBox();

		List<VisualTagNavRow> rows = CollectVisibleNavRows();
		if (rows.Count == 0 && Items.Count > 0) {
			TagsListBox.UpdateLayout();
			rows = CollectVisibleNavRows();
		}
		if (rows.Count == 0) {
			return;
		}

		if (clickedSource != null) {
			ListBoxItem? clickedItem = clickedSource.FindVisualParent<ListBoxItem>();
			if (clickedItem != null && IsDescendantOrSelfViaViewHelper(clickedItem, TagsListBox)) {
				for (int i = 0; i < rows.Count; i++) {
					if (!rows[i].IsGroup && ReferenceEquals(rows[i].ListBoxItem, clickedItem)) {
						ApplyCursor(rows[i], bringIntoView: false);
						return;
					}
				}
			}

			Expander? clickedExpander = clickedSource.FindVisualParent<Expander>();
			if (clickedExpander != null && IsDescendantOrSelfViaViewHelper(clickedExpander, TagsListBox)) {
				for (int i = 0; i < rows.Count; i++) {
					if (rows[i].IsGroup && ReferenceEquals(rows[i].Expander, clickedExpander)) {
						ApplyCursor(rows[i], bringIntoView: false);
						return;
					}
				}
			}
		}

		if (keyboardFocusedElement == null) {
			EnsureKeyboardCursor(bringIntoView: false);
		}
	}

	private static bool IsDescendantOrSelfViaViewHelper(DependencyObject? node, DependencyObject ancestor) {
		for (DependencyObject? current = node; current != null; current = ViewHelper.GetParent(current)) {
			if (ReferenceEquals(current, ancestor)) {
				return true;
			}
		}
		return false;
	}

	internal void ClearKeyboardCursor() {
		if (keyboardFocusedElement != null) {
			SetIsKeyboardFocusedRow(keyboardFocusedElement, false);
			keyboardFocusedElement = null;
		}
		keyboardFocusedGroupName = null;
		keyboardFocusedTagText = null;
	}

	internal bool TryDismissOverlay() {
		if (WikiPopup.IsOpen) {
			WikiPopup.IsOpen = false;
			return true;
		}
		return false;
	}

	internal bool HandleKeyboardNavigation(Func<string, bool> matchesAction, Key rawKey) {
		if (matchesAction(ShortcutActions.NavBack) || matchesAction(ShortcutActions.NavCancel)) {
			if (TryDismissOverlay()) {
				return true;
			}
			return false;
		}

		List<VisualTagNavRow> rows = CollectVisibleNavRows();
		if (rows.Count == 0) {
			if (matchesAction(ShortcutActions.NavUp)) {
				FocusSearchBox();
				return true;
			}
			return false;
		}

		int currentIndex = ResolveCurrentCursorIndex(rows);
		TagNavEntry[] entries = BuildNavEntries(rows);

		if (matchesAction(ShortcutActions.NavUp)) {
			if (currentIndex == 0) {
				FocusSearchBox();
				return true;
			}
			int next = TagListCursorHelper.StepVertical(entries, currentIndex, -1);
			ApplyCursor(rows[next], bringIntoView: true);
			return true;
		}

		if (matchesAction(ShortcutActions.NavDown)) {
			int next = TagListCursorHelper.StepVertical(entries, currentIndex, +1);
			ApplyCursor(rows[next], bringIntoView: true);
			return true;
		}

		if (matchesAction(ShortcutActions.NavLeft)) {
			if (currentIndex < 0) {
				ApplyCursor(rows[0], bringIntoView: true);
				return true;
			}

			TagNavTransition transition = TagListCursorHelper.StepLeft(entries, currentIndex);
			switch (transition.Kind) {
				case TagNavTransitionKind.MoveToIndex:
					ApplyCursor(rows[transition.TargetIndex], bringIntoView: true);
					return true;
				case TagNavTransitionKind.CollapseGroup:
					rows[currentIndex].Expander.IsExpanded = false;
					ApplyCursor(rows[currentIndex], bringIntoView: true);
					return true;
				default:
					return true;
			}
		}

		if (matchesAction(ShortcutActions.NavRight)) {
			if (currentIndex < 0) {
				ApplyCursor(rows[0], bringIntoView: true);
				return true;
			}

			TagNavTransition transition = TagListCursorHelper.StepRight(entries, currentIndex);
			switch (transition.Kind) {
				case TagNavTransitionKind.ExpandGroup:
					rows[currentIndex].Expander.IsExpanded = true;
					ApplyCursor(rows[currentIndex], bringIntoView: true);
					return true;
				case TagNavTransitionKind.MoveToIndex:
					ApplyCursor(rows[transition.TargetIndex], bringIntoView: true);
					return true;
				default:
					return true;
			}
		}

		if (matchesAction(ShortcutActions.NavConfirm) || rawKey == Key.Space) {
			if (currentIndex < 0) {
				ApplyCursor(rows[0], bringIntoView: true);
				return true;
			}

			VisualTagNavRow current = rows[currentIndex];
			if (current.IsGroup) {
				current.Expander.IsExpanded = !current.Expander.IsExpanded;
				ApplyCursor(current, bringIntoView: true);
				return true;
			}

			if (current.TagItem != null && matchesAction(ShortcutActions.NavConfirm)) {
				OnSearchTag(current.TagItem);
				return true;
			}

			return true;
		}

		if (matchesAction(ShortcutActions.NavContextMenu)) {
			if (currentIndex < 0) {
				ApplyCursor(rows[0], bringIntoView: true);
				currentIndex = 0;
			}

			VisualTagNavRow current = rows[currentIndex];
			if (current.IsGroup) {
				FrameworkElement placementAnchor = current.HeaderButton ?? (FrameworkElement)current.Expander;
				ContextMenu? groupMenu = current.Expander.ContextMenu;
				if (groupMenu != null) {
					// Keep DataContext on PlacementTarget as CollectionViewGroup so Copy/Search Category Tags work.
					AttachRefocusOnMenuClosed(groupMenu);
					groupMenu.PlacementTarget = placementAnchor;
					groupMenu.Placement = PlacementMode.Right;
					groupMenu.IsOpen = true;
					FocusFirstMenuItemAsync(groupMenu);
					return true;
				}
			} else if (current.ListBoxItem != null) {
				if (current.ListBoxItem.ContextMenu is { } tagMenu) {
					AttachRefocusOnMenuClosed(tagMenu);
				}
				return LeftHandNavigationHelper.TryOpenContextMenu(current.ListBoxItem, PlacementMode.Right);
			}
		}

		return false;
	}

	private void AttachRefocusOnMenuClosed(ContextMenu menu) {
		RoutedEventHandler? handler = null;
		handler = (_, _) => {
			menu.Closed -= handler;
			_ = Dispatcher.BeginInvoke(() => {
				if (IsVisible && keyboardFocusedElement != null && !WikiPopup.IsOpen) {
					FocusTagsListBox();
				}
			}, System.Windows.Threading.DispatcherPriority.Input);
		};
		menu.Closed += handler;
	}

	private static void FocusFirstMenuItemAsync(ContextMenu menu) {
		_ = menu.Dispatcher.BeginInvoke(() => {
			LeftHandNavigationHelper.TryHandleOpenContextMenu(menu, ShortcutActions.NavDown);
		}, System.Windows.Threading.DispatcherPriority.Input);
	}

	private void EnsureKeyboardCursor(bool bringIntoView) {
		List<VisualTagNavRow> rows = CollectVisibleNavRows();
		if (rows.Count == 0 && Items.Count > 0 && TagsListBox.IsLoaded) {
			TagsListBox.UpdateLayout();
			rows = CollectVisibleNavRows();
		}
		if (rows.Count == 0) {
			ClearKeyboardCursor();
			if (Items.Count > 0) {
				_ = Dispatcher.BeginInvoke(() => {
					if (IsLoaded && IsVisible && !IsSearchBoxFocused && TagsListBox.IsKeyboardFocusWithin && keyboardFocusedElement == null) {
						List<VisualTagNavRow> deferredRows = CollectVisibleNavRows();
						if (deferredRows.Count > 0) {
							int deferredIdx = ResolveCurrentCursorIndex(deferredRows);
							ApplyCursor(deferredRows[deferredIdx >= 0 ? deferredIdx : 0], bringIntoView: false);
						}
					}
				}, System.Windows.Threading.DispatcherPriority.Loaded);
			}
			return;
		}

		int idx = ResolveCurrentCursorIndex(rows);
		if (idx < 0) {
			idx = 0;
		}
		ApplyCursor(rows[idx], bringIntoView);
	}

	private int ResolveCurrentCursorIndex(List<VisualTagNavRow> rows) {
		if (keyboardFocusedElement != null) {
			for (int i = 0; i < rows.Count; i++) {
				if (ReferenceEquals(rows[i].VisualTarget, keyboardFocusedElement)) {
					return i;
				}
			}
		}

		if (!string.IsNullOrEmpty(keyboardFocusedTagText)) {
			for (int i = 0; i < rows.Count; i++) {
				if (!rows[i].IsGroup && string.Equals(rows[i].TagItem?.Text, keyboardFocusedTagText, StringComparison.Ordinal)) {
					return i;
				}
			}
		}

		if (!string.IsNullOrEmpty(keyboardFocusedGroupName)) {
			for (int i = 0; i < rows.Count; i++) {
				if (rows[i].IsGroup && string.Equals(rows[i].GroupName, keyboardFocusedGroupName, StringComparison.Ordinal)) {
					return i;
				}
			}
		}

		return -1;
	}

	private void ApplyCursor(VisualTagNavRow row, bool bringIntoView) {
		if (keyboardFocusedElement != null && !ReferenceEquals(keyboardFocusedElement, row.VisualTarget)) {
			SetIsKeyboardFocusedRow(keyboardFocusedElement, false);
		}

		keyboardFocusedElement = row.VisualTarget;
		SetIsKeyboardFocusedRow(row.VisualTarget, true);

		if (row.IsGroup) {
			keyboardFocusedGroupName = row.GroupName;
			keyboardFocusedTagText = null;
		} else {
			keyboardFocusedGroupName = row.GroupName;
			keyboardFocusedTagText = row.TagItem?.Text;
		}

		if (bringIntoView) {
			ScrollViewer? sv = LeftHandNavigationHelper.FindFirstVisibleDescendant<ScrollViewer>(TagsListBox);
			FrameworkElement scrollTarget = row.IsGroup
				? (row.HeaderButton ?? (FrameworkElement)row.Expander)
				: (FrameworkElement)row.ListBoxItem!;
			LeftHandNavigationHelper.BringElementIntoView(scrollTarget, sv, padding: 24.0);
		}
	}

	private List<VisualTagNavRow> CollectVisibleNavRows() {
		List<VisualTagNavRow> rows = [];
		List<Expander> expanders = [];
		CollectExpanders(TagsListBox, expanders);

		for (int g = 0; g < expanders.Count; g++) {
			Expander expander = expanders[g];
			if (!expander.IsVisible) {
				continue;
			}

			FrameworkElement? headerButton = expander.Template?.FindName("HeaderButton", expander) as FrameworkElement;
			string groupName = (expander.DataContext as CollectionViewGroup)?.Name?.ToString() ?? g.ToString();
			int groupRowIndex = rows.Count;
			rows.Add(new VisualTagNavRow(
				IsGroup: true,
				Expander: expander,
				HeaderButton: headerButton,
				ListBoxItem: null,
				TagItem: null,
				GroupName: groupName,
				ParentGroupRowIndex: -1));

			if (expander.IsExpanded) {
				List<ListBoxItem> tagContainers = [];
				CollectListBoxItems(expander, tagContainers);
				foreach (ListBoxItem lbi in tagContainers) {
					if (!lbi.IsVisible || lbi.DataContext is not TagListItem tagItem) {
						continue;
					}
					rows.Add(new VisualTagNavRow(
						IsGroup: false,
						Expander: expander,
						HeaderButton: headerButton,
						ListBoxItem: lbi,
						TagItem: tagItem,
						GroupName: groupName,
						ParentGroupRowIndex: groupRowIndex));
				}
			}
		}

		return rows;
	}

	private static TagNavEntry[] BuildNavEntries(List<VisualTagNavRow> rows) {
		TagNavEntry[] entries = new TagNavEntry[rows.Count];
		for (int i = 0; i < rows.Count; i++) {
			VisualTagNavRow r = rows[i];
			entries[i] = new TagNavEntry(
				IsGroup: r.IsGroup,
				IsExpanded: r.Expander.IsExpanded,
				ParentGroupRowIndex: r.ParentGroupRowIndex);
		}
		return entries;
	}

	private static void CollectExpanders(DependencyObject root, List<Expander> result) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is Expander exp) {
				result.Add(exp);
				continue;
			}
			CollectExpanders(child, result);
		}
	}

	private static void CollectListBoxItems(DependencyObject root, List<ListBoxItem> result) {
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = VisualTreeHelper.GetChild(root, i);
			if (child is ListBoxItem lbi) {
				result.Add(lbi);
				continue;
			}
			CollectListBoxItems(child, result);
		}
	}

	private sealed record VisualTagNavRow(
		bool IsGroup,
		Expander Expander,
		FrameworkElement? HeaderButton,
		ListBoxItem? ListBoxItem,
		TagListItem? TagItem,
		string GroupName,
		int ParentGroupRowIndex
	) {
		public DependencyObject VisualTarget => IsGroup ? Expander : ListBoxItem!;
	}

	private void OnSearchTag(TagListItem? item) {
		if (item == null) {
			return;
		}

		if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) {
			SearchTags(MergeWithCurrentTags(item.Text));
		} else {
			SearchTags([item.Text]);
		}
	}

	private void SearchWithTagIncludeCurrent_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			SearchTags(MergeWithCurrentTags(item.Text));
		}
	}

	private void SearchWithTagNew_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			SearchTags([item.Text]);
		}
	}

	private void SearchWithoutTagIncludeCurrent_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			SearchTags(MergeWithoutCurrentTags(item.Text));
		}
	}

	private void SearchWithoutTagNew_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			SearchTags([$"-{item.Text}"]);
		}
	}

	private void TagItemContextMenu_Opened(object sender, RoutedEventArgs e) {
		if (sender is not ContextMenu menu) {
			return;
		}

		TagListItem? item = (menu.PlacementTarget as FrameworkElement)?.DataContext as TagListItem;
		if (item == null) {
			return;
		}

		TagListsService service = TagListsService.Get(GetModuleType());
		bool isBlocked = service.ContainsBlockTag(item.Text);
		bool isHighlighted = service.ContainsHighlightTag(item.Text);
		bool isFollowed = service.ContainsFollowTag(item.Text);
		bool isSubscribed = SubscriptionService.Get(GetModuleType()).IsSubscribedTag(item.Text);

		LocalizationService loc = LocalizationService.Instance;
		foreach (MenuItem menuItem in menu.Items.OfType<MenuItem>()) {
			switch (menuItem.Tag as string) {
				case "Block":
					menuItem.Header = loc.GetString(isBlocked ? LocKeys.E621_TagsList_RemoveFromBlock : LocKeys.E621_TagsList_AddToBlock);
					break;
				case "Highlight":
					menuItem.Header = loc.GetString(isHighlighted ? LocKeys.E621_TagsList_RemoveHighlight : LocKeys.E621_TagsList_AddHighlightRule);
					break;
				case "Follow":
					menuItem.Header = loc.GetString(isFollowed ? LocKeys.E621_TagsList_UnfollowTag : LocKeys.E621_TagsList_FollowTag);
					break;
				case "Subscribe":
					menuItem.Header = loc.GetString(isSubscribed ? LocKeys.E621_TagsList_UnsubscribeTag : LocKeys.E621_TagsList_SubscribeTag);
					break;
			}
		}
	}

	private void BlockTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			TagListsService service = TagListsService.Get(GetModuleType());
			LocalizationService loc = LocalizationService.Instance;
			if (service.ContainsBlockTag(item.Text)) {
				service.RemoveBlockTag(item.Text);
				GetMainViewModel()?.ShowToast(loc.Format(LocKeys.E621_TagsList_UnblockedToast, item.Text));
			} else {
				service.AddBlockTag(item.Text);
				GetMainViewModel()?.ShowToast(loc.Format(LocKeys.E621_TagsList_BlockedToast, item.Text));
			}
		}
	}

	private void HighlightTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			TagListsService service = TagListsService.Get(GetModuleType());
			LocalizationService loc = LocalizationService.Instance;
			if (service.ContainsHighlightTag(item.Text)) {
				service.RemoveHighlightTag(item.Text);
				GetMainViewModel()?.ShowToast(loc.Format(LocKeys.E621_TagsList_RemovedHighlightToast, item.Text));
			} else {
				service.AddHighlightTag(item.Text);
				GetMainViewModel()?.ShowToast(loc.Format(LocKeys.E621_TagsList_HighlightedToast, item.Text));
			}
		}
	}

	private void BookmarkTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			GetMainViewModel()?.AddBookmarkFromTags([item.Text]);
		}
	}

	private void FollowTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			TagListsService service = TagListsService.Get(GetModuleType());
			LocalizationService loc = LocalizationService.Instance;
			if (service.ContainsFollowTag(item.Text)) {
				service.RemoveFollowTag(item.Text);
				GetMainViewModel()?.ShowToast(loc.Format(LocKeys.E621_TagsList_UnfollowedToast, item.Text));
			} else {
				service.AddFollowTag(item.Text);
				GetMainViewModel()?.ShowToast(loc.Format(LocKeys.E621_TagsList_FollowedToast, item.Text));
			}
		}
	}

	private void SubscribeTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			ModuleType mod = GetModuleType();
			SubscriptionService subService = SubscriptionService.Get(mod);
			LocalizationService loc = LocalizationService.Instance;
			(SubscriptionItemState? created, bool added) = subService.ToggleTagSubscription(item.Text);
			GetMainViewModel()?.ShowToast(loc.Format(
				added ? LocKeys.E621_Subscriptions_SubscribedToastFormat : LocKeys.E621_Subscriptions_UnsubscribedToastFormat,
				item.Text));
			if (added && created != null) {
				_ = SubscriptionSyncService.Get(mod).CheckNowAsync(isManualUserTrigger: false, targetSubscriptionIds: [created.Id]);
			}
		}
	}

	private async void ShowWiki_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is not TagListItem item) {
			return;
		}

		wikiCts?.Cancel();
		CancellationTokenSource cts = new();
		wikiCts = cts;

		WikiDTextView.ModuleType = GetModuleType();
		WikiDTextView.MainViewModel = GetMainViewModel();
		WikiPopup.Title = item.Text.Replace('_', ' ');
		WikiPopup.Meta = string.Empty;
		WikiPopup.Body = string.Empty;
		WikiPopup.IsLoading = true;
		WikiPopup.IsOpen = true;

		try {
			E621API api = E621API.GetAPI(GetModuleType());
			E621Tag? tag = await api.GetE621TagAsync(item.Text, cts.Token);
			E621Wiki? wiki = await api.GetE621WikiAsync(item.Text, cts.Token);
			if (cts.IsCancellationRequested) {
				return;
			}

			WikiPopup.Meta = tag != null ? LocalizationService.Instance.Format(LocKeys.E621_TagsList_WikiPostCount, tag.PostCount) : string.Empty;
			string? body = wiki?.Body.NotBlankCheck();
			WikiPopup.Body = body ?? LocalizationService.Instance.GetString(LocKeys.E621_TagsList_WikiNotFound);
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!cts.IsCancellationRequested) {
				WikiPopup.Body = ex.Message;
			}
		} finally {
			if (!cts.IsCancellationRequested) {
				WikiPopup.IsLoading = false;
			}
		}
	}

	private void WikiDTextView_LinkNavigated(object? sender, DText.DTextLinkTarget e) {
		WikiPopup.IsOpen = false;
	}

	private void OpenTagInBrowser_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is not TagListItem item) {
			return;
		}

		ModuleType moduleType = GetModuleType();
		string url = $"https://{E621API.GetHost(moduleType)}/posts?tags={Uri.EscapeDataString(item.Text)}";
		url.OpenInBrowser();
	}

	private void SearchTagOnline_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			GetMainViewModel()?.SearchSubmit([item.Text]);
		}
	}

	private void SearchTags(string[] tags) {
		if (GetDetailViewModel()?.ParentViewModel is { IsDownloadsTab: true } localLibraryVm) {
			localLibraryVm.ApplyLocalLibraryTagFilter(tags);
			return;
		}
		GetMainViewModel()?.SearchSubmit(tags);
	}

	private string[] GetCurrentTabTags() {
		if (GetDetailViewModel()?.ParentViewModel is { IsDownloadsTab: true } localLibraryVm) {
			return TagMatcher.NormalizeExpressionTokens(localLibraryVm.LibrarySearchQuery);
		}
		return GetDetailViewModel()?.ParentViewModel?.TabItem.Tags ?? [];
	}

	private string[] MergeWithCurrentTags(string tag) {
		string[] current = GetCurrentTabTags();
		if (current.Length == 0) {
			return [tag];
		}

		List<string> tags = [.. current.Where(t => !string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)
			&& !string.Equals(t, $"-{tag}", StringComparison.OrdinalIgnoreCase))];
		tags.Add(tag);
		return [.. tags];
	}

	private string[] MergeWithoutCurrentTags(string tag) {
		string[] current = GetCurrentTabTags();
		string excluded = $"-{tag}";
		if (current.Length == 0) {
			return [excluded];
		}

		List<string> tags = [.. current.Where(t => !string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)
			&& !string.Equals(t, excluded, StringComparison.OrdinalIgnoreCase))];
		tags.Add(excluded);
		return [.. tags];
	}

	private ModuleType GetModuleType() => GetDetailViewModel()?.ParentViewModel?.ModuleType ?? ModuleType;

	private PostDetailViewModel? GetDetailViewModel() {
		if (DataContext is PostDetailViewModel detail) {
			return detail;
		}

		DependencyObject? current = this;
		while (current != null) {
			if (current is FrameworkElement { DataContext: PostDetailViewModel vm }) {
				return vm;
			}
			current = VisualTreeHelper.GetParent(current);
		}
		return null;
	}

	private E621MainViewModel? GetMainViewModel() {
		PostDetailViewModel? detail = GetDetailViewModel();
		return detail?.ParentViewModel?.TabItem.ParentViewModel;
	}

	private static TagListItem? GetContextTag(object sender) {
		if (sender is not MenuItem menuItem) {
			return null;
		}
		if (menuItem.DataContext is TagListItem item) {
			return item;
		}
		if (FindContextMenu(menuItem) is { PlacementTarget: FrameworkElement target }
			&& target.DataContext is TagListItem placementItem) {
			return placementItem;
		}
		return null;
	}

	private static CollectionViewGroup? GetContextGroup(object sender) {
		if (sender is not MenuItem menuItem) {
			return null;
		}
		if (menuItem.DataContext is CollectionViewGroup group) {
			return group;
		}
		if (FindContextMenu(menuItem) is { PlacementTarget: FrameworkElement target }) {
			return target.DataContext as CollectionViewGroup;
		}
		return null;
	}

	private static ContextMenu? FindContextMenu(DependencyObject? current) {
		while (current != null) {
			if (current is ContextMenu contextMenu) {
				return contextMenu;
			}
			current = LogicalTreeHelper.GetParent(current) ?? VisualTreeHelper.GetParent(current);
		}
		return null;
	}

}

public class TagListItem(E621TagCategory category, string text) : BindableBase {
	private const int MaxVisibleBadges = 3;

	public E621TagCategory Category { get; } = category;
	public string Text { get; } = text;

	public ObservableCollection<HighlightBadge> HighlightBadges { get; } = [];

	public int ExtraHighlightCount {
		get => GetProperty(() => ExtraHighlightCount);
		private set => SetProperty(() => ExtraHighlightCount, value);
	}

	public string ExtraHighlightToolTip {
		get => GetProperty(() => ExtraHighlightToolTip);
		private set => SetProperty(() => ExtraHighlightToolTip, value);
	}

	public bool IsBlocked {
		get => GetProperty(() => IsBlocked);
		private set => SetProperty(() => IsBlocked, value);
	}

	public string BlockHint {
		get => GetProperty(() => BlockHint);
		private set => SetProperty(() => BlockHint, value);
	}

	public bool IsSubscribed {
		get => GetProperty(() => IsSubscribed);
		private set => SetProperty(() => IsSubscribed, value);
	}

	public void ApplyAppearance(IReadOnlyList<HighlightBadge>? badges, IReadOnlyList<string>? blockLines, bool isSubscribed = false) {
		IsSubscribed = isSubscribed;
		HighlightBadges.Clear();
		if (badges is { Count: > 0 }) {
			int take = Math.Min(MaxVisibleBadges, badges.Count);
			for (int i = 0; i < take; i++) {
				HighlightBadges.Add(badges[i]);
			}

			ExtraHighlightCount = Math.Max(0, badges.Count - take);
			ExtraHighlightToolTip = ExtraHighlightCount > 0
				? string.Join(", ", badges.Skip(take).Select(b => b.Name))
				: string.Empty;
		} else {
			ExtraHighlightCount = 0;
			ExtraHighlightToolTip = string.Empty;
		}

		if (blockLines is { Count: > 0 }) {
			IsBlocked = true;
			BlockHint = LocalizationService.Instance.Format(LocKeys.E621_TagsList_BlockedByFormat, string.Join(" · ", blockLines));
		} else {
			IsBlocked = false;
			BlockHint = string.Empty;
		}
	}

	public void Raise() => RaisePropertyChanged(() => Category);
}

public class WikiPopupViewModel : BindableBase {
	public bool IsOpen {
		get => GetProperty(() => IsOpen);
		set => SetProperty(() => IsOpen, value);
	}

	public bool IsLoading {
		get => GetProperty(() => IsLoading);
		set => SetProperty(() => IsLoading, value);
	}

	public string Title {
		get => GetProperty(() => Title);
		set => SetProperty(() => Title, value);
	}

	public string Meta {
		get => GetProperty(() => Meta);
		set => SetProperty(() => Meta, value);
	}

	public string Body {
		get => GetProperty(() => Body);
		set => SetProperty(() => Body, value);
	}
}

internal readonly record struct TagNavEntry(bool IsGroup, bool IsExpanded, int ParentGroupRowIndex);

internal enum TagNavTransitionKind {
	None,
	MoveToIndex,
	CollapseGroup,
	ExpandGroup,
}

internal readonly record struct TagNavTransition(TagNavTransitionKind Kind, int TargetIndex = -1);

internal static class TagListCursorHelper {
	public static int StepVertical(IReadOnlyList<TagNavEntry> entries, int currentIndex, int delta) {
		if (entries.Count == 0) {
			return -1;
		}
		if (currentIndex < 0 || currentIndex >= entries.Count) {
			return delta >= 0 ? 0 : entries.Count - 1;
		}
		return Math.Clamp(currentIndex + delta, 0, entries.Count - 1);
	}

	public static TagNavTransition StepLeft(IReadOnlyList<TagNavEntry> entries, int currentIndex) {
		if (currentIndex < 0 || currentIndex >= entries.Count) {
			return new TagNavTransition(TagNavTransitionKind.None);
		}

		TagNavEntry current = entries[currentIndex];
		if (!current.IsGroup) {
			if (current.ParentGroupRowIndex >= 0 && current.ParentGroupRowIndex < entries.Count) {
				return new TagNavTransition(TagNavTransitionKind.MoveToIndex, current.ParentGroupRowIndex);
			}
			return new TagNavTransition(TagNavTransitionKind.None);
		}

		if (current.IsExpanded) {
			return new TagNavTransition(TagNavTransitionKind.CollapseGroup, currentIndex);
		}

		return new TagNavTransition(TagNavTransitionKind.None);
	}

	public static TagNavTransition StepRight(IReadOnlyList<TagNavEntry> entries, int currentIndex) {
		if (currentIndex < 0 || currentIndex >= entries.Count) {
			return new TagNavTransition(TagNavTransitionKind.None);
		}

		TagNavEntry current = entries[currentIndex];
		if (!current.IsGroup) {
			return new TagNavTransition(TagNavTransitionKind.None);
		}

		if (!current.IsExpanded) {
			return new TagNavTransition(TagNavTransitionKind.ExpandGroup, currentIndex);
		}

		int nextIdx = currentIndex + 1;
		if (nextIdx < entries.Count && !entries[nextIdx].IsGroup && entries[nextIdx].ParentGroupRowIndex == currentIndex) {
			return new TagNavTransition(TagNavTransitionKind.MoveToIndex, nextIdx);
		}

		return new TagNavTransition(TagNavTransitionKind.None);
	}
}
