using DevExpress.Mvvm;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Globalization;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.ViewModels;

public class E621CommentViewModel : BindableBase, IDisposable {
	private readonly E621UserService userService;
	private readonly int postUploaderId;
	private readonly Action<string>? onToast;
	private readonly Action<E621CommentViewModel>? onQuoteReply;
	private bool voting;

	public E621CommentViewModel(
		E621Comment comment,
		ModuleType moduleType,
		int postUploaderId = 0,
		Action<string>? onToast = null,
		Action<E621CommentViewModel>? onQuoteReply = null
	) {
		Comment = comment;
		ModuleType = moduleType;
		this.postUploaderId = postUploaderId;
		this.onToast = onToast;
		this.onQuoteReply = onQuoteReply;
		Score = comment.Score;
		userService = E621UserService.GetUserService(moduleType);
		userService.LoginChanged += OnLoginChanged;
	}

	public ModuleType ModuleType { get; }
	public E621Comment Comment { get; }

	public bool IsDisposed { get; private set; }

	public string CreatorDisplayName => Comment.CreatorName.NotBlankCheck() ?? (User?.Name.NotBlankCheck() ?? $"User #{Comment.CreatorId}");

	public bool IsPostUploader => postUploaderId > 0 && Comment.CreatorId > 0 && Comment.CreatorId == postUploaderId;

	public bool IsSticky => Comment.IsSticky;

	public bool IsEdited => Comment.UpdatedAt > Comment.CreatedAt.AddMinutes(1);

	public bool HasAvatarImage => BitmapImage != null;

	public string? RoleBadgeText {
		get {
			if (User?.IsBanned == true) {
				return "Banned";
			}
			string? level = User?.LevelString?.Trim();
			if (string.IsNullOrEmpty(level) || string.Equals(level, "Member", StringComparison.OrdinalIgnoreCase)) {
				return null;
			}
			return level;
		}
	}

	public bool HasRoleBadge => !string.IsNullOrEmpty(RoleBadgeText);

	public string AuthorToolTip => $"{CreatorDisplayName} · {User?.LevelString.NotBlankCheck() ?? "Member"} (#{Comment.CreatorId})";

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
			return $"{created}\nEdited: {updated}";
		}
	}

	internal static string FormatRelativeTime(DateTime createdAt, DateTime utcNow) {
		DateTime createdUtc = createdAt.Kind == DateTimeKind.Utc ? createdAt : createdAt.ToUniversalTime();
		TimeSpan elapsed = utcNow - createdUtc;
		if (elapsed.TotalSeconds < 60) {
			return "just now";
		}
		if (elapsed.TotalMinutes < 60) {
			return $"{(int)elapsed.TotalMinutes}m ago";
		}
		if (elapsed.TotalHours < 24) {
			return $"{(int)elapsed.TotalHours}h ago";
		}
		if (elapsed.TotalDays < 30) {
			return $"{(int)elapsed.TotalDays}d ago";
		}
		DateTime local = createdUtc.ToLocalTime();
		DateTime nowLocal = utcNow.ToLocalTime();
		return local.Year == nowLocal.Year
			? local.ToString("MMM d", CultureInfo.InvariantCulture)
			: local.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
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
		set => SetProperty(() => Avatar, value);
	}

	public E621User? User {
		get => GetProperty(() => User);
		set {
			if (SetProperty(() => User, value)) {
				RaisePropertyChanged(() => CreatorDisplayName);
				RaisePropertyChanged(() => RoleBadgeText);
				RaisePropertyChanged(() => HasRoleBadge);
				RaisePropertyChanged(() => AuthorToolTip);
			}
		}
	}

	public BitmapImage? BitmapImage {
		get => GetProperty(() => BitmapImage);
		set {
			if (SetProperty(() => BitmapImage, value)) {
				RaisePropertyChanged(() => HasAvatarImage);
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

		string? avatarUrl = Avatar?.Preview?.URL.NotBlankCheck() ?? Avatar?.Sample?.URL;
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
			LoadingStatus.Error(args.Exception?.Message ?? "Loading Error");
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
			onToast?.Invoke("Copied comment");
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

	public void Dispose() {
		IsDisposed = true;
		userService.LoginChanged -= OnLoginChanged;
		UnbindAvatar();
	}
}
