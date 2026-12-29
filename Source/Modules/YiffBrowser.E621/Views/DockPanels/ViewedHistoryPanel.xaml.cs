using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Attributes;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Interfaces;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views.DockPanels;

public partial class ViewedHistoryPanel : UserControl {
	private ViewedHistoryRowItem? leftDownTarget;
	private Point leftDownPoint;
	private ViewedHistoryRowItem? middleDownTarget;

	public ViewedHistoryPanel() => InitializeComponent();

	private static bool IsInsideButton(DependencyObject? source) =>
		source != null && ViewHelper.FindVisualParent<Button>(source) != null;

	private void HistoryCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		leftDownTarget = null;
		if (!IsInsideButton(e.OriginalSource as DependencyObject)
			&& sender is FrameworkElement { DataContext: ViewedHistoryRowItem item }) {
			leftDownTarget = item;
			leftDownPoint = e.GetPosition(this);
		}
	}

	private void HistoryCard_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) {
		ViewedHistoryRowItem? candidate = leftDownTarget;
		leftDownTarget = null;
		if (candidate == null || IsInsideButton(e.OriginalSource as DependencyObject)) {
			return;
		}

		Point upPoint = e.GetPosition(this);
		if (Math.Abs(upPoint.X - leftDownPoint.X) >= 6 || Math.Abs(upPoint.Y - leftDownPoint.Y) >= 6) {
			return;
		}

		if (sender is FrameworkElement { DataContext: ViewedHistoryRowItem item }
			&& ReferenceEquals(candidate, item)
			&& DataContext is ViewedHistoryPanelViewModel vm
			&& vm.OpenPostCommand.CanExecute(item)) {
			vm.OpenPostCommand.Execute(item);
			e.Handled = true;
		}
	}

	private void HistoryCard_MouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle && sender is FrameworkElement { DataContext: ViewedHistoryRowItem item }) {
			middleDownTarget = item;
			e.Handled = true;
		}
	}

	private void HistoryCard_MouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			ViewedHistoryRowItem? candidate = middleDownTarget;
			middleDownTarget = null;
			if (candidate != null
				&& sender is FrameworkElement { DataContext: ViewedHistoryRowItem item }
				&& ReferenceEquals(candidate, item)
				&& DataContext is ViewedHistoryPanelViewModel vm
				&& vm.OpenPostBackgroundCommand.CanExecute(item)) {
				vm.OpenPostBackgroundCommand.Execute(item);
				e.Handled = true;
			}
		}
	}
}

[DockPanelID(nameof(ViewedHistoryPanelItem), remainInstance: true)]
internal sealed class ViewedHistoryPanelItem : DockPanelItemBase<ViewedHistoryPanel> {
	public ViewedHistoryPanelItem() {
		SetLocalizedName(LocKeys.E621_Dock_Panels_ViewedHistory);
		Icon = IconNameEnum.EyeOpen;
	}

	public override void Focus() {
		base.Focus();
		if (Content.DataContext is ViewedHistoryPanelViewModel vm) {
			vm.RefreshCommand.Execute(null);
		}
		Content.FilterSearchBox.Focus();
	}
}

internal sealed class ViewedHistoryRowItem(ViewedPostEntryState entry) {
	public int PostId { get; } = entry.PostId;
	public string? PreviewUrl { get; } = entry.PreviewUrl;
	public string? Artists { get; } = entry.Artists;
	public string? FileExt { get; } = entry.FileExt;
	public DateTime ViewedAt { get; } = entry.ViewedAt;
	public int ViewCount { get; } = Math.Max(1, entry.ViewCount);

	public string PostIdLabel => $"#{PostId}";
	public string UpperExt => string.IsNullOrWhiteSpace(FileExt) ? string.Empty : FileExt.ToUpperInvariant();
	public bool IsVideo => string.Equals(FileExt, "webm", StringComparison.OrdinalIgnoreCase) || string.Equals(FileExt, "mp4", StringComparison.OrdinalIgnoreCase);
	public bool IsGif => string.Equals(FileExt, "gif", StringComparison.OrdinalIgnoreCase);
	public bool HasAnimatedBadge => IsVideo || IsGif;
	public bool HasRepeatViews => ViewCount > 1;
	public string RepeatBadgeText => $"×{ViewCount}";

	public string ArtistDisplay => string.IsNullOrWhiteSpace(Artists)
		? LocalizationService.Instance.GetString(LocKeys.E621_ViewedHistory_UnknownArtist)
		: Artists;

	public string ViewedTimeText => ViewedAt.Date == DateTime.Today
		? ViewedAt.ToString("HH:mm:ss")
		: ViewedAt.ToString("yyyy-MM-dd HH:mm");
}

internal sealed class ViewedHistoryPanelViewModel : DockPanelViewModelBase<ViewedHistoryPanelItem> {
	private ViewedHistoryService? historyService;
	private IReadOnlyList<ViewedPostEntryState> allEntries = [];
	private bool disposed;

	public ObservableCollection<ViewedHistoryRowItem> FilteredEntries { get; } = [];

	public string FilterQuery {
		get => GetProperty(() => FilterQuery) ?? string.Empty;
		set {
			string normalized = value ?? string.Empty;
			if (SetProperty(() => FilterQuery, normalized)) {
				RebuildFilteredList();
			}
		}
	}

	public PageMediaFilter MediaFilter {
		get => GetProperty(() => MediaFilter);
		set {
			if (SetProperty(() => MediaFilter, value)) {
				RebuildFilteredList();
			}
		}
	}

	public bool HasAnyEntries => allEntries.Count > 0;
	public bool HasFilteredEntries => FilteredEntries.Count > 0;

	public string CountSummaryText => allEntries.Count == FilteredEntries.Count
		? LocalizationService.Instance.Format(LocKeys.E621_ViewedHistory_CountFormat, allEntries.Count)
		: LocalizationService.Instance.FormatNamed(
			LocKeys.E621_ViewedHistory_FilteredCountFormat,
			("shown", FilteredEntries.Count),
			("total", allEntries.Count));

	public string ClearConfirmText => ViewParameter is null
		? string.Empty
		: LocalizationService.Instance.FormatNamed(
			LocKeys.E621_ViewedHistory_ClearConfirmFormat,
			("count", allEntries.Count),
			("site", E621API.GetHost(ViewParameter.ModuleType)));

	public string EmptyStateText => LocalizationService.Instance.GetString(
		HasAnyEntries ? LocKeys.E621_ViewedHistory_EmptyFiltered : LocKeys.E621_ViewedHistory_Empty);

	protected override void OnInitialized() {
		base.OnInitialized();
		if (historyService != null) {
			historyService.Changed -= OnHistoryChanged;
			historyService = null;
		}
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);

		if (ViewParameter is null) {
			return;
		}

		historyService = ViewedHistoryService.Get(ViewParameter.ModuleType);
		historyService.Changed += OnHistoryChanged;
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		ReloadEntries();
	}

	public override void Dispose() {
		if (disposed) {
			return;
		}
		disposed = true;
		if (historyService != null) {
			historyService.Changed -= OnHistoryChanged;
			historyService = null;
		}
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		base.Dispose();
	}

	private void OnHistoryChanged(object? sender, EventArgs e) => ReloadEntries();

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		RebuildFilteredList();
	}

	private void ReloadEntries() {
		if (disposed || historyService == null) {
			return;
		}
		allEntries = historyService.GetEntries();
		RebuildFilteredList();
	}

	private void RebuildFilteredList() {
		string query = FilterQuery.Trim();
		string normalizedId = query.StartsWith('#') ? query[1..] : query;
		PageMediaFilter media = MediaFilter;

		FilteredEntries.Clear();
		foreach (ViewedPostEntryState entry in allEntries) {
			if (!MatchesMedia(entry.FileExt, media)) {
				continue;
			}
			if (query.Length > 0 && !MatchesQuery(entry, query, normalizedId)) {
				continue;
			}
			FilteredEntries.Add(new ViewedHistoryRowItem(entry));
		}

		RaisePropertyChanged(() => HasAnyEntries);
		RaisePropertyChanged(() => HasFilteredEntries);
		RaisePropertyChanged(() => CountSummaryText);
		RaisePropertyChanged(() => ClearConfirmText);
		RaisePropertyChanged(() => EmptyStateText);
		clearAllCommand?.RaiseCanExecuteChanged();
	}

	internal static bool MatchesMedia(string? ext, PageMediaFilter media) {
		if (media == PageMediaFilter.All) {
			return true;
		}
		bool isVideo = string.Equals(ext, "webm", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, "mp4", StringComparison.OrdinalIgnoreCase);
		bool isGif = string.Equals(ext, "gif", StringComparison.OrdinalIgnoreCase);
		return media switch {
			PageMediaFilter.StaticImages => !isVideo && !isGif,
			PageMediaFilter.Animated => isVideo || isGif,
			PageMediaFilter.VideosOnly => isVideo,
			PageMediaFilter.GifsOnly => isGif,
			_ => true,
		};
	}

	internal static bool MatchesQuery(ViewedPostEntryState entry, string query, string normalizedId) {
		if (normalizedId.Length > 0 && entry.PostId.ToString().Contains(normalizedId, StringComparison.Ordinal)) {
			return true;
		}
		if (!string.IsNullOrWhiteSpace(entry.Artists) && entry.Artists.Contains(query, StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		if (!string.IsNullOrWhiteSpace(entry.FileExt) && entry.FileExt.Contains(query, StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		return false;
	}

	private DelegateCommand? refreshCommand;
	public IDelegateCommand RefreshCommand => refreshCommand ??= new(ReloadEntries);

	private DelegateCommand<ViewedHistoryRowItem?>? openPostCommand;
	public IDelegateCommand OpenPostCommand => openPostCommand ??= new(item => {
		if (item != null) {
			MainViewModel?.OpenPostByIdTab(item.PostId, activate: true);
		}
	}, item => item != null);

	private DelegateCommand<ViewedHistoryRowItem?>? openPostBackgroundCommand;
	public IDelegateCommand OpenPostBackgroundCommand => openPostBackgroundCommand ??= new(item => {
		if (item != null) {
			MainViewModel?.OpenPostByIdTab(item.PostId, activate: false);
		}
	}, item => item != null);

	private DelegateCommand<ViewedHistoryRowItem?>? copyPostLinkCommand;
	public IDelegateCommand CopyPostLinkCommand => copyPostLinkCommand ??= new(item => {
		if (item != null && ViewParameter != null) {
			$"https://{E621API.GetHost(ViewParameter.ModuleType)}/posts/{item.PostId}".CopyToClipboard();
		}
	}, item => item != null);

	private DelegateCommand<ViewedHistoryRowItem?>? copyPostIdCommand;
	public IDelegateCommand CopyPostIdCommand => copyPostIdCommand ??= new(item => {
		if (item != null) {
			item.PostId.ToString().CopyToClipboard();
		}
	}, item => item != null);

	private DelegateCommand<ViewedHistoryRowItem?>? removeEntryCommand;
	public IDelegateCommand RemoveEntryCommand => removeEntryCommand ??= new(item => {
		if (item != null) {
			historyService?.Remove(item.PostId);
		}
	}, item => item != null);

	private DelegateCommand? clearAllCommand;
	public IDelegateCommand ClearAllCommand => clearAllCommand ??= new(() => {
		int cleared = historyService?.Clear() ?? 0;
		if (cleared > 0) {
			MainViewModel?.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_ViewedHistory_ClearedToast, cleared));
		}
	}, () => HasAnyEntries);
}
