using DevExpress.Mvvm;
using RW.Common.Helpers;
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
	private bool voting;

	public E621CommentViewModel(E621Comment comment, ModuleType moduleType) {
		Comment = comment;
		ModuleType = moduleType;
		Score = comment.Score;
		userService = E621UserService.GetUserService(moduleType);
		userService.LoginChanged += OnLoginChanged;
	}

	public ModuleType ModuleType { get; }
	public E621Comment Comment { get; }

	public bool IsDisposed { get; private set; }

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
		set => SetProperty(() => User, value);
	}

	public BitmapImage? BitmapImage {
		get => GetProperty(() => BitmapImage);
		set => SetProperty(() => BitmapImage, value);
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

	private void OnLoginChanged(E621User? user, E621Post? avatar) => RaiseVoteCommands();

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
