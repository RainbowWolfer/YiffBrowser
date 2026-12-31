﻿using RW.Common;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Models;

public class PostImageLoader : IDisposable {

	public event TypedEventHandler<PostImageLoader, BitmapImage?>? ImageChanged;
	public event TypedEventHandler<PostImageLoader, GifImage?>? ImageGifChanged;

	public event TypedEventHandler<BitmapCacheItem, CacheLoadingModel>? Progress;

	public BitmapCacheItem Preview { get; }
	public BitmapCacheItem Sample { get; }

	public bool GettingFile { get; private set; }

	private MediaDownloadPriority lastPriority = MediaDownloadPriority.Visible;

	private static bool LoadSample =>
		AppSettingsService.Instance.Model.PreviewQuality == PreviewQuality.Sample;

	public PostImageLoader(E621Post post, bool subscribeImmediately = true) {
		Preview = BitmapCacheService.Get(post.Preview?.URL, E621MediaCacheKeys.For(post, E621MediaCacheKeys.Preview, post.Preview?.URL));
		BitmapCacheItem resolvedSample = BitmapCacheService.Get(post.Sample?.URL, E621MediaCacheKeys.For(post, E621MediaCacheKeys.Sample, post.Sample?.URL));
		Sample = ReferenceEquals(resolvedSample, Preview) ? BitmapCacheItem.Null : resolvedSample;

		if (subscribeImmediately) {
			EnsureSubscribed();
		}
	}

	/// <summary>
	/// The cache items live in a static pool, so staying subscribed keeps this loader (and the
	/// card owning it) alive forever. Owners must dispose instead of relying on the GC.
	/// </summary>
	public void Dispose() {
		if (disposed) {
			return;
		}

		disposed = true;
		DetachSubscriptions();

		ImageChanged = null;
		ImageGifChanged = null;
		Progress = null;
	}

	private bool disposed;
	private bool isSubscribed;
	public bool IsSubscribed => isSubscribed;

	public void EnsureSubscribed() {
		if (disposed || isSubscribed) {
			return;
		}
		isSubscribed = true;
		Preview.Updated += Preview_Updated;
		Sample.Updated += Sample_Updated;
	}

	private void DetachSubscriptions() {
		if (!isSubscribed) {
			return;
		}
		isSubscribed = false;
		Preview.Updated -= Preview_Updated;
		Sample.Updated -= Sample_Updated;
	}

	public string GetTierLabel(BitmapCacheItem item) =>
		LocalizationService.Instance.GetEnumDisplay(ReferenceEquals(item, Sample) ? PreviewQuality.Sample : PreviewQuality.Preview);

	private void Preview_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (disposed) {
			return;
		}

		bool sampleAlreadyDone = LoadSample && Sample.HasCompleted;
		if (!sampleAlreadyDone) {
			Progress?.Invoke(sender, args);
		}

		if (args.HasCompleted) {
			if (!sampleAlreadyDone) {
				RaiseImageChanged(sender);
			}
			if (LoadSample && !Sample.IsNull && !sampleAlreadyDone) {
				Sample.Initialize(lastPriority);
			}
		} else if (args.HasError && LoadSample && !Sample.IsNull && !Sample.HasCompleted) {
			// Fall back to Sample if Preview failed.
			Sample.Initialize(lastPriority);
		}
	}

	private void Sample_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (disposed) {
			return;
		}

		if (args.HasError && Preview.HasCompleted) {
			// Preview is already visible; treat Sample failure gracefully as completed preview.
			Progress?.Invoke(Preview, new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed));
			return;
		}

		Progress?.Invoke(sender, args);
		if (args.HasCompleted) {
			RaiseImageChanged(sender);
		}
	}

	/// <summary>
	/// Immediately displays any already-decoded cached image (e.g. a post already viewed in another tab)
	/// without waiting for a viewport visibility pass.
	/// </summary>
	public bool TryApplyCachedImmediately() {
		if (disposed) {
			return false;
		}

		EnsureSubscribed();
		if (LoadSample && Sample.HasCompleted) {
			Progress?.Invoke(Sample, new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed));
			RaiseImageChanged(Sample);
			return true;
		}

		if (Preview.HasCompleted) {
			RaiseImageChanged(Preview);
			if (!LoadSample || Sample.IsNull) {
				Progress?.Invoke(Preview, new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed));
			}
			return true;
		}

		return false;
	}

	public void Initialize(MediaDownloadPriority priority = MediaDownloadPriority.Visible) {
		if (disposed) {
			return;
		}

		EnsureSubscribed();
		lastPriority = priority;
		if (LoadSample && Sample.HasCompleted) {
			Progress?.Invoke(Sample, new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed));
			RaiseImageChanged(Sample);
			return;
		}

		if (Preview.HasCompleted) {
			RaiseImageChanged(Preview);
			if (LoadSample && !Sample.IsNull) {
				Sample.Initialize(priority);
			} else {
				Progress?.Invoke(Preview, new CacheLoadingModel(true, false, true, 100, null, CacheLoadingStage.Completed));
			}
			return;
		}

		if (Preview.IsNull) {
			if (!Sample.IsNull) {
				Sample.Initialize(priority);
			} else {
				Progress?.Invoke(Preview, new CacheLoadingModel(true, true, false, 0, new InvalidOperationException("No preview URL available."), CacheLoadingStage.Error));
			}
			return;
		}

		Preview.Initialize(priority);
	}

	public void Retry() {
		if (disposed) {
			return;
		}

		if (Preview.HasError) {
			Preview.Clear();
		}
		if (Sample.HasError) {
			Sample.Clear();
		}
		Initialize(lastPriority);
	}

	public void Pause() {
		Preview.CancelIfLoading(onlyIfSingleSubscriber: true);
		Sample.CancelIfLoading(onlyIfSingleSubscriber: true);
	}

	/// <summary>
	/// Cancels pending downloads and detaches cache subscriptions for far-offscreen cards so
	/// <see cref="MediaMemoryCache"/> can evict decoded bitmaps under memory pressure.
	/// </summary>
	public void SuspendOffscreen() {
		Pause();
		DetachSubscriptions();
	}

	private void RaiseImageChanged(BitmapCacheItem item) {
		if (item.IsGif) {
			ImageGifChanged?.Invoke(this, item.GifImage);
		} else {
			ImageChanged?.Invoke(this, item.Image);
		}
	}

}
