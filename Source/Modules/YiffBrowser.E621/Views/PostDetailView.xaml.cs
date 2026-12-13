using DevExpress.Mvvm;
using RW.Base.WPF.ViewModelServices;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Views;

public partial class PostDetailView : UserControl {
	public PostDetailView() => InitializeComponent();

	internal static void DisposeIn(DependencyObject root) {
		int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
			if (child is PostDetailView detailView && detailView.DataContext is PostDetailViewModel vm) {
				vm.Dispose();
			}
			DisposeIn(child);
		}
	}
}

public enum PostDisplayType {
	Unknown,
	NotSupported,
	Image,
	Video,
}

internal class PostDetailViewModel(IVideoControlsService videoControlsService) : ViewModelBase, IDisposable {
	private E621UserService? userService;
	private TagListsService? tagListsService;
	private bool interactionBusy;
	private bool showNotesSubscribed;

	public ObservableCollection<HighlightBadge> MatchedHighlights { get; } = [];
	public ObservableCollection<HighlightBadge> ToolbarPreviewHighlights { get; } = [];

	public int MatchedHighlightCount => MatchedHighlights.Count;
	public bool HasMatchedHighlights => MatchedHighlights.Count > 0;
	public string HighlightButtonToolTip => HasMatchedHighlights
		? $"{MatchedHighlightCount} highlight{(MatchedHighlightCount == 1 ? "" : "s")} matched"
		: "Highlights (none matched)";

	public IDispatcherServiceEx DispatcherService => GetService<IDispatcherServiceEx>();
	public IUIObjectService<UserControl> UserControlService => GetService<ITypedUIObjectService>(nameof(UserControlService)).As<UserControl>();

	public E621Post? Post {
		get => GetProperty(() => Post);
		private set {
			SetProperty(() => Post, value);
			RaisePropertyChanged(() => FileType);
			RaisePropertyChanged(() => DisplayType);
			RaisePropertyChanged(() => HasNotes);
			IsLoadingNotes = false;
			RaisePropertyChanged(() => IsCurrentPostSelected);
			RaisePropertyChanged(() => IsCurrentPostDownloaded);
			RefreshHighlights();
			copyPostUrlCommand?.RaiseCanExecuteChanged();
			openPostInBrowserCommand?.RaiseCanExecuteChanged();
			downloadPostCommand?.RaiseCanExecuteChanged();
			RaiseInteractionCommands();
		}
	}

	public bool IsCurrentPostSelected {
		get => ParentViewModel?.IsPostSelected(Post) == true;
		set {
			ParentViewModel?.SetPostSelected(Post, value);
			RaisePropertyChanged(() => IsCurrentPostSelected);
		}
	}

	public bool IsCurrentPostDownloaded => ParentViewModel?.IsPostDownloaded(Post) == true;

	public IVideoControlsService VideoControlsService { get; } = videoControlsService;


	public E621FileType FileType => Post?.GetFileType() ?? E621FileType.Unknown;

	public PostDisplayType DisplayType => FileType.GetPostDisplayType();

	public GridDefinitionModel LeftSideGrid { get; } = new(true, 150, new GridLength(220, GridUnitType.Pixel));
	public GridDefinitionModel RightSideGrid { get; } = new(false, 150, new GridLength(300, GridUnitType.Pixel));

	public bool ShowSlidePanel {
		get => GetProperty(() => ShowSlidePanel);
		set => SetProperty(() => ShowSlidePanel, value);
	}

	public bool HasNotes => Post?.HasNotes == true;

	public bool IsLoadingNotes {
		get => GetProperty(() => IsLoadingNotes);
		set {
			if (SetProperty(() => IsLoadingNotes, value)) {
				RaisePropertyChanged(() => NotesToggleToolTip);
			}
		}
	}

	public string NotesToggleToolTip => IsLoadingNotes ? "Loading notes…" : "Show or hide notes";

	public bool ShowNotes {
		get => AppSettingsService.Instance.Model.ShowImageNotes;
		set {
			if (AppSettingsService.Instance.Model.ShowImageNotes == value) {
				return;
			}

			AppSettingsService.Instance.Model.ShowImageNotes = value;
			AppSettingsService.Instance.SaveSettings();
			RaisePropertyChanged(() => ShowNotes);
			ImageDisplayer.NotifyShowNotesPreferenceChanged();
		}
	}

	public PostsViewModel? ParentViewModel {
		get => GetProperty(() => ParentViewModel);
		private set => SetProperty(() => ParentViewModel, value);
	}

	protected override void OnParentViewModelChanged(object parentViewModel) {
		base.OnParentViewModelChanged(parentViewModel);

		if (ParentViewModel is not null) {
			ParentViewModel.CurrentPostChanged -= PostsViewModel_CurrentPostChanged;
			ParentViewModel.SelectionChanged -= PostsViewModel_SelectionChanged;
			ParentViewModel.PropertyChanged -= ParentViewModel_PropertyChanged;
		}

		DetachUserService();
		DetachTagListsService();

		Post = null;

		if (parentViewModel is not PostsViewModel postsViewModel) {
			ParentViewModel = null;
			return;
		}

		ParentViewModel = postsViewModel;
		ParentViewModel.CurrentPostChanged += PostsViewModel_CurrentPostChanged;
		ParentViewModel.SelectionChanged += PostsViewModel_SelectionChanged;
		ParentViewModel.PropertyChanged += ParentViewModel_PropertyChanged;
		AttachUserService();
		AttachTagListsService();
		AttachShowNotesPreference();
		RefreshHighlights();
		RaiseInteractionCommands();
	}

	private void AttachShowNotesPreference() {
		if (!showNotesSubscribed) {
			showNotesSubscribed = true;
			ImageDisplayer.ShowNotesPreferenceChanged += OnShowNotesPreferenceChanged;
		}
	}

	private void DetachShowNotesPreference() {
		if (showNotesSubscribed) {
			showNotesSubscribed = false;
			ImageDisplayer.ShowNotesPreferenceChanged -= OnShowNotesPreferenceChanged;
		}
	}

	private void OnShowNotesPreferenceChanged() => RaisePropertyChanged(() => ShowNotes);

	public void Dispose() {
		if (ParentViewModel is not null) {
			ParentViewModel.CurrentPostChanged -= PostsViewModel_CurrentPostChanged;
			ParentViewModel.SelectionChanged -= PostsViewModel_SelectionChanged;
			ParentViewModel.PropertyChanged -= ParentViewModel_PropertyChanged;
			ParentViewModel = null;
		}
		DetachUserService();
		DetachTagListsService();
		DetachShowNotesPreference();
		Post = null;
	}

	private void AttachTagListsService() {
		if (ParentViewModel == null) {
			return;
		}

		tagListsService = TagListsService.Get(ParentViewModel.ModuleType);
		tagListsService.Changed += OnTagListsChanged;
	}

	private void DetachTagListsService() {
		if (tagListsService != null) {
			tagListsService.Changed -= OnTagListsChanged;
			tagListsService = null;
		}
	}

	private void OnTagListsChanged(object? sender, EventArgs e) => RefreshHighlights();

	private void RefreshHighlights() {
		MatchedHighlights.Clear();
		ToolbarPreviewHighlights.Clear();

		if (Post != null && ParentViewModel != null) {
			PostTagAppearance appearance = TagListsService.Get(ParentViewModel.ModuleType).Evaluate(Post);
			foreach (HighlightBadge badge in appearance.Highlights) {
				MatchedHighlights.Add(badge);
				if (ToolbarPreviewHighlights.Count < 3) {
					ToolbarPreviewHighlights.Add(badge);
				}
			}
		}

		RaisePropertyChanged(() => MatchedHighlightCount);
		RaisePropertyChanged(() => HasMatchedHighlights);
		RaisePropertyChanged(() => HighlightButtonToolTip);
	}

	private void AttachUserService() {
		if (ParentViewModel == null) {
			return;
		}

		userService = E621UserService.GetUserService(ParentViewModel.ModuleType);
		userService.LoginChanged += OnLoginChanged;
	}

	private void DetachUserService() {
		userService?.LoginChanged -= OnLoginChanged;
		userService = null;
	}

	private void OnLoginChanged(E621User? user, E621Post? avatar) => RaiseInteractionCommands();

	private void PostsViewModel_CurrentPostChanged(PostsViewModel sender, E621Post? args) {
		Post = args;
		Focus();
	}

	private void PostsViewModel_SelectionChanged(PostsViewModel sender, EventArgs args) => RaisePropertyChanged(() => IsCurrentPostSelected);

	private void ParentViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(PostsViewModel.DownloadIndexVersion)) {
			RaisePropertyChanged(() => IsCurrentPostDownloaded);
		} else if (e.PropertyName == nameof(PostsViewModel.CommentsTabRequestVersion)) {
			RaisePropertyChanged(() => CommentsTabRequest);
			EnsureRightDockVisible();
		}
	}

	public int CommentsTabRequest => ParentViewModel?.CommentsTabRequestVersion ?? 0;

	public void EnsureRightDockVisible() => RightSideGrid.IsExpanded = true;

	public void Focus() => DispatcherService.Dispatcher.Invoke(() => {
		UserControlService.Object.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
	}, DispatcherPriority.Loaded);


	private DelegateCommand<KeyEventArgs>? keyDownCommand;
	public IDelegateCommand KeyDownCommand => keyDownCommand ??= new(KeyDown);
	private void KeyDown(KeyEventArgs args) {
		if (Keyboard.FocusedElement is TextBoxBase) {
			return;
		}
		switch (args.Key) {
			case Key.Escape: {
				ParentViewModel?.QuitPostDetailView();
				args.Handled = true;
				break;
			}
			case Key.Left or Key.A: {
				ParentViewModel?.PreviousPost();
				args.Handled = true;
				break;
			}
			case Key.Right or Key.D: {
				ParentViewModel?.NextPost();
				args.Handled = true;
				break;
			}
		}
	}

	private DelegateCommand? copyPostUrlCommand;
	public IDelegateCommand CopyPostUrlCommand => copyPostUrlCommand ??= new(CopyPostUrl, CanCopyPostUrl);
	private void CopyPostUrl() {
		if (CanCopyPostUrl()) {
			Post!.GetPostLink(ParentViewModel!.ModuleType).CopyToClipboard();
		}
	}
	private bool CanCopyPostUrl() => Post != null && ParentViewModel != null;

	private DelegateCommand? openPostInBrowserCommand;
	public IDelegateCommand OpenPostInBrowserCommand => openPostInBrowserCommand ??= new(OpenPostInBrowser, CanOpenPostInBrowser);
	private void OpenPostInBrowser() {
		if (CanOpenPostInBrowser()) {
			Post!.GetPostLink(ParentViewModel!.ModuleType).OpenInBrowser();
		}
	}
	private bool CanOpenPostInBrowser() => Post != null && ParentViewModel != null;

	private DelegateCommand? downloadPostCommand;
	public IDelegateCommand DownloadPostCommand => downloadPostCommand ??= new(DownloadPost, CanDownloadPost);
	private void DownloadPost() {
		if (CanDownloadPost()) {
			ParentViewModel!.DownloadPostCommand.Execute(Post);
		}
	}
	private bool CanDownloadPost() => Post != null && ParentViewModel?.DownloadPostCommand.CanExecute(Post) == true;

	private DelegateCommand? toggleLeftPanelCommand;
	public IDelegateCommand ToggleLeftPanelCommand => toggleLeftPanelCommand ??= new(ToggleLeftPanel);
	private void ToggleLeftPanel() => LeftSideGrid.IsExpanded = !LeftSideGrid.IsExpanded;

	private DelegateCommand? toggleRightPanelCommand;
	public IDelegateCommand ToggleRightPanelCommand => toggleRightPanelCommand ??= new(ToggleRightPanel);
	private void ToggleRightPanel() => RightSideGrid.IsExpanded = !RightSideGrid.IsExpanded;

	private DelegateCommand<HighlightBadge?>? searchHighlightRuleCommand;
	public IDelegateCommand SearchHighlightRuleCommand => searchHighlightRuleCommand ??= new(SearchHighlightRule, b => b is { HasSearchableTags: true });
	private void SearchHighlightRule(HighlightBadge? badge) {
		if (badge is { Tags.Count: > 0 }) {
			ParentViewModel?.TabItem.ParentViewModel.SearchSubmit([.. badge.Tags]);
		}
	}

	private DelegateCommand<HighlightBadge?>? editHighlightRuleCommand;
	public IDelegateCommand EditHighlightRuleCommand => editHighlightRuleCommand ??= new(EditHighlightRule, b => b != null);
	private void EditHighlightRule(HighlightBadge? badge) {
		if (badge != null) {
			ParentViewModel?.TabItem.ParentViewModel.ShowTagsManagementHighlight(badge.GroupId, badge.RuleId);
		}
	}

	private DelegateCommand? openHighlightManagementCommand;
	public IDelegateCommand OpenHighlightManagementCommand => openHighlightManagementCommand ??= new(OpenHighlightManagement);
	private void OpenHighlightManagement() => ParentViewModel?.TabItem.ParentViewModel.ShowTagsManagementHighlight();

	private AsyncCommand? toggleFavoriteCommand;
	public IDelegateCommand ToggleFavoriteCommand => toggleFavoriteCommand ??= new AsyncCommand(ToggleFavoriteAsync, CanInteract);

	private AsyncCommand? voteUpCommand;
	public IDelegateCommand VoteUpCommand => voteUpCommand ??= new AsyncCommand(() => VoteAsync(1), CanInteract);

	private AsyncCommand? voteDownCommand;
	public IDelegateCommand VoteDownCommand => voteDownCommand ??= new AsyncCommand(() => VoteAsync(-1), CanInteract);

	private bool CanInteract() => !interactionBusy && Post != null && ParentViewModel != null && PostInteractionService.IsLoggedIn(ParentViewModel.ModuleType);

	private async Task ToggleFavoriteAsync() {
		if (!CanInteract()) {
			return;
		}

		interactionBusy = true;
		RaiseInteractionCommands();
		try {
			if (!await PostInteractionService.ToggleFavoriteAsync(Post!, ParentViewModel!.ModuleType)) {
				ParentViewModel.TabItem.ParentViewModel.ShowToast("Favorite failed");
			}
		} finally {
			interactionBusy = false;
			RaiseInteractionCommands();
		}
	}

	private async Task VoteAsync(int score) {
		if (!CanInteract()) {
			return;
		}

		interactionBusy = true;
		RaiseInteractionCommands();
		try {
			if (!await PostInteractionService.VotePostAsync(Post!, ParentViewModel!.ModuleType, score)) {
				ParentViewModel.TabItem.ParentViewModel.ShowToast("Vote failed");
			}
		} finally {
			interactionBusy = false;
			RaiseInteractionCommands();
		}
	}

	private void RaiseInteractionCommands() {
		toggleFavoriteCommand?.RaiseCanExecuteChanged();
		voteUpCommand?.RaiseCanExecuteChanged();
		voteDownCommand?.RaiseCanExecuteChanged();
	}

}
