using RW.Common;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Enums;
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

	public PostImageLoader(E621Post post) {
		Preview = BitmapCacheService.Get(post.Preview?.URL, E621MediaCacheKeys.For(post, E621MediaCacheKeys.Preview, post.Preview?.URL));
		Sample = BitmapCacheService.Get(post.Sample?.URL, E621MediaCacheKeys.For(post, E621MediaCacheKeys.Sample, post.Sample?.URL));

		Preview.Updated += Preview_Updated;
		Sample.Updated += Sample_Updated;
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

		Preview.Updated -= Preview_Updated;
		Sample.Updated -= Sample_Updated;

		ImageChanged = null;
		ImageGifChanged = null;
		Progress = null;
	}

	private bool disposed;

	private void Preview_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		Progress?.Invoke(sender, args);
		if (args.HasCompleted) {
			if (!(LoadSample && Sample.HasCompleted)) {
				RaiseImageChanged(sender);
			}
			if (LoadSample) {
				Sample.Initialize(lastPriority);
			}
		}
	}

	private void Sample_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		Progress?.Invoke(sender, args);
		if (args.HasCompleted) {
			RaiseImageChanged(sender);
		}
	}

	public void Initialize(MediaDownloadPriority priority = MediaDownloadPriority.Visible) {
		lastPriority = priority;
		if (LoadSample && Sample.HasCompleted) {
			Progress?.Invoke(Sample, new CacheLoadingModel(true, false, true, 100));
			RaiseImageChanged(Sample);
			return;
		}

		if (Preview.HasCompleted) {
			Progress?.Invoke(Preview, new CacheLoadingModel(true, false, true, 100));
			RaiseImageChanged(Preview);
			if (LoadSample) {
				Sample.Initialize(priority);
			}
			return;
		}

		Preview.Initialize(priority);
	}

	public void Pause() {
		Preview.CancelIfLoading(onlyIfSingleSubscriber: true);
		Sample.CancelIfLoading(onlyIfSingleSubscriber: true);
	}

	private void RaiseImageChanged(BitmapCacheItem item) {
		if (item.IsGif) {
			ImageGifChanged?.Invoke(this, item.GifImage);
		} else {
			ImageChanged?.Invoke(this, item.Image);
		}
	}

}
