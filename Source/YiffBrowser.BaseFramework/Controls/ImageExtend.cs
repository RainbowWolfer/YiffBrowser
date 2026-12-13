using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using XamlAnimatedGif;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Controls;

public class ImageExtend : Image {

	static ImageExtend() => VisibilityProperty.OverrideMetadata(
			typeof(ImageExtend),
			new FrameworkPropertyMetadata(
				AppConfig.SafeMode ? Visibility.Hidden : Visibility.Visible,
				null,
				CoerceVisibility));

	private static object CoerceVisibility(DependencyObject d, object baseValue) => AppConfig.SafeMode ? Visibility.Hidden : baseValue;

	private GifImage? loadedGif;
	private bool wasUnloaded;

	public ImageExtend() {
		Loaded += (_, _) => {
			if (wasUnloaded) {
				wasUnloaded = false;
				RestoreSource();
			} else if (GifImage != null && !ReferenceEquals(loadedGif, GifImage)) {
				LoadGif(GifImage);
			} else if (BitmapImage != null && !ReferenceEquals(Source, BitmapImage)) {
				LoadBitmap(BitmapImage);
			} else {
				ImageExtension.SyncPlayback(this);
			}
		};
		Unloaded += (_, _) => {
			wasUnloaded = true;
			AnimationBehavior.GetAnimator(this)?.Pause();
		};
		IsVisibleChanged += (_, _) => ImageExtension.SyncPlayback(this);
		// The animator is created asynchronously after SourceStream is set; sync once it exists.
		AnimationBehavior.AddLoadedHandler(this, (_, _) => ImageExtension.SyncPlayback(this));
	}

	private void RestoreSource() {
		if (GifImage != null) {
			LoadGif(GifImage);
		} else if (BitmapImage != null) {
			LoadBitmap(BitmapImage);
		}
	}

	public BitmapImage BitmapImage {
		get => (BitmapImage)GetValue(BitmapImageProperty);
		set => SetValue(BitmapImageProperty, value);
	}

	public static readonly DependencyProperty BitmapImageProperty = DependencyProperty.Register(
		nameof(BitmapImage),
		typeof(BitmapImage),
		typeof(ImageExtend),
		new PropertyMetadata(null, OnBitmapImageChanged, BitmapImageCoerce)
	);

	private static void OnBitmapImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		ImageExtend control = (ImageExtend)d;
		if (e.NewValue is BitmapImage bitmap) {
			control.LoadBitmap(bitmap);
		} else if (e.OldValue != null && control.GifImage == null) {
			control.Clear();
		}
	}


	private static object BitmapImageCoerce(DependencyObject d, object baseValue) => baseValue;



	public GifImage GifImage {
		get => (GifImage)GetValue(GifImageProperty);
		set => SetValue(GifImageProperty, value);
	}

	public static readonly DependencyProperty GifImageProperty = DependencyProperty.Register(
		nameof(GifImage),
		typeof(GifImage),
		typeof(ImageExtend),
		new PropertyMetadata(null, OnGifImageChanged, GifImageCoerce)
	);

	private static void OnGifImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		ImageExtend control = (ImageExtend)d;
		if (e.NewValue is GifImage gif) {
			control.LoadGif(gif);
		} else if (e.OldValue != null && control.BitmapImage == null) {
			control.Clear();
		}
	}

	private static object GifImageCoerce(DependencyObject d, object baseValue) => baseValue;


	private void LoadGif(GifImage gifImage) {
		MemoryStream? stream = gifImage.GetMemoryStream();
		if (stream == null) {
			return;
		}

		loadedGif = gifImage;
		ClearValue(AnimationBehavior.SourceStreamProperty);
		Source = null;

		// Unset (null) = full preview etc.: always auto-start. List modes are resolved by ShouldPlay.
		GifAutoPlayType? type = ImageExtension.GetGifAutoPlayType(this);
		AnimationBehavior.SetAutoStart(this, type is null || ImageExtension.ShouldPlay(this));
		AnimationBehavior.SetSourceStream(this, stream);
	}

	private void LoadBitmap(BitmapImage bitmapImage) {
		loadedGif = null;
		ClearValue(AnimationBehavior.SourceStreamProperty);
		// Same BitmapImage instance is a no-op after visual-tree detach; MIL drops the composition
		// and the Image stays blank until Source is cleared and set again.
		Source = null;
		Source = bitmapImage;
	}

	public void Clear() {
		loadedGif = null;
		ClearValue(AnimationBehavior.SourceStreamProperty);
		Source = null;
	}
}
