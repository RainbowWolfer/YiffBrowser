using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Globalization;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.ViewModels;

public class E621CommentViewModel : BindableBase, IDisposable {
	private readonly E621UserService? userService;
	private readonly int postUploaderId;
	private readonly Action<string>? onToast;
	private readonly Action<E621CommentViewModel>? onQuoteReply;
	private readonly Action<IReadOnlyList<string>>? onSearchTags;
	private readonly Action<int>? onOpenPostById;
	private bool voting;

	public E621CommentViewModel(
		E621Comment comment,
		ModuleType moduleType,
		int postUploaderId = 0,
		Action<string>? onToast = null,
		Action<E621CommentViewModel>? onQuoteReply = null,
		Action<IReadOnlyList<string>>? onSearchTags = null,
		Action<int>? onOpenPostById = null,
		bool subscribeUserService = true
	) {
		Comment = comment;
		ModuleType = moduleType;
		this.postUploaderId = postUploaderId;
		this.onToast = onToast;
		this.onQuoteReply = onQuoteReply;
		this.onSearchTags = onSearchTags;
		this.onOpenPostById = onOpenPostById;
		Score = comment.Score;
		if (subscribeUserService) {
			userService = E621UserService.GetUserService(moduleType);
			userService.LoginChanged += OnLoginChanged;
		}
	}

	public ModuleType ModuleType { get; }
	public E621Comment Comment { get; }

	public bool IsDisposed { get; private set; }

	public string CreatorDisplayName => Comment.CreatorName.NotBlankCheck()
		?? (User?.Name.NotBlankCheck() ?? LocalizationService.Instance.Format(LocKeys.E621_Comment_UserFallback, Comment.CreatorId));

	public bool IsPostUploader => postUploaderId > 0 && Comment.CreatorId > 0 && Comment.CreatorId == postUploaderId;

	public bool IsSticky => Comment.IsSticky;

	public bool IsEdited => Comment.UpdatedAt > Comment.CreatedAt.AddMinutes(1);

	public bool HasAvatarImage => BitmapImage != null;

	public bool HasVisibleAvatarImage => HasAvatarImage && !AppConfig.SafeMode;

	public int? ResolvedAvatarPostId => Avatar?.ID is > 0 ? Avatar.ID : (User?.AvatarId is > 0 ? User.AvatarId : null);

	public bool HasAvatarPost => ResolvedAvatarPostId is > 0;

	public string AvatarPostIdLabel => ResolvedAvatarPostId is int id ? $"#{id}" : string.Empty;

	public string AvatarToolTip => ResolvedAvatarPostId is int id
		? LocalizationService.Instance.Format(LocKeys.E621_Comment_AvatarPostToolTip, id)
		: LocalizationService.Instance.GetString(LocKeys.E621_Comment_NoAvatarPost);

	public bool HasValidCreatorId => Comment.CreatorId > 0;

	public string CreatorIdLabel => Comment.CreatorId > 0
		? $"#{Comment.CreatorId}"
		: LocalizationService.Instance.GetString(LocKeys.E621_Comment_Anonymous);

	public bool IsUserBanned => User?.IsBanned == true;

	public string DisplayLevelText => IsUserBanned
		? LocalizationService.Instance.GetString(LocKeys.E621_Comment_Banned)
		: LocalizeUserLevel(User?.LevelString.NotBlankCheck() ?? "Member");

	internal static string LocalizeUserLevel(string level) {
		LocalizationService loc = LocalizationService.Instance;
		return level.Trim().ToLowerInvariant() switch {
			"member" => loc.GetString(LocKeys.E621_Comment_Member),
			"moderator" => loc.GetString(LocKeys.E621_Comment_LevelModerator),
			"admin" => loc.GetString(LocKeys.E621_Comment_LevelAdmin),
			"janitor" => loc.GetString(LocKeys.E621_Comment_LevelJanitor),
			"approver" => loc.GetString(LocKeys.E621_Comment_LevelApprover),
			"contributor" => loc.GetString(LocKeys.E621_Comment_LevelContributor),
			"privileged" => loc.GetString(LocKeys.E621_Comment_LevelPrivileged),
			"former staff" => loc.GetString(LocKeys.E621_Comment_LevelFormerStaff),
			_ => level,
		};
	}

	public bool IsElevatedRole => !IsUserBanned && HasRoleBadge;

	public bool HasUserDetailLoaded {
		get => GetProperty(() => HasUserDetailLoaded);
		private set {
			if (SetProperty(() => HasUserDetailLoaded, value)) {
				RaiseUserCardProperties();
			}
		}
	}

	public bool IsUserDetailLoading {
		get => GetProperty(() => IsUserDetailLoading);
		private set => SetProperty(() => IsUserDetailLoading, value);
	}

	public bool HasJoinedDate => User != null && User.CreatedAt.Year >= 2000;

	public string JoinedSummaryText => FormatJoinedSummary(User?.CreatedAt, DateTime.UtcNow);

	public string JoinedToolTip => FormatJoinedToolTip(User?.CreatedAt, DateTime.Now);

	public string UploadCountText => User != null ? User.PostUploadCount.ToString("N0", CultureInfo.InvariantCulture) : "—";

	public string FavoriteCountText => User != null && (HasUserDetailLoaded || User.FavoriteCount > 0) ? User.FavoriteCount.ToString("N0", CultureInfo.InvariantCulture) : "—";

	public string CommentCountText => User != null && (HasUserDetailLoaded || User.CommentCount > 0) ? User.CommentCount.ToString("N0", CultureInfo.InvariantCulture) : "—";

	public string PostUpdateCountText => User != null ? User.PostUpdateCount.ToString("N0", CultureInfo.InvariantCulture) : "—";

	public bool HasUserFeedback => User != null && (User.PositiveFeedbackCount > 0 || User.NeutralFeedbackCount > 0 || User.NegativeFeedbackCount > 0);

	public string UserFeedbackText => User == null ? string.Empty : $"+{User.PositiveFeedbackCount} / {User.NeutralFeedbackCount} / -{User.NegativeFeedbackCount}";

	private string? EffectiveCreatorName => Comment.CreatorName.NotBlankCheck() ?? User?.Name.NotBlankCheck();

	public string? UserUploadsSearchTag => PostHeaderInfoFormatter.BuildUserSearchTag(EffectiveCreatorName, Comment.CreatorId);

	public string? UserFavoritesSearchTag => PostHeaderInfoFormatter.BuildUserFavoritesSearchTag(EffectiveCreatorName, Comment.CreatorId);

	public string? UserProfileUrl => Comment.CreatorId > 0 ? $"https://{E621API.GetHost(ModuleType)}/users/{Comment.CreatorId}" : null;

	public string SearchUploadsToolTip => UserUploadsSearchTag is string tag
		? LocalizationService.Instance.Format(LocKeys.E621_Comment_SearchUploadsToolTip, tag)
		: LocalizationService.Instance.GetString(LocKeys.E621_Comment_UserUnavailable);

	public string SearchFavoritesToolTip => UserFavoritesSearchTag is string tag
		? LocalizationService.Instance.Format(
			User?.EnablePrivacyMode == true
				? LocKeys.E621_Comment_SearchFavoritesPrivateToolTip
				: LocKeys.E621_Comment_SearchFavoritesToolTip,
			tag)
		: LocalizationService.Instance.GetString(LocKeys.E621_Comment_UserUnavailable);

	public string? RoleBadgeText {
		get {
			if (User?.IsBanned == true) {
				return LocalizationService.Instance.GetString(LocKeys.E621_Comment_Banned);
			}
			string? level = User?.LevelString?.Trim();
			if (string.IsNullOrEmpty(level) || string.Equals(level, "Member", StringComparison.OrdinalIgnoreCase)) {
				return null;
			}
			return LocalizeUserLevel(level);
		}
	}

	public bool HasRoleBadge => !string.IsNullOrEmpty(RoleBadgeText);

	public string AuthorToolTip => LocalizationService.Instance.Format(
		LocKeys.E621_Comment_AuthorToolTip,
		CreatorDisplayName,
		LocalizeUserLevel(User?.LevelString.NotBlankCheck() ?? "Member"),
		Comment.CreatorId);

	public bool IsLoggedIn => PostInteractionService.IsLoggedIn(ModuleType);

	public bool IsRawMode {
		get => GetProperty(() => IsRawMode);
		set => SetProperty(() => IsRawMode, value);
	}

	public string RelativeTimeText => FormatRelativeTime(Comment.CreatedAt, DateTime.UtcNow);

	public string FullTimestampToolTip {
		get {
			string created = Comment.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
			if (!IsEdited) {
				return created;
			}
			string updated = Comment.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
			return LocalizationService.Instance.Format(LocKeys.E621_Comment_EditedToolTip, created, updated);
		}
	}

	internal static string FormatRelativeTime(DateTime createdAt, DateTime utcNow) {
		LocalizationService loc = LocalizationService.Instance;
		DateTime createdUtc = createdAt.Kind == DateTimeKind.Utc ? createdAt : createdAt.ToUniversalTime();
		TimeSpan elapsed = utcNow - createdUtc;
		if (elapsed.TotalSeconds < 60) {
			return loc.GetString(LocKeys.E621_Header_JustNow);
		}
		if (elapsed.TotalMinutes < 60) {
			return loc.Format(LocKeys.E621_Header_MinutesAgo, (int)elapsed.TotalMinutes);
		}
		if (elapsed.TotalHours < 24) {
			return loc.Format(LocKeys.E621_Header_HoursAgo, (int)elapsed.TotalHours);
		}
		if (elapsed.TotalDays < 30) {
			return loc.Format(LocKeys.E621_Header_DaysAgo, (int)elapsed.TotalDays);
		}
		DateTime local = createdUtc.ToLocalTime();
		DateTime nowLocal = utcNow.ToLocalTime();
		string format = loc.GetString(local.Year == nowLocal.Year
			? LocKeys.E621_Comment_DateSameYearFormat
			: LocKeys.E621_Comment_DateOtherYearFormat);
		return local.ToString(format, CultureInfo.InvariantCulture);
	}

	internal static string FormatJoinedSummary(DateTime? createdAt, DateTime utcNow) {
		if (!createdAt.HasValue || createdAt.Value.Year < 2000) {
			return string.Empty;
		}

		LocalizationService loc = LocalizationService.Instance;
		DateTime createdUtc = createdAt.Value.Kind == DateTimeKind.Utc ? createdAt.Value : createdAt.Value.ToUniversalTime();
		DateTime local = createdUtc.ToLocalTime();
		TimeSpan elapsed = utcNow - createdUtc;
		string age;
		if (elapsed.TotalDays < 1) {
			age = loc.GetString(LocKeys.E621_Comment_Today);
		} else if (elapsed.TotalDays < 30) {
			age = loc.Format(LocKeys.E621_Header_DaysAgo, (int)elapsed.TotalDays);
		} else if (elapsed.TotalDays < 365) {
			age = loc.Format(LocKeys.E621_Header_MonthsAgo, (int)(elapsed.TotalDays / 30));
		} else {
			age = loc.Format(LocKeys.E621_Header_YearsAgo, (int)(elapsed.TotalDays / 365));
		}

		return loc.Format(LocKeys.E621_Comment_JoinedSummary, local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), age);
	}

	internal static string FormatJoinedToolTip(DateTime? createdAt, DateTime nowLocal) {
		if (!createdAt.HasValue || createdAt.Value.Year < 2000) {
			return string.Empty;
		}

		DateTime local = createdAt.Value.Kind == DateTimeKind.Utc ? createdAt.Value.ToLocalTime() : createdAt.Value;
		int days = Math.Max(0, (int)(nowLocal.Date - local.Date).TotalDays);
		return LocalizationService.Instance.Format(
			LocKeys.E621_Comment_JoinedToolTip,
			local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
			days);
	}

	internal static string FormatDTextQuote(string authorName, int creatorId, string? body) {
		string safeAuthor = string.IsNullOrWhiteSpace(authorName) ? $"User #{creatorId}" : authorName.Replace("\"", "'").Trim();
		string trimmedBody = (body ?? string.Empty).Trim();
		return creatorId > 0
			? $"[quote]\"{safeAuthor}\":/users/{creatorId} said:\n{trimmedBody}\n[/quote]\n\n"
			: $"[quote]{safeAuthor} said:\n{trimmedBody}\n[/quote]\n\n";
	}

	public int Score {
		get => GetProperty(() => Score);
		set {
			if (SetProperty(() => Score, value)) {
				Comment.Score = value;
			}
		}
	}

	public int OurScore {
		get => GetProperty(() => OurScore);
		set {
			if (SetProperty(() => OurScore, value)) {
				RaisePropertyChanged(() => HasVotedUp);
				RaisePropertyChanged(() => HasVotedDown);
			}
		}
	}

	public bool HasVotedUp => OurScore > 0;
	public bool HasVotedDown => OurScore < 0;

	public E621Post? Avatar {
		get => GetProperty(() => Avatar);
		set {
			if (SetProperty(() => Avatar, value)) {
				RaiseUserCardProperties();
			}
		}
	}

	public E621User? User {
		get => GetProperty(() => User);
		set {
			if (SetProperty(() => User, value)) {
				RaiseUserCardProperties();
			}
		}
	}

	public BitmapImage? BitmapImage {
		get => GetProperty(() => BitmapImage);
		set {
			if (SetProperty(() => BitmapImage, value)) {
				RaisePropertyChanged(() => HasAvatarImage);
				RaisePropertyChanged(() => HasVisibleAvatarImage);
			}
		}
	}

	public LoadingStatus LoadingStatus { get; } = new();
	private BitmapCacheItem? bitmapCacheItem;
	private IDisposable? avatarPin;
	private bool loadRequested;

	public void RequestLoad() {
		if (IsDisposed || loadRequested) {
			return;
		}

		loadRequested = true;
		LoadingStatus.Initialize();
		CommentAvatarService.Enqueue(this);
	}

	internal void ApplyAvatarData(E621User? user, E621Post? avatar) {
		if (IsDisposed) {
			return;
		}

		User = user;
		Avatar = avatar;

		string? avatarUrl = Avatar?.Preview?.URL.NotBlankCheck()
			?? Avatar?.Sample?.URL.NotBlankCheck()
			?? (Avatar != null && !Avatar.GetFileType().IsVideo() ? Avatar.File?.URL.NotBlankCheck() : null);
		if (avatarUrl.IsBlank()) {
			LoadingStatus.Done();
			return;
		}

		UnbindAvatar();
		bitmapCacheItem = BitmapCacheService.Get(avatarUrl, E621MediaCacheKeys.For(Avatar, E621MediaCacheKeys.Preview, avatarUrl));
		if (bitmapCacheItem.IsNull) {
			LoadingStatus.Done();
			return;
		}

		bitmapCacheItem.Updated += AvatarUpdated;
		bitmapCacheItem.Initialize(MediaDownloadPriority.Deferred);
		if (bitmapCacheItem.HasCompleted) {
			ApplyAvatar(bitmapCacheItem);
		}
	}

	private void AvatarUpdated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!args.HasCompleted && !args.HasError) {
			return;
		}

		sender.Updated -= AvatarUpdated;
		if (IsDisposed) {
			return;
		}

		if (args.HasCompleted) {
			ApplyAvatar(sender);
		} else if (args.HasError) {
			LoadingStatus.Error(args.Exception?.Message ?? LocalizationService.Instance.GetString(LocKeys.E621_Comment_LoadingError));
		}
	}

	private void ApplyAvatar(BitmapCacheItem item) {
		item.Updated -= AvatarUpdated;
		avatarPin?.Dispose();
		avatarPin = item.Pin();
		BitmapImage = item.Image ?? item.GifImage?.GetPreviewBitmap();
		LoadingStatus.Done();
	}

	private void UnbindAvatar() {
		bitmapCacheItem?.Updated -= AvatarUpdated;
		bitmapCacheItem = null;
		avatarPin?.Dispose();
		avatarPin = null;
	}

	private AsyncCommand? voteUpCommand;
	public IDelegateCommand VoteUpCommand => voteUpCommand ??= new AsyncCommand(() => VoteAsync(1), CanVote);

	private AsyncCommand? voteDownCommand;
	public IDelegateCommand VoteDownCommand => voteDownCommand ??= new AsyncCommand(() => VoteAsync(-1), CanVote);

	private DelegateCommand? copyCommentCommand;
	public IDelegateCommand CopyCommentCommand => copyCommentCommand ??= new DelegateCommand(CopyComment);

	private void CopyComment() {
		string body = Comment.Body ?? string.Empty;
		if (body.IsNotBlank()) {
			body.CopyToClipboard();
			onToast?.Invoke(LocalizationService.Instance.GetString(LocKeys.E621_Comment_CopiedCommentToast));
		}
	}

	private DelegateCommand? quoteReplyCommand;
	public IDelegateCommand QuoteReplyCommand => quoteReplyCommand ??= new DelegateCommand(QuoteReply, CanQuoteReply);

	private bool CanQuoteReply() => !IsDisposed && IsLoggedIn && onQuoteReply != null;

	private void QuoteReply() {
		if (CanQuoteReply()) {
			onQuoteReply!(this);
		}
	}

	private bool CanVote() => !IsDisposed && !voting && PostInteractionService.IsLoggedIn(ModuleType);

	private async Task VoteAsync(int requested) {
		if (!CanVote()) {
			return;
		}

		voting = true;
		RaiseVoteCommands();
		int previousScore = Score;
		int previousOur = OurScore;
		int nextOur = OurScore == requested ? 0 : requested;
		Score += nextOur - OurScore;
		OurScore = nextOur;
		try {
			E621Vote? result = await PostInteractionService.VoteCommentAsync(Comment.Id, ModuleType, requested);
			if (result == null) {
				Score = previousScore;
				OurScore = previousOur;
			} else {
				Score = result.Score;
				OurScore = result.OurScore;
			}
		} finally {
			voting = false;
			RaiseVoteCommands();
		}
	}

	private void OnLoginChanged(E621User? user, E621Post? avatar) {
		RaisePropertyChanged(() => IsLoggedIn);
		RaiseVoteCommands();
		quoteReplyCommand?.RaiseCanExecuteChanged();
	}

	private void RaiseVoteCommands() {
		voteUpCommand?.RaiseCanExecuteChanged();
		voteDownCommand?.RaiseCanExecuteChanged();
	}

	internal void ApplyUserDetail(E621User user, bool isDetailed) {
		if (IsDisposed) {
			return;
		}

		if (isDetailed) {
			HasUserDetailLoaded = true;
		}
		User = user;
		RaiseUserCardProperties();
	}

	internal void SetUserDetailLoading(bool loading) {
		if (!IsDisposed) {
			IsUserDetailLoading = loading;
		}
	}

	public void RefreshLocalization() {
		RaisePropertyChanged(() => CreatorIdLabel);
		RaisePropertyChanged(() => RelativeTimeText);
		RaisePropertyChanged(() => FullTimestampToolTip);
		RaiseUserCardProperties();
	}

	private void RaiseUserCardProperties() {
		RaisePropertyChanged(() => CreatorDisplayName);
		RaisePropertyChanged(() => RoleBadgeText);
		RaisePropertyChanged(() => HasRoleBadge);
		RaisePropertyChanged(() => IsUserBanned);
		RaisePropertyChanged(() => DisplayLevelText);
		RaisePropertyChanged(() => IsElevatedRole);
		RaisePropertyChanged(() => AuthorToolTip);
		RaisePropertyChanged(() => ResolvedAvatarPostId);
		RaisePropertyChanged(() => HasAvatarPost);
		RaisePropertyChanged(() => AvatarPostIdLabel);
		RaisePropertyChanged(() => AvatarToolTip);
		RaisePropertyChanged(() => HasJoinedDate);
		RaisePropertyChanged(() => JoinedSummaryText);
		RaisePropertyChanged(() => JoinedToolTip);
		RaisePropertyChanged(() => UploadCountText);
		RaisePropertyChanged(() => FavoriteCountText);
		RaisePropertyChanged(() => CommentCountText);
		RaisePropertyChanged(() => PostUpdateCountText);
		RaisePropertyChanged(() => HasUserFeedback);
		RaisePropertyChanged(() => UserFeedbackText);
		RaisePropertyChanged(() => UserUploadsSearchTag);
		RaisePropertyChanged(() => UserFavoritesSearchTag);
		RaisePropertyChanged(() => UserProfileUrl);
		RaisePropertyChanged(() => SearchUploadsToolTip);
		RaisePropertyChanged(() => SearchFavoritesToolTip);
		openAvatarPostCommand?.RaiseCanExecuteChanged();
		searchUserUploadsCommand?.RaiseCanExecuteChanged();
		searchUserFavoritesCommand?.RaiseCanExecuteChanged();
		copyUsernameCommand?.RaiseCanExecuteChanged();
		copyUserIdCommand?.RaiseCanExecuteChanged();
		copyUserProfileUrlCommand?.RaiseCanExecuteChanged();
		openUserProfileInBrowserCommand?.RaiseCanExecuteChanged();
	}

	private DelegateCommand? openAuthorPopupCommand;
	public IDelegateCommand OpenAuthorPopupCommand => openAuthorPopupCommand ??= new DelegateCommand(OpenAuthorPopup);

	private void OpenAuthorPopup() {
		if (!IsDisposed) {
			CommentAvatarService.EnsureUserDetail(this);
		}
	}

	private DelegateCommand? openAvatarPostCommand;
	public IDelegateCommand OpenAvatarPostCommand => openAvatarPostCommand ??= new DelegateCommand(OpenAvatarPost, () => !IsDisposed && HasAvatarPost && onOpenPostById != null);

	private void OpenAvatarPost() {
		if (!IsDisposed && ResolvedAvatarPostId is int id && onOpenPostById != null) {
			onOpenPostById(id);
		}
	}

	private DelegateCommand? searchUserUploadsCommand;
	public IDelegateCommand SearchUserUploadsCommand => searchUserUploadsCommand ??= new DelegateCommand(SearchUserUploads, () => !IsDisposed && UserUploadsSearchTag != null && onSearchTags != null);

	private void SearchUserUploads() {
		if (!IsDisposed && UserUploadsSearchTag is string tag && onSearchTags != null) {
			onSearchTags([tag]);
		}
	}

	private DelegateCommand? searchUserFavoritesCommand;
	public IDelegateCommand SearchUserFavoritesCommand => searchUserFavoritesCommand ??= new DelegateCommand(SearchUserFavorites, () => !IsDisposed && UserFavoritesSearchTag != null && onSearchTags != null);

	private void SearchUserFavorites() {
		if (!IsDisposed && UserFavoritesSearchTag is string tag && onSearchTags != null) {
			onSearchTags([tag]);
		}
	}

	private DelegateCommand? copyUsernameCommand;
	public IDelegateCommand CopyUsernameCommand => copyUsernameCommand ??= new DelegateCommand(CopyUsername, () => !IsDisposed && EffectiveCreatorName != null);

	private void CopyUsername() {
		if (EffectiveCreatorName is string name) {
			name.CopyToClipboard();
			onToast?.Invoke(LocalizationService.Instance.Format(LocKeys.E621_Comment_CopiedUsernameToast, name));
		}
	}

	private DelegateCommand? copyUserIdCommand;
	public IDelegateCommand CopyUserIdCommand => copyUserIdCommand ??= new DelegateCommand(CopyUserId, () => !IsDisposed && Comment.CreatorId > 0);

	private void CopyUserId() {
		if (Comment.CreatorId > 0) {
			Comment.CreatorId.ToString(CultureInfo.InvariantCulture).CopyToClipboard();
			onToast?.Invoke(LocalizationService.Instance.Format(LocKeys.E621_Comment_CopiedUserIdToast, Comment.CreatorId));
		}
	}

	private DelegateCommand? copyUserProfileUrlCommand;
	public IDelegateCommand CopyUserProfileUrlCommand => copyUserProfileUrlCommand ??= new DelegateCommand(CopyUserProfileUrl, () => !IsDisposed && UserProfileUrl != null);

	private void CopyUserProfileUrl() {
		if (UserProfileUrl is string url) {
			url.CopyToClipboard();
			onToast?.Invoke(LocalizationService.Instance.GetString(LocKeys.E621_Comment_CopiedProfileLinkToast));
		}
	}

	private DelegateCommand? openUserProfileInBrowserCommand;
	public IDelegateCommand OpenUserProfileInBrowserCommand => openUserProfileInBrowserCommand ??= new DelegateCommand(OpenUserProfileInBrowser, () => !IsDisposed && UserProfileUrl != null);

	private void OpenUserProfileInBrowser() {
		if (UserProfileUrl is string url) {
			url.OpenInBrowser();
		}
	}

	public void Dispose() {
		IsDisposed = true;
		if (userService != null) {
			userService.LoginChanged -= OnLoginChanged;
		}
		UnbindAvatar();
	}
}
