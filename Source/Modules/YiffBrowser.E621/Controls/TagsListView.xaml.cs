using DevExpress.Mvvm;
using HandyControl.Data;
using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Controls;

public partial class TagsListView : UserControl {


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
	private CancellationTokenSource? wikiCts;

	public TagsListView() {
		SearchTagCommand = new DelegateCommand<TagListItem>(OnSearchTag);
		InitializeComponent();

		CollectionViewSource.Source = Items;
		CollectionViewSource.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TagListItem.Category)));
		TagsListBox.ItemsSource = CollectionViewSource.View;

		TagsSearchBar.SearchStarted += TagsSearchBar_SearchStarted;
		TagsSearchBar.TextChanged += TagsSearchBar_TextChanged;
		TagsListBox.SelectionChanged += TagsListBox_SelectionChanged;

		if (!ViewHelper.IsInDesignerMode) {
			Loaded += TagsListView_Loaded;
			Unloaded += TagsListView_Unloaded;
		}
	}

	private void TagsListView_Loaded(object sender, RoutedEventArgs e) {
		subscriptionToken ??= IoC.EventAggregator.GetEvent<ThemeChangedEvent>().Subscribe(OnThemeChanged);
		SubscribeTagLists();
		ApplyTagListAppearance();
	}

	private void TagsListView_Unloaded(object sender, RoutedEventArgs e) {
		if (wikiCts is { } oldCts) {
			wikiCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		if (subscriptionToken != null) {
			IoC.EventAggregator.GetEvent<ThemeChangedEvent>().Unsubscribe(subscriptionToken);
			subscriptionToken = null;
		}
		UnsubscribeTagLists();
	}

	private void SubscribeTagLists() {
		TagListsService service = TagListsService.Get(GetModuleType());
		if (ReferenceEquals(subscribedTagLists, service)) {
			return;
		}

		UnsubscribeTagLists();
		subscribedTagLists = service;
		subscribedTagLists.Changed += OnTagListsChanged;
	}

	private void UnsubscribeTagLists() {
		if (subscribedTagLists != null) {
			subscribedTagLists.Changed -= OnTagListsChanged;
			subscribedTagLists = null;
		}
	}

	private void OnTagListsChanged(object? sender, EventArgs e) => ApplyTagListAppearance();

	private void OnThemeChanged(ThemeChangedEventArgs args) {
		foreach (TagListItem item in Items) {
			item.Raise();
		}
	}

	private void TagsSearchBar_SearchStarted(object? sender, FunctionEventArgs<string> e) => UpdateSearchCondition();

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

	}

	public void ClearSearchTags() {
		TagsSearchBar.Text = string.Empty;
		UpdateSearchCondition();
	}

	private void Update() {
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
	}

	private void ApplyTagListAppearance() {
		if (ViewHelper.IsInDesignerMode || Items.Count == 0) {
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

		foreach (TagListItem item in Items) {
			highlightsByTag.TryGetValue(item.Text, out List<HighlightBadge>? badges);
			blockLinesByTag.TryGetValue(item.Text, out List<string>? blockLines);
			item.ApplyAppearance(badges, blockLines);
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

		foreach (MenuItem menuItem in menu.Items.OfType<MenuItem>()) {
			switch (menuItem.Tag as string) {
				case "Block":
					menuItem.Header = isBlocked ? "Remove from Block" : "Add to Block";
					break;
				case "Highlight":
					menuItem.Header = isHighlighted ? "Remove Highlight" : "Add Highlight Rule";
					break;
				case "Follow":
					menuItem.Header = isFollowed ? "Unfollow Tag" : "Follow Tag";
					break;
			}
		}
	}

	private void BlockTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			TagListsService service = TagListsService.Get(GetModuleType());
			if (service.ContainsBlockTag(item.Text)) {
				service.RemoveBlockTag(item.Text);
				GetMainViewModel()?.ShowToast($"Unblocked: {item.Text}");
			} else {
				service.AddBlockTag(item.Text);
				GetMainViewModel()?.ShowToast($"Blocked: {item.Text}");
			}
		}
	}

	private void HighlightTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			TagListsService service = TagListsService.Get(GetModuleType());
			if (service.ContainsHighlightTag(item.Text)) {
				service.RemoveHighlightTag(item.Text);
				GetMainViewModel()?.ShowToast($"Removed highlight: {item.Text}");
			} else {
				service.AddHighlightTag(item.Text);
				GetMainViewModel()?.ShowToast($"Highlighted: {item.Text}");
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
			if (service.ContainsFollowTag(item.Text)) {
				service.RemoveFollowTag(item.Text);
				GetMainViewModel()?.ShowToast($"Unfollowed: {item.Text}");
			} else {
				service.AddFollowTag(item.Text);
				GetMainViewModel()?.ShowToast($"Followed: {item.Text}");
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

			WikiPopup.Meta = tag != null ? $"{tag.PostCount:N0} posts" : string.Empty;
			string? body = wiki?.Body.NotBlankCheck();
			WikiPopup.Body = body ?? "No wiki page for this tag.";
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

	private void OpenTagInBrowser_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is not TagListItem item) {
			return;
		}

		ModuleType moduleType = GetModuleType();
		string url = $"https://{E621API.GetHost(moduleType)}/posts?tags={Uri.EscapeDataString(item.Text)}";
		url.OpenInBrowser();
	}

	private void SearchTags(string[] tags) => GetMainViewModel()?.SearchSubmit(tags);

	private string[] GetCurrentTabTags() => GetDetailViewModel()?.ParentViewModel?.TabItem.Tags ?? [];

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

	public void ApplyAppearance(IReadOnlyList<HighlightBadge>? badges, IReadOnlyList<string>? blockLines) {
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
			BlockHint = $"Blocked by: {string.Join(" · ", blockLines)}";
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
