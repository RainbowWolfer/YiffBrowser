using DevExpress.Mvvm;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.Windows.Controls;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views.Subs;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostDetailViewModel {
	private CancellationTokenSource? reloadDetailCts;
	private bool interactionBusy;
	private DispatcherTimer? pulseResetTimer;

	public bool IsFavoritePulseActive {
		get => GetProperty(() => IsFavoritePulseActive);
		private set => SetProperty(() => IsFavoritePulseActive, value);
	}

	public bool IsUpvotePulseActive {
		get => GetProperty(() => IsUpvotePulseActive);
		private set => SetProperty(() => IsUpvotePulseActive, value);
	}

	public bool IsDownvotePulseActive {
		get => GetProperty(() => IsDownvotePulseActive);
		private set => SetProperty(() => IsDownvotePulseActive, value);
	}

	public ObservableCollection<HighlightBadge> MatchedHighlights { get; } = [];
	public ObservableCollection<HighlightBadge> ToolbarPreviewHighlights { get; } = [];

	public int MatchedHighlightCount => MatchedHighlights.Count;
	public bool HasMatchedHighlights => MatchedHighlights.Count > 0;
	public string HighlightButtonToolTip => HasMatchedHighlights
		? LocalizationService.Instance.Format(LocKeys.E621_Detail_HighlightsMatchedToolTip, MatchedHighlightCount)
		: LocalizationService.Instance.GetString(LocKeys.E621_Detail_HighlightsNoneToolTip);

	public bool IsCurrentPostExempt => Post != null && ParentViewModel != null && ExemptPostsService.TryGet(ParentViewModel.ModuleType)?.IsExempt(Post.ID) == true;
	public string ExemptPostMenuHeader => LocalizationService.Instance.GetString(
		IsCurrentPostExempt ? LocKeys.E621_Posts_UnexemptPost : LocKeys.E621_Posts_ExemptPost);

	private DelegateCommand? toggleExemptPostCommand;
	public IDelegateCommand ToggleExemptPostCommand => toggleExemptPostCommand ??= new(ToggleExemptPost, () => Post != null && ParentViewModel != null);
	private void ToggleExemptPost() {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.ToggleExemptPostFromDetail(Post);
		}
	}

	public bool IsCurrentPostHidden => Post != null && ParentViewModel != null && HiddenPostsService.TryGet(ParentViewModel.ModuleType)?.IsHidden(Post.ID) == true;
	public string HidePostMenuHeader => LocalizationService.Instance.GetString(
		IsCurrentPostHidden ? LocKeys.E621_Posts_UnhidePost : LocKeys.E621_Posts_HidePost);

	private DelegateCommand? toggleHidePostCommand;
	public IDelegateCommand ToggleHidePostCommand => toggleHidePostCommand ??= new(ToggleHidePost, () => Post != null && ParentViewModel != null);
	private void ToggleHidePost() {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.ToggleHidePostFromDetail(Post);
		}
	}

	private void RefreshHighlights() {
		MatchedHighlights.Clear();
		ToolbarPreviewHighlights.Clear();

		if (Post != null && ParentViewModel != null && TagListsService.TryGet(ParentViewModel.ModuleType) is { } lists) {
			PostTagAppearance appearance = lists.Evaluate(Post);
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

	private void TriggerInteractionPulse(bool favorite = false, bool upvote = false, bool downvote = false) {
		ClearInteractionPulses();
		IsFavoritePulseActive = favorite;
		IsUpvotePulseActive = upvote;
		IsDownvotePulseActive = downvote;

		pulseResetTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
		pulseResetTimer.Tick -= OnPulseResetTick;
		pulseResetTimer.Tick += OnPulseResetTick;
		pulseResetTimer.Stop();
		pulseResetTimer.Start();
	}

	private void OnPulseResetTick(object? sender, EventArgs e) {
		pulseResetTimer?.Stop();
		ClearInteractionPulses();
	}

	private void ClearInteractionPulses() {
		IsFavoritePulseActive = false;
		IsUpvotePulseActive = false;
		IsDownvotePulseActive = false;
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

	private DelegateCommand? reverseSearchSauceNaoCommand;
	public IDelegateCommand ReverseSearchSauceNaoCommand => reverseSearchSauceNaoCommand ??= new(() => ExecuteReverseSearch(ReverseImageSearchEngine.SauceNao), CanReverseSearchCurrentPost);

	private DelegateCommand? reverseSearchE621IqdbCommand;
	public IDelegateCommand ReverseSearchE621IqdbCommand => reverseSearchE621IqdbCommand ??= new(() => ExecuteReverseSearch(ReverseImageSearchEngine.E621Iqdb), CanReverseSearchCurrentPost);

	private DelegateCommand? reverseSearchGoogleLensCommand;
	public IDelegateCommand ReverseSearchGoogleLensCommand => reverseSearchGoogleLensCommand ??= new(() => ExecuteReverseSearch(ReverseImageSearchEngine.GoogleLens), CanReverseSearchCurrentPost);

	private DelegateCommand? reverseSearchYandexCommand;
	public IDelegateCommand ReverseSearchYandexCommand => reverseSearchYandexCommand ??= new(() => ExecuteReverseSearch(ReverseImageSearchEngine.Yandex), CanReverseSearchCurrentPost);

	private void ExecuteReverseSearch(ReverseImageSearchEngine engine) =>
		ReverseImageSearchHelper.OpenInBrowser(engine, Post, msg => ParentViewModel?.TabItem.ParentViewModel.ShowToast(msg));

	private bool CanReverseSearchCurrentPost() => ReverseImageSearchHelper.HasSearchableImageUrl(Post);

	private DelegateCommand? downloadPostCommand;
	public IDelegateCommand DownloadPostCommand => downloadPostCommand ??= new(DownloadPost, CanDownloadPost);
	private void DownloadPost() {
		if (CanDownloadPost()) {
			ParentViewModel!.DownloadPostCommand.Execute(Post);
		}
	}
	private bool CanDownloadPost() => Post != null && ParentViewModel?.DownloadPostCommand.CanExecute(Post) == true;

	private DelegateCommand? openDownloadedFileCommand;
	public IDelegateCommand OpenDownloadedFileCommand => openDownloadedFileCommand ??= new(() => {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.OpenDownloadedFileCommand.Execute(Post);
		}
	}, () => IsCurrentPostDownloaded);

	private DelegateCommand? revealDownloadedFileCommand;
	public IDelegateCommand RevealDownloadedFileCommand => revealDownloadedFileCommand ??= new(() => {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.RevealDownloadedFileCommand.Execute(Post);
		}
	}, () => IsCurrentPostDownloaded);

	public bool IsReloadingDetail {
		get => GetProperty(() => IsReloadingDetail);
		private set {
			if (SetProperty(() => IsReloadingDetail, value)) {
				RaisePropertyChanged(() => ReloadPostToolTip);
				reloadPostDetailCommand?.RaiseCanExecuteChanged();
			}
		}
	}

	public bool IsInLocalDownloadsTab => ParentViewModel?.IsDownloadsTab == true;

	private DelegateCommand? removeCurrentFromLibraryIndexCommand;
	public IDelegateCommand RemoveCurrentFromLibraryIndexCommand => removeCurrentFromLibraryIndexCommand ??= new(() => {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.RemoveFromLibraryIndexCommand.Execute(Post);
		}
	}, () => IsInLocalDownloadsTab && Post != null);

	private DelegateCommand? moveCurrentToRecycleBinCommand;
	public IDelegateCommand MoveCurrentToRecycleBinCommand => moveCurrentToRecycleBinCommand ??= new(() => {
		if (Post != null && ParentViewModel != null) {
			ParentViewModel.PromptMoveToRecycleBinCommand.Execute(Post);
		}
	}, () => IsInLocalDownloadsTab && Post != null);

	public string ReloadPostToolTip => LocalizationService.Instance.GetString(
		IsReloadingDetail ? LocKeys.E621_Detail_ReloadingPost : LocKeys.E621_Detail_ReloadPost);

	private AsyncCommand? reloadPostDetailCommand;
	public IDelegateCommand ReloadPostDetailCommand => reloadPostDetailCommand ??= new AsyncCommand(ReloadPostDetailAsync, CanReloadPostDetail);
	private bool CanReloadPostDetail() => !IsReloadingDetail && Post is { ID: > 0 } && ParentViewModel != null;

	private void CancelReloadDetailCts() {
		if (reloadDetailCts is { } oldCts) {
			reloadDetailCts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
	}

	internal async Task ReloadPostDetailAsync() {
		if (!CanReloadPostDetail() || Post is not { ID: > 0 } targetPost || ParentViewModel is not { } postsVm) {
			return;
		}

		CancelReloadDetailCts();
		CancellationTokenSource cts = new();
		reloadDetailCts = cts;
		IsReloadingDetail = true;

		try {
			using IDisposable priorityScope = YiffBrowser.BaseFramework.Services.NetCode.UseHighPriority(E621API.GetApiHost(postsVm.ModuleType));
			E621Post? fresh = await E621API.GetAPI(postsVm.ModuleType).GetPostAsync(targetPost.ID, cts.Token);
			if (cts.IsCancellationRequested || !ReferenceEquals(Post, targetPost)) {
				return;
			}

			if (fresh != null) {
				ApplyFreshPostMetadata(targetPost, fresh, reloadDockTabs: true, reloadMedia: true);
				postsVm.TabItem.ParentViewModel.ShowToast(
					LocalizationService.Instance.Format(LocKeys.E621_Detail_ReloadedPostToast, targetPost.ID));
			} else {
				ReloadActiveMediaAndDockFallback();
			}
		} catch (OperationCanceledException) {
		} catch {
			if (!cts.IsCancellationRequested && ReferenceEquals(Post, targetPost)) {
				ReloadActiveMediaAndDockFallback();
				postsVm.TabItem.ParentViewModel.ShowToast(
					LocalizationService.Instance.Format(LocKeys.E621_Detail_ReloadPostFailedToast, targetPost.ID));
			}
		} finally {
			if (ReferenceEquals(reloadDetailCts, cts)) {
				reloadDetailCts = null;
				IsReloadingDetail = false;
			}
			cts.Dispose();
		}
	}

	internal void ApplyFreshPostMetadata(E621Post targetPost, E621Post fresh, bool reloadDockTabs, bool reloadMedia) {
		string? preservedLocalFileUrl = targetPost.IsLocalLibraryPost ? targetPost.File?.URL : null;
		string? preservedLocalPreviewUrl = targetPost.IsLocalLibraryPost ? targetPost.Preview?.URL : null;
		string? preservedLocalSampleUrl = targetPost.IsLocalLibraryPost ? targetPost.Sample?.URL : null;

		targetPost.ApplyRefreshedFrom(fresh);

		if (targetPost.IsLocalLibraryPost) {
			if (targetPost.File != null && !string.IsNullOrWhiteSpace(preservedLocalFileUrl)) {
				targetPost.File.URL = preservedLocalFileUrl;
			}
			if (targetPost.Preview != null && !string.IsNullOrWhiteSpace(preservedLocalPreviewUrl)) {
				targetPost.Preview.URL = preservedLocalPreviewUrl;
			}
			if (targetPost.Sample != null && !string.IsNullOrWhiteSpace(preservedLocalSampleUrl)) {
				targetPost.Sample.URL = preservedLocalSampleUrl;
			}
			targetPost.HasOfflineMetadata = true;
			if (ParentViewModel != null
				&& !string.IsNullOrWhiteSpace(targetPost.LocalSiteHost)
				&& targetPost.ID > 0) {
				_ = ParentViewModel.DownloadIndexService.UpdateMetadataBatch([
					new YiffBrowser.BaseFramework.Services.DownloadMetadataUpdateEntry(
						targetPost.LocalSiteHost,
						targetPost.ID.ToString(),
						DownloadedPostSnapshotMapper.ToSnapshot(fresh),
						fresh.File?.Md5),
				]);
			}
		}

		RaisePropertyChanged(() => FileType);
		RaisePropertyChanged(() => DisplayType);
		RaisePropertyChanged(() => IsImageDisplay);
		RaisePropertyChanged(() => HasNotes);
		RefreshHighlights();
		RaiseInteractionCommands();
		ParentViewModel?.SyncCardsWithTagLists();

		UserControl? root = UserControlService?.Object;
		if (root != null) {
			if (reloadMedia) {
				if (FindVisualChild<ImageDisplayer>(root) is { } imageDisplayer && imageDisplayer.ReloadCommand.CanExecute(null)) {
					imageDisplayer.ReloadCommand.Execute(null);
				}
				if (FindVisualChild<VideoDisplayer>(root) is { } videoDisplayer && videoDisplayer.ReloadCommand.CanExecute(null)) {
					videoDisplayer.ReloadCommand.Execute(null);
				}
			}
			if (FindVisualChild<PostDetailDockView>(root) is { } dockView) {
				dockView.RefreshFromCurrentPostMetadata(reloadDockTabs);
			}
		}
	}

	private void ReloadActiveMediaAndDockFallback() {
		UserControl? root = UserControlService?.Object;
		if (root == null) {
			return;
		}
		if (FindVisualChild<ImageDisplayer>(root) is { } imageDisplayer && imageDisplayer.ReloadCommand.CanExecute(null)) {
			imageDisplayer.ReloadCommand.Execute(null);
		}
		if (FindVisualChild<VideoDisplayer>(root) is { } videoDisplayer && videoDisplayer.ReloadCommand.CanExecute(null)) {
			videoDisplayer.ReloadCommand.Execute(null);
		}
		if (FindVisualChild<PostDetailDockView>(root) is { } dockView) {
			dockView.RefreshFromCurrentPostMetadata(reloadRelationsAndComments: true);
		}
	}

	private DelegateCommand<HighlightBadge?>? searchHighlightRuleCommand;
	public IDelegateCommand SearchHighlightRuleCommand => searchHighlightRuleCommand ??= new(SearchHighlightRule, b => b is { HasSearchableTags: true });
	private void SearchHighlightRule(HighlightBadge? badge) {
		if (badge is { Tags.Count: > 0 }) {
			string[] searchTokens = TagMatcher.ToE621SearchTokens(badge.Tags);
			if (searchTokens.Length > 0) {
				ParentViewModel?.TabItem.ParentViewModel.SearchSubmit(searchTokens);
			}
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

	private bool CanInteract() => !interactionBusy && Post != null && ParentViewModel != null && IsUserLoggedIn;

	public bool IsUserLoggedIn => ParentViewModel != null && PostInteractionService.IsLoggedIn(ParentViewModel.ModuleType);

	public string UpvoteToolTip => LocalizationService.Instance.GetString(
		IsUserLoggedIn ? LocKeys.E621_Detail_Upvote : LocKeys.E621_PostCard_LoginToVoteToolTip);

	public string DownvoteToolTip => LocalizationService.Instance.GetString(
		IsUserLoggedIn ? LocKeys.E621_Detail_Downvote : LocKeys.E621_PostCard_LoginToVoteToolTip);

	private async Task ToggleFavoriteAsync() {
		if (!CanInteract()) {
			return;
		}

		bool willFavorite = !Post!.IsFavorited;
		if (willFavorite) {
			TriggerInteractionPulse(favorite: true);
		}

		interactionBusy = true;
		RaiseInteractionCommands();
		try {
			if (!await PostInteractionService.ToggleFavoriteAsync(Post!, ParentViewModel!.ModuleType)) {
				ParentViewModel.TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_PostCard_FavoriteFailedToast));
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

		if (score > 0 && !Post!.HasVotedUp) {
			TriggerInteractionPulse(upvote: true);
		} else if (score < 0 && !Post!.HasVotedDown) {
			TriggerInteractionPulse(downvote: true);
		}

		interactionBusy = true;
		RaiseInteractionCommands();
		try {
			if (!await PostInteractionService.VotePostAsync(Post!, ParentViewModel!.ModuleType, score)) {
				ParentViewModel.TabItem.ParentViewModel.ShowToast(LocalizationService.Instance.GetString(LocKeys.E621_PostCard_VoteFailedToast));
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
		RaisePropertyChanged(() => IsUserLoggedIn);
		RaisePropertyChanged(() => UpvoteToolTip);
		RaisePropertyChanged(() => DownvoteToolTip);
	}
}
