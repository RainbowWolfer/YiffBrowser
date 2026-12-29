using RW.Base.WPF.Extensions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views.Subs;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostsView : UserControl, IPostTabContent {
	private readonly PostsViewModel viewModel;

	public PostsView(PostTabItem postTabItem) {
		InitializeComponent();

		viewModel = IoC.Resolve<PostsViewModel>()!;
		DataContext = viewModel;
		viewModel.Initialize(postTabItem);

		Pagination.OpenPageInNewTabRequested += OnPaginationOpenPageInNewTabRequested;
		PostsListBox.NearBottomScrolled += OnPostsListBoxNearBottomScrolled;
		IsVisibleChanged += OnPostsViewIsVisibleChanged;
	}

	public void Dispose() {
		IsVisibleChanged -= OnPostsViewIsVisibleChanged;
		HideTransientPopups();
		PostsListBox.NearBottomScrolled -= OnPostsListBoxNearBottomScrolled;
		Pagination.OpenPageInNewTabRequested -= OnPaginationOpenPageInNewTabRequested;
		VideoDisplayer.ReleaseIn(this);
		PostDetailView.DisposeIn(this);
		viewModel.Dispose();
	}

	private void OnPostsViewIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (!IsVisible) {
			HideTransientPopups();
		}
	}

	private void HideTransientPopups() {
		if (QuickFilterPopup is { IsOpen: true }) {
			QuickFilterPopup.Hide();
		}
		if (PageStatsPopup is { IsOpen: true }) {
			PageStatsPopup.Hide();
		}
		if (ViewConfigPopup is { IsOpen: true }) {
			ViewConfigPopup.Hide();
		}
		if (PaginationPopup is { IsOpen: true }) {
			PaginationPopup.Hide();
		}
	}

	private void OnPostsListBoxNearBottomScrolled(object? sender, EventArgs e) =>
		viewModel.OnNearBottomScrolled();

	private void OnPaginationOpenPageInNewTabRequested(int page, bool activate) =>
		viewModel.OpenSpecificPageInNewTab(page, activate);

	private void PaginationButtonPopup_Closed(object? sender, EventArgs e) {
		_ = Dispatcher.BeginInvoke(() => {
			if (!ShortcutInputGuard.IsLiveInputElement(Keyboard.FocusedElement as DependencyObject)) {
				YiffBrowser.BaseFramework.Controls.WindowBase.RestoreWindowKeyboardFocus(
					Window.GetWindow(this),
					reclaimFromOwnedWindow: true);
			}
			if (!viewModel.CurrentHasPost
				&& !ShortcutInputGuard.IsTextInputElement(Keyboard.FocusedElement as DependencyObject)
				&& LeftHandNavigationHelper.FindOpenContextMenu() == null) {
				PostsListBox.EnsureKeyboardCursor(bringIntoView: false, focusContainer: true);
			}
		}, DispatcherPriority.Input);
	}

	private void PageStatsPopup_Opened(object? sender, EventArgs e) {
		if (PageStatsPopup?.Child is FrameworkElement child && PageStatsButton != null) {
			child.UpdateLayout();
			if (child.ActualWidth > PageStatsButton.ActualWidth) {
				PageStatsPopup.HorizontalOffset = PageStatsButton.ActualWidth - child.ActualWidth;
			} else {
				PageStatsPopup.HorizontalOffset = 0;
			}
		}
	}

	private void QuickFilterPopup_Opened(object? sender, EventArgs e) {
		if (QuickFilterPopup?.Child is FrameworkElement child && QuickFilterButton != null) {
			child.UpdateLayout();
			if (child.ActualWidth > QuickFilterButton.ActualWidth) {
				QuickFilterPopup.HorizontalOffset = QuickFilterButton.ActualWidth - child.ActualWidth;
			} else {
				QuickFilterPopup.HorizontalOffset = 0;
			}
		}
		_ = Dispatcher.BeginInvoke(() => {
			if (QuickFilterSearchBox != null && QuickFilterPopup?.IsOpen == true) {
				QuickFilterSearchBox.Focus();
				Keyboard.Focus(QuickFilterSearchBox);
				QuickFilterSearchBox.SelectAll();
			}
		}, DispatcherPriority.Input);
	}

	private void QuickFilterPopup_Closed(object? sender, EventArgs e) => PaginationButtonPopup_Closed(sender, e);

	private void QuickFilterButton_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (viewModel.HasActiveQuickFilter) {
			viewModel.ClearQuickFilterCommand.Execute(null);
			e.Handled = true;
		}
	}

	private void QuickFilterSearchBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Escape && QuickFilterPopup?.IsOpen == true) {
			QuickFilterPopup.Hide();
			e.Handled = true;
		}
	}

	internal bool OpenQuickFilterPopup() {
		if (QuickFilterPopup == null) {
			return false;
		}
		QuickFilterPopup.Show();
		return true;
	}

	internal bool CloseQuickFilterPopup() {
		if (QuickFilterPopup is { IsOpen: true } popup) {
			popup.Hide();
			return true;
		}
		return false;
	}

	private void PreviousPageButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanGoLeft) {
			e.Handled = true;
		}
	}

	private void PreviousPageButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanGoLeft) {
			e.Handled = true;
			viewModel.OpenPreviousPageInNewTab(activate: false);
		}
	}

	private void CurrentPageButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			e.Handled = true;
		}
	}

	private void CurrentPageButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			e.Handled = true;
			viewModel.OpenCurrentPageInNewTab(activate: false);
		}
	}

	private void NextPageButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanGoRight) {
			e.Handled = true;
		}
	}

	private void NextPageButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanGoRight) {
			e.Handled = true;
			viewModel.OpenNextPageInNewTab(activate: false);
		}
	}

	private void JumpPageButton_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanJumpPage) {
			e.Handled = true;
		}
	}

	private void JumpPageButton_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && viewModel.CanJumpPage) {
			e.Handled = true;
			viewModel.OpenJumpPageInNewTab(activate: false);
		}
	}

	private void JumpPageButton_ContextMenuOpening(object sender, ContextMenuEventArgs e) {
		e.Handled = true;
		if (viewModel.CanJumpPage) {
			OpenJumpPageContextMenu(sender as FrameworkElement, fromMousePoint: false);
		}
	}

	private void JumpPageButton_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (!viewModel.CanJumpPage) {
			return;
		}

		e.Handled = true;
		OpenJumpPageContextMenu(sender as FrameworkElement, fromMousePoint: true);
	}

	private void OpenJumpPageContextMenu(FrameworkElement? target, bool fromMousePoint) {
		int targetPage = Math.Max(1, viewModel.PaginationInputPage);
		ContextMenu menu = new();
		if (Application.Current?.TryFindResource("ContextMenu.Custom") is Style customStyle) {
			menu.Style = customStyle;
		}

		LocalizationService loc = LocalizationService.Instance;
		MenuItem openForeground = new() { Header = loc.Format(LocKeys.E621_Posts_OpenPageInNewTab, targetPage) };
		YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(openForeground, RW.Icons.IconNameEnum.Open_Regular);
		openForeground.Click += (_, _) => viewModel.OpenSpecificPageInNewTab(targetPage, activate: true);

		MenuItem openBackground = new() { Header = loc.Format(LocKeys.E621_Posts_OpenPageInBackgroundTab, targetPage) };
		YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(openBackground, RW.Icons.IconNameEnum.TabAdd_Regular);
		openBackground.Click += (_, _) => viewModel.OpenSpecificPageInNewTab(targetPage, activate: false);

		menu.Items.Add(openForeground);
		menu.Items.Add(openBackground);
		if (fromMousePoint || target == null) {
			menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
		} else {
			menu.PlacementTarget = target;
			menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
		}
		menu.IsOpen = true;
	}

	private PostCardControl? middlePressedCard;

	private void PostCardItem_PreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && sender is PostCardListBoxItem { DataContext: PostCardControl card }) {
			middlePressedCard = card;
			e.Handled = true;
		}
	}

	private void PostCardItem_PreviewMouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			PostCardControl? pressed = middlePressedCard;
			middlePressedCard = null;
			if (pressed != null && sender is PostCardListBoxItem { DataContext: PostCardControl card } && ReferenceEquals(pressed, card)) {
				e.Handled = true;
				viewModel.OpenPostInNewTab(card.Post, activate: false);
			}
		}
	}

	private PostCardListBoxItem? activeDropIndicatorItem;

	private void ClearActiveDropIndicator() {
		if (activeDropIndicatorItem != null) {
			activeDropIndicatorItem.IsDropBefore = false;
			activeDropIndicatorItem.IsDropAfter = false;
			activeDropIndicatorItem = null;
		}
	}

	private void SetActiveDropIndicator(PostCardListBoxItem item, bool insertBefore) {
		if (activeDropIndicatorItem != null && !ReferenceEquals(activeDropIndicatorItem, item)) {
			activeDropIndicatorItem.IsDropBefore = false;
			activeDropIndicatorItem.IsDropAfter = false;
		}
		activeDropIndicatorItem = item;
		item.IsDropBefore = insertBefore;
		item.IsDropAfter = !insertBefore;
	}

	private void PostCardItem_DragThresholdExceeded(object sender, MouseEventArgs e) {
		if (e.LeftButton != MouseButtonState.Pressed
			|| e.StylusDevice != null
			|| sender is not PostCardListBoxItem { DataContext: PostCardControl card } item) {
			return;
		}

		List<E621Post> targets = viewModel.ResolveCardActionTargets(card);
		CollectionReorderDragPayload? reorderPayload = viewModel.CanReorderCollectionCards && viewModel.TabItem?.CollectionId is { Length: > 0 } colId
			? new CollectionReorderDragPayload(colId, viewModel.ModuleType, targets.Select(p => p.ID).Where(id => id > 0).Distinct().ToArray())
			: null;

		try {
			PostFileDragHelper.TryBeginDrag(
				item,
				targets,
				viewModel.ModuleType,
				msg => viewModel.TabItem?.ParentViewModel.ShowToast(msg),
				collectionReorderPayload: reorderPayload);
		} finally {
			ClearActiveDropIndicator();
		}
	}

	private bool TryExtractMatchingReorderPayload(DragEventArgs e, out CollectionReorderDragPayload payload) {
		payload = default;
		if (!viewModel.CanReorderCollectionCards
			|| viewModel.TabItem?.CollectionId is not { Length: > 0 } currentColId
			|| !e.Data.GetDataPresent(PostFileDragHelper.CollectionReorderDataFormat)
			|| e.Data.GetData(PostFileDragHelper.CollectionReorderDataFormat) is not CollectionReorderDragPayload candidate
			|| candidate.ModuleType != viewModel.ModuleType
			|| !string.Equals(candidate.CollectionId, currentColId, StringComparison.Ordinal)
			|| candidate.PostIds is not { Length: > 0 }) {
			return false;
		}

		payload = candidate;
		return true;
	}

	private void PostCardItem_PreviewDragOver(object sender, DragEventArgs e) {
		if (sender is not PostCardListBoxItem { DataContext: PostCardControl targetCard } item
			|| !TryExtractMatchingReorderPayload(e, out CollectionReorderDragPayload payload)) {
			ClearActiveDropIndicator();
			e.Effects = DragDropEffects.None;
			e.Handled = true;
			return;
		}

		if (payload.PostIds.Contains(targetCard.Post.ID)) {
			ClearActiveDropIndicator();
			e.Effects = DragDropEffects.Move;
			e.Handled = true;
			return;
		}

		bool insertBefore = e.GetPosition(item).X < item.ActualWidth * 0.5;
		SetActiveDropIndicator(item, insertBefore);
		e.Effects = DragDropEffects.Move;
		e.Handled = true;
	}

	private void PostCardItem_DragLeave(object sender, DragEventArgs e) {
		if (sender is PostCardListBoxItem item && ReferenceEquals(activeDropIndicatorItem, item)) {
			ClearActiveDropIndicator();
		}
	}

	private void PostCardItem_Drop(object sender, DragEventArgs e) {
		try {
			if (sender is not PostCardListBoxItem { DataContext: PostCardControl targetCard } item
				|| !TryExtractMatchingReorderPayload(e, out CollectionReorderDragPayload payload)) {
				return;
			}

			e.Handled = true;
			if (payload.PostIds.Contains(targetCard.Post.ID)) {
				return;
			}

			bool insertBefore = e.GetPosition(item).X < item.ActualWidth * 0.5;
			_ = viewModel.ReorderCollectionPosts(payload.PostIds, targetCard.Post.ID, insertBefore);
		} finally {
			ClearActiveDropIndicator();
		}
	}

	private void PostCardItem_ContextMenuOpening(object sender, ContextMenuEventArgs e) {
		if (sender is not PostCardListBoxItem { DataContext: PostCardControl card, ContextMenu: { } menu }) {
			return;
		}

		MenuItem? addMenu = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Tag, "AddToCollectionMenu"));
		if (addMenu != null) {
			PopulateAddToCollectionSubmenu(addMenu, card);
		}

		MenuItem? moveMenu = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Tag, "MoveToCollectionMenu"));
		if (moveMenu != null && viewModel.IsLocalCollectionTab) {
			PopulateMoveToCollectionSubmenu(moveMenu, card);
		}

		MenuItem? exemptItem = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Tag, "ExemptPostMenuItem"));
		MenuItem? hideItem = menu.Items.OfType<MenuItem>().FirstOrDefault(m => Equals(m.Tag, "HidePostMenuItem"));
		if (exemptItem != null || hideItem != null) {
			List<E621Post> targets = viewModel.ResolveCardActionTargets(card);
			LocalizationService loc = LocalizationService.Instance;

			if (exemptItem != null) {
				ExemptPostsService exemptSvc = ExemptPostsService.Get(viewModel.ModuleType);
				bool allExempt = targets.Count > 0 && targets.All(p => exemptSvc.IsExempt(p.ID));
				if (targets.Count > 1) {
					exemptItem.Header = loc.Format(
						allExempt ? LocKeys.E621_Posts_UnexemptSelectedPosts : LocKeys.E621_Posts_ExemptSelectedPosts,
						targets.Count);
				} else {
					exemptItem.Header = loc.GetString(allExempt ? LocKeys.E621_Posts_UnexemptPost : LocKeys.E621_Posts_ExemptPost);
				}
				YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(
					exemptItem,
					allExempt ? RW.Icons.IconNameEnum.SubtractCircle_Regular : RW.Icons.IconNameEnum.CheckmarkCircle_Regular);
			}

			if (hideItem != null) {
				HiddenPostsService hiddenSvc = HiddenPostsService.Get(viewModel.ModuleType);
				bool allHidden = targets.Count > 0 && targets.All(p => hiddenSvc.IsHidden(p.ID));
				if (targets.Count > 1) {
					hideItem.Header = loc.Format(
						allHidden ? LocKeys.E621_Posts_UnhideSelectedPosts : LocKeys.E621_Posts_HideSelectedPosts,
						targets.Count);
				} else {
					hideItem.Header = loc.GetString(allHidden ? LocKeys.E621_Posts_UnhidePost : LocKeys.E621_Posts_HidePost);
				}
				YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(
					hideItem,
					allHidden ? RW.Icons.IconNameEnum.EyeOpen : RW.Icons.IconNameEnum.Block);
			}
		}
	}

	private void PopulateAddToCollectionSubmenu(MenuItem addMenu, PostCardControl card) {
		addMenu.Items.Clear();
		List<E621Post> targetPosts = viewModel.ResolveCardActionTargets(card);
		bool multi = targetPosts.Count > 1;
		LocalizationService loc = LocalizationService.Instance;
		addMenu.Header = multi
			? loc.Format(LocKeys.E621_Posts_AddSelectedToCollection, targetPosts.Count)
			: loc.GetString(LocKeys.E621_Posts_AddToCollection);

		LocalCollectionService service = LocalCollectionService.Get(viewModel.ModuleType);
		IReadOnlyList<LocalCollection> collections = service.GetAll();

		if (collections.Count == 0) {
			MenuItem emptyHint = new() {
				Header = loc.GetString(LocKeys.E621_Posts_NoCollectionsYet),
				IsEnabled = false,
			};
			addMenu.Items.Add(emptyHint);
		} else {
			foreach (LocalCollection col in collections) {
				bool allPresent = targetPosts.All(p => col.PostIds.Contains(p.ID));
				MenuItem item = new() {
					Header = $"{col.Name} ({col.PostCount})",
				};
				YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(
					item,
					allPresent ? RW.Icons.IconNameEnum.Checkmark_Regular : RW.Icons.IconNameEnum.Bookmark_Regular);
				string colId = col.Id;
				item.Click += (_, _) => viewModel.AddPostsToCollection(targetPosts, colId);
				addMenu.Items.Add(item);
			}
		}

		addMenu.Items.Add(new Separator());
		MenuItem createNew = new() {
			Header = loc.GetString(LocKeys.E621_Posts_NewCollectionEllipsis),
		};
		YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(createNew, RW.Icons.IconNameEnum.Add_Regular);
		createNew.Click += (_, _) => PromptCreateCollectionAndAdd(targetPosts);
		addMenu.Items.Add(createNew);
	}

	private void PromptCreateCollectionAndAdd(IReadOnlyList<E621Post> posts) {
		string? name = PromptForCollectionName(LocalizationService.Instance.GetString(LocKeys.E621_Collections_NewCollectionTitle), string.Empty);
		if (!string.IsNullOrWhiteSpace(name)) {
			viewModel.CreateCollectionWithPosts(posts, name);
		}
	}

	private void PopulateMoveToCollectionSubmenu(MenuItem moveMenu, PostCardControl card) {
		moveMenu.Items.Clear();
		List<E621Post> targetPosts = viewModel.ResolveCardActionTargets(card);
		bool multi = targetPosts.Count > 1;
		LocalizationService loc = LocalizationService.Instance;
		moveMenu.Header = multi
			? loc.Format(LocKeys.E621_Posts_MoveSelectedToCollection, targetPosts.Count)
			: loc.GetString(LocKeys.E621_Posts_MoveToCollection);

		string? currentColId = viewModel.TabItem?.CollectionId;
		LocalCollectionService service = LocalCollectionService.Get(viewModel.ModuleType);
		IReadOnlyList<LocalCollection> otherCollections = service.GetAll()
			.Where(c => !string.Equals(c.Id, currentColId, StringComparison.Ordinal))
			.ToList();

		if (otherCollections.Count == 0) {
			MenuItem emptyHint = new() {
				Header = loc.GetString(LocKeys.E621_Posts_NoOtherCollectionsYet),
				IsEnabled = false,
			};
			moveMenu.Items.Add(emptyHint);
		} else {
			foreach (LocalCollection col in otherCollections) {
				MenuItem item = new() {
					Header = $"{col.Name} ({col.PostCount})",
				};
				YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(item, RW.Icons.IconNameEnum.FolderArrowRight_Regular);
				string colId = col.Id;
				item.Click += (_, _) => viewModel.MovePostsToCollection(targetPosts, colId);
				moveMenu.Items.Add(item);
			}
		}

		moveMenu.Items.Add(new Separator());
		MenuItem createNew = new() {
			Header = loc.GetString(LocKeys.E621_Posts_NewCollectionEllipsis),
		};
		YiffBrowser.BaseFramework.Extensions.IconExtension.SetIcon(createNew, RW.Icons.IconNameEnum.Add_Regular);
		createNew.Click += (_, _) => PromptCreateCollectionAndMove(targetPosts);
		moveMenu.Items.Add(createNew);
	}

	private void PromptCreateCollectionAndMove(IReadOnlyList<E621Post> posts) {
		string? name = PromptForCollectionName(LocalizationService.Instance.GetString(LocKeys.E621_Collections_NewCollectionTitle), string.Empty);
		if (!string.IsNullOrWhiteSpace(name)) {
			viewModel.MovePostsToNewCollection(posts, name);
		}
	}

	internal string? PromptForCollectionName(string title, string initialValue) {
		Window? owner = Window.GetWindow(this);
		return LocalCollectionDialogs.PromptName(owner, title, initialValue);
	}

	private void SavePinnedAsCollection_Click(object sender, RoutedEventArgs e) {
		LocalizationService loc = LocalizationService.Instance;
		string defaultName = viewModel.TabItem?.Title ?? loc.GetString(LocKeys.E621_Collections_NewCollectionTitle);
		string? name = PromptForCollectionName(loc.GetString(LocKeys.E621_Collections_SaveAsLocalCollectionTitle), defaultName);
		if (!string.IsNullOrWhiteSpace(name)) {
			viewModel.SavePinnedTabAsCollection(name);
		}
	}

	internal PostsViewModel ViewModel => viewModel;
	internal PostCardListBox ListBox => PostsListBox;

	public int CurrentPage => viewModel.CurrentPage;

	public void RefreshPosts() {
		if (viewModel.RefreshCommand.CanExecute(null)) {
			viewModel.RefreshCommand.Execute(null);
		}
	}

	public TabSessionState CaptureSessionState(PostTabItem tabItem) => viewModel.CaptureSessionState(tabItem, this);

	public string? TryGetPageCursor(int page) => viewModel.TryGetPageCursor(page);

	private void ListBoxItem_RequestBringIntoView(object sender, RequestBringIntoViewEventArgs e) {
		//e.Handled = true;
	}

	private void TextBlock_DragLeave(object sender, DragEventArgs e) {

	}
}
