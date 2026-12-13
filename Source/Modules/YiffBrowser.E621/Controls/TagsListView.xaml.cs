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
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.E621.Enums;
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

	public ObservableCollection<TagListItem> Items { get; } = [];
	public CollectionViewSource CollectionViewSource { get; } = new();
	public ICommand SearchTagCommand { get; }
	public WikiPopupViewModel WikiPopup { get; } = new();

	private SubscriptionToken? subscriptionToken;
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

	private void TagsListView_Loaded(object sender, RoutedEventArgs e) => subscriptionToken ??= IoC.EventAggregator.GetEvent<ThemeChangedEvent>().Subscribe(OnThemeChanged);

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
	}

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

	private void BlockTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			TagListsService.Get(GetModuleType()).AddBlockTag(item.Text);
			GetMainViewModel()?.ShowToast($"Blocked: {item.Text}");
		}
	}

	private void HighlightTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			TagListsService.Get(GetModuleType()).AddHighlightTag(item.Text);
			GetMainViewModel()?.ShowToast($"Highlighted: {item.Text}");
		}
	}

	private void BookmarkTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			GetMainViewModel()?.AddBookmarkFromTags([item.Text]);
		}
	}

	private void FollowTag_Click(object sender, RoutedEventArgs e) {
		if (GetContextTag(sender) is TagListItem item) {
			TagListsService.Get(GetModuleType()).AddFollowTag(item.Text);
			GetMainViewModel()?.ShowToast($"Followed: {item.Text}");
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

	private ModuleType GetModuleType() => GetDetailViewModel()?.ParentViewModel?.ModuleType ?? ModuleType.E621;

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
	public E621TagCategory Category { get; } = category;
	public string Text { get; } = text;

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
