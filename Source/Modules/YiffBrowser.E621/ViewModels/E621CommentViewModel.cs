using DevExpress.Mvvm;
using YiffBrowser.BaseFramework.ViewModels;
using RW.Common.Helpers;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Enums;

namespace YiffBrowser.E621.ViewModels;

public class E621CommentViewModel(E621Comment comment, ModuleType moduleType) : BindableBase, IDisposable {
	public ModuleType ModuleType { get; } = moduleType;
	public E621Comment Comment { get; } = comment;

	public bool IsDisposed { get; private set; }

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
		BitmapImage = item.Image;
		LoadingStatus.Done();
	}

	private void UnbindAvatar() {
		if (bitmapCacheItem != null) {
			bitmapCacheItem.Updated -= AvatarUpdated;
			bitmapCacheItem = null;
		}
	}

	public void Dispose() {
		IsDisposed = true;
		UnbindAvatar();
	}
}
