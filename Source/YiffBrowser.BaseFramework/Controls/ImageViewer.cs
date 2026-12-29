using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.BaseFramework.Controls;

[TemplatePart(Name = ElementPanelMain, Type = typeof(Panel))]
[TemplatePart(Name = ElementImageMain, Type = typeof(Image))]
public class ImageViewer : Control, IDisposable {

	static ImageViewer() => DefaultStyleKeyProperty.OverrideMetadata(typeof(ImageViewer), new FrameworkPropertyMetadata(typeof(ImageViewer)));

	#region Constants

	private const string ElementPanelMain = "PART_PanelMain";
	private const string ElementImageMain = "PART_ImageMain";
	private const double ZoomPerNotch = 1.15;
	private const double MaxScaleOfOriginal = 16;
	private const double FitEpsilon = 0.02;
	private const double DoubleTapMaxDelayMs = 350;
	private const double DoubleTapMaxHoldMs = 250;
	private const double DoubleTapMaxDistance = 28.0;
	private const double TapMoveThreshold = 10.0;
	private const double SmoothPanDecayRate = 20.0;
	private const double SmoothPanSnapEpsilon = 0.5;

	#endregion Constants

	#region Data

	private Panel? _panelMain;
	private ImageExtend? _imageMain;
	private ScaleTransform? _flipTransform;

	private Thickness _imgActualMargin;
	private double _imgActualRotate;
	private double _imgActualScale = 1;
	private Point _imgCurrentPoint;
	private bool _imgIsMouseDown;
	private Thickness _imgMouseDownMargin;
	private Point _imgMouseDownPoint;

	private bool _isLoaded;
	private bool _needsFit;
	private Size _lastViewportSize;
	private ImageViewportState? _pendingRestoreViewport;
	private MouseBinding? _mouseMoveBinding;

	private readonly HashSet<int> _activeTouchIds = [];
	private int? _tapTouchId;
	private Point _tapDownPoint;
	private long _tapDownTimestamp;
	private bool _tapExceededMove;
	private bool _touchHadMultiContact;
	private long _lastTapUpTimestamp;
	private Point _lastTapUpPoint;

	private bool _smoothPanActive;
	private Thickness _smoothPanTarget;
	private long _smoothPanLastTimestamp;

	private bool _isDisposed;

	public static RoutedCommand MouseMoveCommand { get; } = new(nameof(MouseMove), typeof(ImageViewer));

	#endregion Data

	public ImageViewer() {
		IsManipulationEnabled = true;
		CommandBindings.Add(new CommandBinding(MouseMoveCommand, ImageMain_OnMouseDown));
		OnMoveGestureChanged(MoveGesture);

		Loaded += (_, _) => {
			_isLoaded = true;
			TryLayoutAfterSize();
		};
		Unloaded += (_, _) => {
			_isLoaded = false;
			_needsFit = true;
			_lastViewportSize = default;
			EndPan();
			CancelViewAnimation();
		};
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				TryLayoutAfterSize();
			} else {
				StopSmoothPan();
			}
		};
	}

	#region Properties

	public static readonly DependencyProperty MoveGestureProperty = DependencyProperty.Register(
		nameof(MoveGesture), typeof(MouseGesture), typeof(ImageViewer), new UIPropertyMetadata(new MouseGesture(MouseAction.LeftClick), OnMoveGestureChanged));

	internal static readonly DependencyProperty ImgPathProperty = DependencyProperty.Register(
		nameof(ImgPath), typeof(string), typeof(ImageViewer), new PropertyMetadata(default(string)));

	internal static readonly DependencyProperty ImgSizeProperty = DependencyProperty.Register(
		nameof(ImgSize), typeof(long), typeof(ImageViewer), new PropertyMetadata(-1L));

	internal static readonly DependencyProperty ImageContentProperty = DependencyProperty.Register(
		nameof(ImageContent), typeof(object), typeof(ImageViewer), new PropertyMetadata(default(object)));

	internal static readonly DependencyProperty ImageMarginProperty = DependencyProperty.Register(
		nameof(ImageMargin), typeof(Thickness), typeof(ImageViewer), new PropertyMetadata(default(Thickness)));

	internal static readonly DependencyProperty ImageWidthProperty = DependencyProperty.Register(
		nameof(ImageWidth), typeof(double), typeof(ImageViewer), new PropertyMetadata(0d));

	internal static readonly DependencyProperty ImageHeightProperty = DependencyProperty.Register(
		nameof(ImageHeight), typeof(double), typeof(ImageViewer), new PropertyMetadata(0d));

	internal static readonly DependencyProperty ImageScaleProperty = DependencyProperty.Register(
		nameof(ImageScale), typeof(double), typeof(ImageViewer), new PropertyMetadata(1d, OnImageScaleChanged));

	internal static readonly DependencyProperty ImageRotateProperty = DependencyProperty.Register(
		nameof(ImageRotate), typeof(double), typeof(ImageViewer), new PropertyMetadata(0d));

	public static readonly DependencyProperty DefaultFitModeProperty = DependencyProperty.Register(
		nameof(DefaultFitMode), typeof(ImageFitMode), typeof(ImageViewer), new PropertyMetadata(ImageFitMode.FitWindow, OnDefaultFitModeChanged));

	public static readonly DependencyProperty IsFlippedHorizontalProperty = DependencyProperty.Register(
		nameof(IsFlippedHorizontal), typeof(bool), typeof(ImageViewer), new PropertyMetadata(false, OnFlipChanged));

	public static readonly DependencyProperty IsFlippedVerticalProperty = DependencyProperty.Register(
		nameof(IsFlippedVertical), typeof(bool), typeof(ImageViewer), new PropertyMetadata(false, OnFlipChanged));

	public ImageFitMode DefaultFitMode {
		get => (ImageFitMode)GetValue(DefaultFitModeProperty);
		set => SetValue(DefaultFitModeProperty, value);
	}

	public bool IsFlippedHorizontal {
		get => (bool)GetValue(IsFlippedHorizontalProperty);
		set => SetValue(IsFlippedHorizontalProperty, value);
	}

	public bool IsFlippedVertical {
		get => (bool)GetValue(IsFlippedVerticalProperty);
		set => SetValue(IsFlippedVerticalProperty, value);
	}

	public event EventHandler? FlipChanged;

	private static void OnDefaultFitModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ImageViewer viewer && viewer._isLoaded && viewer.HasImage && viewer.ActualWidth >= 1 && viewer.ActualHeight >= 1) {
			viewer.ApplyDefaultFitMode();
		}
	}

	private static void OnFlipChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ImageViewer viewer) {
			viewer.ApplyFlipTransform();
			viewer.FlipChanged?.Invoke(viewer, EventArgs.Empty);
		}
	}

	[ValueSerializer(typeof(MouseGestureValueSerializer))]
	[TypeConverter(typeof(MouseGestureConverter))]
	public MouseGesture MoveGesture {
		get => (MouseGesture)GetValue(MoveGestureProperty);
		set => SetValue(MoveGestureProperty, value);
	}

	internal object ImageContent {
		get => GetValue(ImageContentProperty);
		set => SetValue(ImageContentProperty, value);
	}

	internal string ImgPath {
		get => (string)GetValue(ImgPathProperty);
		set => SetValue(ImgPathProperty, value);
	}

	internal long ImgSize {
		get => (long)GetValue(ImgSizeProperty);
		set => SetValue(ImgSizeProperty, value);
	}

	internal Thickness ImageMargin {
		get => (Thickness)GetValue(ImageMarginProperty);
		set => SetValue(ImageMarginProperty, value);
	}

	internal double ImageWidth {
		get => (double)GetValue(ImageWidthProperty);
		set => SetValue(ImageWidthProperty, value);
	}

	internal double ImageHeight {
		get => (double)GetValue(ImageHeightProperty);
		set => SetValue(ImageHeightProperty, value);
	}

	public double ImageScale {
		get => (double)GetValue(ImageScaleProperty);
		internal set => SetValue(ImageScaleProperty, value);
	}

	internal double ImageRotate {
		get => (double)GetValue(ImageRotateProperty);
		set => SetValue(ImageRotateProperty, value);
	}

	public GifImage? GifImage {
		get => (GifImage)GetValue(GifImageProperty);
		set => SetValue(GifImageProperty, value);
	}

	public static readonly DependencyProperty GifImageProperty = DependencyProperty.Register(
		nameof(GifImage),
		typeof(GifImage),
		typeof(ImageViewer),
		new PropertyMetadata(null, OnGifImageChanged, CoerceGifImage)
	);

	private static object CoerceGifImage(DependencyObject d, object baseValue) => baseValue;

	private static void OnGifImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
	}

	public BitmapImage? BitmapImage {
		get => (BitmapImage)GetValue(BitmapImageProperty);
		set => SetValue(BitmapImageProperty, value);
	}

	public static readonly DependencyProperty BitmapImageProperty = DependencyProperty.Register(
		nameof(BitmapImage),
		typeof(BitmapImage),
		typeof(ImageViewer),
		new PropertyMetadata(null)
	);

	private double ImageOriginalWidth { get; set; }
	private double ImageOriginalHeight { get; set; }

	public bool HasImage => ImageOriginalWidth >= 1 && ImageOriginalHeight >= 1;

	public bool CanPanInViewport => HasImage
		&& ActualWidth >= 1
		&& ActualHeight >= 1
		&& (ImageWidth > ActualWidth + 1.0 || ImageHeight > ActualHeight + 1.0);

	public bool HasActiveTouchContacts => _activeTouchIds.Count > 0;

	public void CancelPan() => EndPan();

	public Rect GetDisplayedImageRect() {
		if (!HasImage) {
			return Rect.Empty;
		}

		if (_imageMain != null && _panelMain != null && _imageMain.ActualWidth >= 1 && _imageMain.ActualHeight >= 1) {
			try {
				GeneralTransform transform = _imageMain.TransformToAncestor(_panelMain);
				return transform.TransformBounds(new Rect(0, 0, _imageMain.ActualWidth, _imageMain.ActualHeight));
			} catch {
				// Fall back to logical rect if not yet in visual tree.
			}
		}

		return new Rect(ImageMargin.Left, ImageMargin.Top, ImageWidth, ImageHeight);
	}

	public void SetBitmapImage(BitmapImage bitmapImage) => ReplaceSource(
			bitmapImage.PixelWidth,
			bitmapImage.PixelHeight,
			() => {
				GifImage = null;
				if (ReferenceEquals(BitmapImage, bitmapImage)) {
					BitmapImage = null;
				}
				BitmapImage = bitmapImage;
			});

	public void SetGifImage(GifImage gifImage) => ReplaceSource(
			gifImage.Width,
			gifImage.Height,
			() => {
				BitmapImage = null;
				if (ReferenceEquals(GifImage, gifImage)) {
					GifImage = null;
				}
				GifImage = gifImage;
			});

	public void Clear() {
		ImageOriginalWidth = 0;
		ImageOriginalHeight = 0;
		BitmapImage = null;
		GifImage = null;
		CancelViewAnimation();
		BeginAnimation(ImageRotateProperty, null);
		ImageRotate = 0;
		_imgActualRotate = 0;
		IsFlippedHorizontal = false;
		IsFlippedVertical = false;
		ImageScale = 1;
		ImageMargin = default;
		_imgActualScale = 1;
		_imgActualMargin = default;
		_lastViewportSize = default;
		_needsFit = true;
		_pendingRestoreViewport = null;
	}

	public ImageViewportState? CaptureViewport() {
		if (_pendingRestoreViewport != null) {
			return new ImageViewportState {
				RelativeScale = _pendingRestoreViewport.RelativeScale,
				NormalizedX = _pendingRestoreViewport.NormalizedX,
				NormalizedY = _pendingRestoreViewport.NormalizedY,
				Rotation = _pendingRestoreViewport.Rotation,
				FlipHorizontal = _pendingRestoreViewport.FlipHorizontal,
				FlipVertical = _pendingRestoreViewport.FlipVertical,
			};
		}

		if (!HasImage || ImageWidth < 0.001 || ImageHeight < 0.001 || ActualWidth < 1 || ActualHeight < 1) {
			return null;
		}

		double rotation = ((_imgActualRotate % 360) + 360) % 360;
		if (IsApproximatelyFitted() && Math.Abs(rotation) < 0.01 && !IsFlippedHorizontal && !IsFlippedVertical) {
			return null;
		}

		double fit = GetFitScale();
		double relativeScale = fit > 1e-6 ? ImageScale / fit : 1;
		Point center = ViewportCenter();
		double normX = Math.Clamp((center.X - ImageMargin.Left) / ImageWidth, 0, 1);
		double normY = Math.Clamp((center.Y - ImageMargin.Top) / ImageHeight, 0, 1);

		return new ImageViewportState {
			RelativeScale = Math.Max(1, relativeScale),
			NormalizedX = normX,
			NormalizedY = normY,
			Rotation = rotation,
			FlipHorizontal = IsFlippedHorizontal,
			FlipVertical = IsFlippedVertical,
		};
	}

	public void QueueRestoreViewport(ImageViewportState? viewport) {
		_pendingRestoreViewport = viewport;
		if (viewport == null) {
			return;
		}

		if (_isLoaded && HasImage && ActualWidth >= 1 && ActualHeight >= 1) {
			ApplyPendingRestoreViewport();
		}
	}

	private bool ApplyPendingRestoreViewport() {
		if (_pendingRestoreViewport is not { } viewport || !_isLoaded || !HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return false;
		}

		_pendingRestoreViewport = null;
		_needsFit = false;
		CancelViewAnimation();
		BeginAnimation(ImageRotateProperty, null);

		double rotation = ((viewport.Rotation % 360) + 360) % 360;
		_imgActualRotate = rotation;
		ImageRotate = rotation;
		IsFlippedHorizontal = viewport.FlipHorizontal;
		IsFlippedVertical = viewport.FlipVertical;

		double fit = GetFitScale();
		double relativeScale = double.IsFinite(viewport.RelativeScale) ? Math.Max(1, viewport.RelativeScale) : 1;
		ImageScale = ClampScale(fit * relativeScale);

		double normX = double.IsFinite(viewport.NormalizedX) ? Math.Clamp(viewport.NormalizedX, 0, 1) : 0.5;
		double normY = double.IsFinite(viewport.NormalizedY) ? Math.Clamp(viewport.NormalizedY, 0, 1) : 0.5;
		double left = (ActualWidth / 2) - (normX * ImageWidth);
		double top = (ActualHeight / 2) - (normY * ImageHeight);
		ImageMargin = ClampMargin(new Thickness(left, top, 0, 0));
		SyncActualFromCurrent();
		return true;
	}

	#endregion

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		_panelMain = (Panel)GetTemplateChild(ElementPanelMain);
		_imageMain = (ImageExtend)GetTemplateChild(ElementImageMain);

		if (_imageMain != null) {
			RotateTransform t = new();
			BindingOperations.SetBinding(t, RotateTransform.AngleProperty, new Binding(ImageRotateProperty.Name) { Source = this });
			_imageMain.LayoutTransform = t;

			_flipTransform = new ScaleTransform(1, 1);
			_imageMain.RenderTransformOrigin = new Point(0.5, 0.5);
			_imageMain.RenderTransform = _flipTransform;
			ApplyFlipTransform();
		} else {
			throw new ArgumentNullException(nameof(_imageMain));
		}
	}

	private void ApplyFlipTransform() {
		if (_flipTransform == null) {
			return;
		}
		_flipTransform.ScaleX = IsFlippedHorizontal ? -1 : 1;
		_flipTransform.ScaleY = IsFlippedVertical ? -1 : 1;
	}

	private static void OnImageScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ImageViewer imageViewer && e.NewValue is double newValue) {
			(double w, double h) = imageViewer.GetOrientedDimensions();
			imageViewer.ImageWidth = w * newValue;
			imageViewer.ImageHeight = h * newValue;
		}
	}

	private bool IsQuarterTurnRotated() {
		double angle = Math.Abs(_imgActualRotate % 180);
		return Math.Abs(angle - 90) < 0.01;
	}

	private (double Width, double Height) GetOrientedDimensions() => IsQuarterTurnRotated()
		? (ImageOriginalHeight, ImageOriginalWidth)
		: (ImageOriginalWidth, ImageOriginalHeight);

	public void Initialize() {
		if (!_isLoaded) {
			return;
		}

		double height = ImageOriginalHeight;
		double width = ImageOriginalWidth;
		if (width < 1 || height < 1) {
			return;
		}

		if (ActualWidth < 1 || ActualHeight < 1) {
			_needsFit = true;
			return;
		}

		if (ApplyPendingRestoreViewport()) {
			return;
		}

		ApplyDefaultFitMode();
	}

	private void ApplyDefaultFitMode() {
		switch (DefaultFitMode) {
			case ImageFitMode.FitWidth:
				FitWidth(alignTop: true);
				break;
			case ImageFitMode.ActualSize:
				ApplyActualSizeImmediate(alignTopIfTall: true);
				break;
			default:
				FitToWindow();
				break;
		}
	}

	public void FitToWindow() {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			_needsFit = true;
			return;
		}

		_needsFit = false;
		CancelViewAnimation();
		ImageScale = GetFitScale();
		ImageMargin = CenteredMargin();
		SyncActualFromCurrent();
	}

	public void FitWidth(bool alignTop = true) {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			_needsFit = true;
			return;
		}

		_needsFit = false;
		CancelViewAnimation();
		(double orientedW, double orientedH) = GetOrientedDimensions();
		(double scale, Thickness margin) = ComputeFitWidthLayout(orientedW, orientedH, new Size(ActualWidth, ActualHeight), alignTop);
		ImageScale = scale;
		ImageMargin = margin;
		SyncActualFromCurrent();
	}

	private void ApplyActualSizeImmediate(bool alignTopIfTall) {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			_needsFit = true;
			return;
		}

		_needsFit = false;
		CancelViewAnimation();
		(double orientedW, double orientedH) = GetOrientedDimensions();
		ImageScale = ClampScale(1);
		double left = (ActualWidth - ImageWidth) / 2;
		double top = (alignTopIfTall && ImageHeight > ActualHeight)
			? 0
			: (ActualHeight - ImageHeight) / 2;
		ImageMargin = ClampMargin(new Thickness(left, top, 0, 0));
		SyncActualFromCurrent();
	}

	public static (double Scale, Thickness Margin) ComputeFitWidthLayout(
		double orientedWidth,
		double orientedHeight,
		Size viewport,
		bool alignTop = true
	) {
		if (orientedWidth < 1 || orientedHeight < 1 || viewport.Width < 1 || viewport.Height < 1) {
			return (1, default);
		}

		double fit = Math.Min(viewport.Width / orientedWidth, viewport.Height / orientedHeight);
		double maxScale = Math.Max(MaxScaleOfOriginal, fit * 8);
		if (maxScale < fit) {
			maxScale = fit;
		}

		double rawFitWidth = viewport.Width / orientedWidth;
		double scale = Math.Clamp(rawFitWidth, fit, maxScale);
		double displayedW = orientedWidth * scale;
		double displayedH = orientedHeight * scale;

		double left = displayedW <= viewport.Width
			? (viewport.Width - displayedW) / 2
			: Math.Clamp((viewport.Width - displayedW) / 2, viewport.Width - displayedW, 0);
		double top = displayedH <= viewport.Height
			? (viewport.Height - displayedH) / 2
			: (alignTop ? 0 : Math.Clamp((viewport.Height - displayedH) / 2, viewport.Height - displayedH, 0));

		return (scale, new Thickness(left, top, 0, 0));
	}

	public void Actual() {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return;
		}

		CancelViewAnimation();
		_imgActualScale = 1;
		(double orientedW, double orientedH) = GetOrientedDimensions();
		Thickness thickness = new(
			(ActualWidth - orientedW) / 2,
			(ActualHeight - orientedH) / 2,
			0, 0);
		thickness = ClampMargin(thickness, orientedW, orientedH);
		_imgActualMargin = thickness;

		DoubleAnimation scaleAnimation = AnimationHelper.CreateAnimation(1);
		scaleAnimation.FillBehavior = FillBehavior.Stop;
		scaleAnimation.Completed += (_, _) => {
			ImageScale = 1;
			ImageMargin = thickness;
			SyncActualFromCurrent();
		};

		ThicknessAnimation marginAnimation = AnimationHelper.CreateAnimation(thickness);
		marginAnimation.FillBehavior = FillBehavior.Stop;
		marginAnimation.Completed += (_, _) => { ImageMargin = thickness; };

		BeginAnimation(ImageScaleProperty, scaleAnimation);
		BeginAnimation(ImageMarginProperty, marginAnimation);
	}

	public void ToggleFitOrActual() {
		if (DefaultFitMode == ImageFitMode.FitWidth) {
			if (IsApproximatelyFitWidth()) {
				FitToWindow();
			} else {
				FitWidth(alignTop: true);
			}
			return;
		}

		if (DefaultFitMode == ImageFitMode.ActualSize) {
			if (IsApproximatelyFitted()) {
				Actual();
			} else {
				FitToWindow();
			}
			return;
		}

		if (IsApproximatelyFitted()) {
			Actual();
		} else {
			FitToWindow();
		}
	}

	public void ToggleFlipHorizontal() => IsFlippedHorizontal = !IsFlippedHorizontal;

	public void ToggleFlipVertical() => IsFlippedVertical = !IsFlippedVertical;

	public void ResetFlip() {
		IsFlippedHorizontal = false;
		IsFlippedVertical = false;
	}

	public void ZoomIn() => ZoomAt(ViewportCenter(), ZoomPerNotch);

	public void ZoomOut() => ZoomAt(ViewportCenter(), 1 / ZoomPerNotch);

	public void RotateLeft() => RotateImg(_imgActualRotate - 90);

	public void RotateRight() => RotateImg(_imgActualRotate + 90);

	public void Reduce(object sender, RoutedEventArgs e) => ZoomOut();

	public void Enlarge(object sender, RoutedEventArgs e) => ZoomIn();

	public void RotateLeft(object sender, RoutedEventArgs e) => RotateLeft();

	public void RotateRight(object sender, RoutedEventArgs e) => RotateRight();

	protected override void OnMouseMove(MouseEventArgs e) => MoveImg();

	protected override void OnMouseWheel(MouseWheelEventArgs e) {
		if (_panelMain == null || Mouse.LeftButton == MouseButtonState.Pressed) {
			e.Handled = true;
			return;
		}

		double steps = e.Delta / 120.0;
		if (Math.Abs(steps) < 0.01) {
			e.Handled = true;
			return;
		}

		ZoomAt(Mouse.GetPosition(_panelMain), Math.Pow(ZoomPerNotch, steps));
		e.Handled = true;
	}

	protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo) {
		base.OnRenderSizeChanged(sizeInfo);
		OnRenderSizeChanged(sizeInfo.PreviousSize);
	}

	private void OnRenderSizeChanged(Size previousSize) {
		if (ActualWidth < 1 || ActualHeight < 1) {
			_needsFit = true;
			return;
		}

		if (_needsFit || !HasImage || ImageWidth < 0.001 || ImageHeight < 0.001) {
			Initialize();
			return;
		}

		Size referenceSize = _lastViewportSize is { Width: >= 1, Height: >= 1 }
			? _lastViewportSize
			: previousSize;
		AdaptToViewportSize(referenceSize);
	}

	private void AdaptToViewportSize(Size previousSize) {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return;
		}

		if (previousSize.Width < 1 || previousSize.Height < 1) {
			Initialize();
			return;
		}

		if (Math.Abs(previousSize.Width - ActualWidth) < 0.5 && Math.Abs(previousSize.Height - ActualHeight) < 0.5) {
			ImageMargin = ClampMargin(ImageMargin);
			SyncActualFromCurrent();
			return;
		}

		CancelViewAnimation();
		(double orientedW, double orientedH) = GetOrientedDimensions();
		(double nextScale, Thickness nextMargin) = ComputeResizedViewport(
			orientedW,
			orientedH,
			previousSize,
			new Size(ActualWidth, ActualHeight),
			ImageScale,
			ImageMargin,
			DefaultFitMode);

		ImageScale = nextScale;
		ImageMargin = nextMargin;
		SyncActualFromCurrent();
	}

	public static (double Scale, Thickness Margin) ComputeResizedViewport(
		double orientedWidth,
		double orientedHeight,
		Size previousViewport,
		Size newViewport,
		double currentScale,
		Thickness currentMargin) => ComputeResizedViewport(
			orientedWidth,
			orientedHeight,
			previousViewport,
			newViewport,
			currentScale,
			currentMargin,
			ImageFitMode.FitWindow);

	public static (double Scale, Thickness Margin) ComputeResizedViewport(
		double orientedWidth,
		double orientedHeight,
		Size previousViewport,
		Size newViewport,
		double currentScale,
		Thickness currentMargin,
		ImageFitMode defaultFitMode) {
		if (orientedWidth < 1 || orientedHeight < 1 || newViewport.Width < 1 || newViewport.Height < 1) {
			return (currentScale, currentMargin);
		}

		double newFit = Math.Min(newViewport.Width / orientedWidth, newViewport.Height / orientedHeight);
		double maxScale = Math.Max(MaxScaleOfOriginal, newFit * 8);
		if (maxScale < newFit) {
			maxScale = newFit;
		}

		if (previousViewport.Width < 1 || previousViewport.Height < 1) {
			if (defaultFitMode == ImageFitMode.FitWidth) {
				return ComputeFitWidthLayout(orientedWidth, orientedHeight, newViewport, alignTop: true);
			}
			double fittedW = orientedWidth * newFit;
			double fittedH = orientedHeight * newFit;
			return (newFit, new Thickness((newViewport.Width - fittedW) / 2, (newViewport.Height - fittedH) / 2, 0, 0));
		}

		if (defaultFitMode == ImageFitMode.FitWidth) {
			double oldFitForWidth = Math.Min(previousViewport.Width / orientedWidth, previousViewport.Height / orientedHeight);
			double oldMaxScale = Math.Max(MaxScaleOfOriginal, oldFitForWidth * 8);
			double oldFitWidth = Math.Clamp(previousViewport.Width / orientedWidth, oldFitForWidth, Math.Max(oldFitForWidth, oldMaxScale));
			bool wasFitWidth = oldFitWidth > 0 && Math.Abs(currentScale - oldFitWidth) <= Math.Max(oldFitWidth * FitEpsilon, 0.001);
			if (wasFitWidth) {
				(double nextFitWidthScale, Thickness alignedMargin) = ComputeFitWidthLayout(orientedWidth, orientedHeight, newViewport, alignTop: true);
				double nextW = orientedWidth * nextFitWidthScale;
				double nextH = orientedHeight * nextFitWidthScale;
				if (nextH <= newViewport.Height) {
					return (nextFitWidthScale, alignedMargin);
				}

				double oldH = orientedHeight * currentScale;
				bool wasPinnedAtTop = Math.Abs(currentMargin.Top) <= 1.0;
				double nextTop;
				if (wasPinnedAtTop) {
					nextTop = 0;
				} else {
					double anchorY = oldH > 0.001
						? Math.Clamp(((previousViewport.Height / 2) - currentMargin.Top) / oldH, 0, 1)
						: 0;
					nextTop = Math.Clamp((newViewport.Height / 2) - (anchorY * nextH), newViewport.Height - nextH, 0);
				}
				double nextLeft = nextW <= newViewport.Width
					? (newViewport.Width - nextW) / 2
					: Math.Clamp(alignedMargin.Left, newViewport.Width - nextW, 0);
				return (nextFitWidthScale, new Thickness(nextLeft, nextTop, 0, 0));
			}
		}

		double oldFit = Math.Min(previousViewport.Width / orientedWidth, previousViewport.Height / orientedHeight);
		bool wasFitted = oldFit > 0 && Math.Abs(currentScale - oldFit) <= Math.Max(oldFit * FitEpsilon, 0.001);
		if (wasFitted || oldFit <= 1e-6) {
			double fittedW = orientedWidth * newFit;
			double fittedH = orientedHeight * newFit;
			return (newFit, new Thickness((newViewport.Width - fittedW) / 2, (newViewport.Height - fittedH) / 2, 0, 0));
		}

		double relativeScale = Math.Max(1d, currentScale / oldFit);
		double nextScale = Math.Clamp(newFit * relativeScale, newFit, maxScale);

		double oldDisplayedW = orientedWidth * currentScale;
		double oldDisplayedH = orientedHeight * currentScale;
		double normX = oldDisplayedW > 0.001 ? Math.Clamp(((previousViewport.Width / 2) - currentMargin.Left) / oldDisplayedW, 0, 1) : 0.5;
		double normY = oldDisplayedH > 0.001 ? Math.Clamp(((previousViewport.Height / 2) - currentMargin.Top) / oldDisplayedH, 0, 1) : 0.5;

		double nextDisplayedW = orientedWidth * nextScale;
		double nextDisplayedH = orientedHeight * nextScale;
		double left = (newViewport.Width / 2) - (normX * nextDisplayedW);
		double top = (newViewport.Height / 2) - (normY * nextDisplayedH);

		left = nextDisplayedW <= newViewport.Width
			? (newViewport.Width - nextDisplayedW) / 2
			: Math.Clamp(left, newViewport.Width - nextDisplayedW, 0);
		top = nextDisplayedH <= newViewport.Height
			? (newViewport.Height - nextDisplayedH) / 2
			: Math.Clamp(top, newViewport.Height - nextDisplayedH, 0);

		return (nextScale, new Thickness(left, top, 0, 0));
	}

	private void ImageMain_OnMouseDown(object sender, ExecutedRoutedEventArgs e) {
		if (_panelMain == null || _activeTouchIds.Count > 0 || Stylus.CurrentStylusDevice != null) {
			return;
		}

		CancelViewAnimation();
		_imgMouseDownPoint = Mouse.GetPosition(_panelMain);
		_imgMouseDownMargin = ImageMargin;
		_imgIsMouseDown = true;
		CaptureMouse();
		Cursor = Cursors.SizeAll;
	}

	protected override void OnManipulationStarting(ManipulationStartingEventArgs e) {
		if (!HasImage) {
			base.OnManipulationStarting(e);
			return;
		}

		EndPan();
		CancelViewAnimation();
		e.ManipulationContainer = _panelMain ?? (IInputElement)this;
		e.Mode = ManipulationModes.Scale | ManipulationModes.Translate;
		e.Handled = true;
		base.OnManipulationStarting(e);
	}

	protected override void OnManipulationDelta(ManipulationDeltaEventArgs e) {
		if (!HasImage) {
			base.OnManipulationDelta(e);
			return;
		}

		ApplyManipulationDelta(e.ManipulationOrigin, e.DeltaManipulation.Scale, e.DeltaManipulation.Translation);
		e.Handled = true;
		base.OnManipulationDelta(e);
	}

	public void ApplyManipulationDelta(Point origin, Vector scale, Vector translation) {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return;
		}

		double scaleFactor = (scale.X + scale.Y) / 2.0;
		if (double.IsFinite(scaleFactor) && scaleFactor > 0.01 && Math.Abs(scaleFactor - 1.0) > 1e-4) {
			ZoomAt(origin, scaleFactor);
		}

		if (Math.Abs(translation.X) > 0.01 || Math.Abs(translation.Y) > 0.01) {
			PanBy(translation.X, translation.Y);
		}
	}

	protected override void OnPreviewTouchDown(TouchEventArgs e) {
		base.OnPreviewTouchDown(e);
		_activeTouchIds.Add(e.TouchDevice.Id);
		if (_activeTouchIds.Count == 1) {
			_tapTouchId = e.TouchDevice.Id;
			_tapDownPoint = e.GetTouchPoint(_panelMain ?? (IInputElement)this).Position;
			_tapDownTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
			_tapExceededMove = false;
			_touchHadMultiContact = false;
		} else {
			_touchHadMultiContact = true;
			_lastTapUpTimestamp = 0;
		}
	}

	protected override void OnPreviewTouchMove(TouchEventArgs e) {
		base.OnPreviewTouchMove(e);
		if (_tapTouchId == e.TouchDevice.Id && !_tapExceededMove) {
			Point current = e.GetTouchPoint(_panelMain ?? (IInputElement)this).Position;
			if ((current - _tapDownPoint).Length > TapMoveThreshold) {
				_tapExceededMove = true;
			}
		}
	}

	protected override void OnPreviewTouchUp(TouchEventArgs e) {
		base.OnPreviewTouchUp(e);
		bool isTrackedTap = _tapTouchId == e.TouchDevice.Id;
		Point upPoint = e.GetTouchPoint(_panelMain ?? (IInputElement)this).Position;
		double holdMs = System.Diagnostics.Stopwatch.GetElapsedTime(_tapDownTimestamp).TotalMilliseconds;
		bool cleanTap = isTrackedTap && !_tapExceededMove && !_touchHadMultiContact && holdMs < DoubleTapMaxHoldMs;

		_activeTouchIds.Remove(e.TouchDevice.Id);
		if (_activeTouchIds.Count == 0) {
			_tapTouchId = null;
			_touchHadMultiContact = false;
		}

		if (!cleanTap || !HasImage) {
			if (isTrackedTap && (_tapExceededMove || _touchHadMultiContact)) {
				_lastTapUpTimestamp = 0;
			}
			return;
		}

		long now = System.Diagnostics.Stopwatch.GetTimestamp();
		if (_lastTapUpTimestamp != 0
			&& System.Diagnostics.Stopwatch.GetElapsedTime(_lastTapUpTimestamp, now).TotalMilliseconds <= DoubleTapMaxDelayMs
			&& (upPoint - _lastTapUpPoint).Length <= DoubleTapMaxDistance) {
			_lastTapUpTimestamp = 0;
			ToggleFitOrActual();
			e.Handled = true;
		} else {
			_lastTapUpTimestamp = now;
			_lastTapUpPoint = upPoint;
		}
	}

	protected override void OnPreviewMouseUp(MouseButtonEventArgs e) => EndPan();

	protected override void OnLostMouseCapture(MouseEventArgs e) {
		EndPan();
		base.OnLostMouseCapture(e);
	}

	private void EndPan() {
		if (!_imgIsMouseDown) {
			return;
		}

		_imgIsMouseDown = false;
		if (IsMouseCaptured) {
			ReleaseMouseCapture();
		}
		Cursor = Cursors.Arrow;
	}

	private void ReplaceSource(double pixelWidth, double pixelHeight, Action assignSource) {
		SavedView? saved = CaptureView();
		assignSource();
		ImageOriginalWidth = pixelWidth;
		ImageOriginalHeight = pixelHeight;

		if (_pendingRestoreViewport != null && pixelWidth >= 1 && pixelHeight >= 1 && ActualWidth >= 1 && _isLoaded) {
			ApplyPendingRestoreViewport();
		} else if (saved != null && pixelWidth >= 1 && pixelHeight >= 1 && ActualWidth >= 1 && _isLoaded) {
			RestoreView(saved.Value, pixelWidth, pixelHeight);
			_needsFit = false;
		} else {
			_needsFit = true;
			Initialize();
		}
	}

	private readonly record struct SavedView(double NormalizedX, double NormalizedY, double DisplayedWidth, double DisplayedHeight);

	private SavedView? CaptureView() {
		if (!HasImage || ImageWidth < 0.001 || ImageHeight < 0.001 || ActualWidth < 1 || ActualHeight < 1) {
			return null;
		}

		Point center = ViewportCenter();
		return new SavedView(
			(center.X - ImageMargin.Left) / ImageWidth,
			(center.Y - ImageMargin.Top) / ImageHeight,
			ImageWidth,
			ImageHeight);
	}

	private void RestoreView(SavedView view, double pixelWidth, double pixelHeight) {
		CancelViewAnimation();
		double scaleX = view.DisplayedWidth / pixelWidth;
		double scaleY = view.DisplayedHeight / pixelHeight;
		ImageScale = ClampScale((scaleX + scaleY) / 2);
		double left = (ActualWidth / 2) - (view.NormalizedX * ImageWidth);
		double top = (ActualHeight / 2) - (view.NormalizedY * ImageHeight);
		ImageMargin = ClampMargin(new Thickness(left, top, 0, 0));
		SyncActualFromCurrent();
	}

	private void ZoomAt(Point canvasPoint, double factor) {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return;
		}

		CancelViewAnimation();
		double oldScale = _imgActualScale;
		double newScale = ClampScale(oldScale * factor);
		if (Math.Abs(newScale - oldScale) < 1e-6) {
			return;
		}

		(double orientedW, double orientedH) = GetOrientedDimensions();
		double oldWidth = orientedW * oldScale;
		double oldHeight = orientedH * oldScale;
		double u = oldWidth > 0.001 ? (canvasPoint.X - _imgActualMargin.Left) / oldWidth : 0.5;
		double v = oldHeight > 0.001 ? (canvasPoint.Y - _imgActualMargin.Top) / oldHeight : 0.5;

		ImageScale = newScale;
		ImageMargin = ClampMargin(new Thickness(
			canvasPoint.X - (u * ImageWidth),
			canvasPoint.Y - (v * ImageHeight),
			0, 0));
		SyncActualFromCurrent();
	}

	private double GetFitScale() {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return 1;
		}

		(double orientedW, double orientedH) = GetOrientedDimensions();
		return Math.Min(ActualWidth / orientedW, ActualHeight / orientedH);
	}

	private double ClampScale(double scale) {
		double fit = GetFitScale();
		double min = fit;
		double max = Math.Max(MaxScaleOfOriginal, fit * 8);
		if (max < min) {
			max = min;
		}

		return Math.Clamp(scale, min, max);
	}

	public bool IsZoomedIn => HasImage && !IsApproximatelyFitted();

	public void PanBy(double deltaX, double deltaY) {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return;
		}
		CancelViewAnimation();
		ImageMargin = ClampMargin(new Thickness(
			ImageMargin.Left + deltaX,
			ImageMargin.Top + deltaY,
			0, 0));
		SyncActualFromCurrent();
	}

	public void PanBySmooth(double deltaX, double deltaY) {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return;
		}

		if (!Shortcuts.LeftHandNavigationHelper.CanAnimateElement(this)) {
			PanBy(deltaX, deltaY);
			return;
		}

		Thickness baseMargin = _smoothPanActive ? _smoothPanTarget : ImageMargin;
		if (!_smoothPanActive) {
			CancelViewAnimation();
		}

		Thickness target = ClampMargin(new Thickness(
			baseMargin.Left + deltaX,
			baseMargin.Top + deltaY,
			0, 0));

		if (Math.Abs(target.Left - ImageMargin.Left) <= SmoothPanSnapEpsilon
			&& Math.Abs(target.Top - ImageMargin.Top) <= SmoothPanSnapEpsilon) {
			StopSmoothPan();
			ImageMargin = target;
			SyncActualFromCurrent();
			return;
		}

		_smoothPanTarget = target;
		if (!_smoothPanActive) {
			_smoothPanActive = true;
			_smoothPanLastTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
			CompositionTarget.Rendering += OnSmoothPanRendering;
		}
	}

	internal bool IsSmoothPanning => _smoothPanActive;

	internal Thickness SmoothPanTarget => _smoothPanTarget;

	internal void StepSmoothPanForTesting(double dtSeconds) => AdvanceSmoothPan(dtSeconds, useFixedDt: true);

	private void OnSmoothPanRendering(object? sender, EventArgs e) => AdvanceSmoothPan(0.0, useFixedDt: false);

	private void AdvanceSmoothPan(double dtOverrideSeconds, bool useFixedDt) {
		if (!_smoothPanActive) {
			return;
		}

		if (!Shortcuts.LeftHandNavigationHelper.CanAnimateElement(this) || !HasImage || ActualWidth < 1 || ActualHeight < 1) {
			StopSmoothPan();
			return;
		}

		long now = System.Diagnostics.Stopwatch.GetTimestamp();
		double dt = useFixedDt
			? Math.Clamp(dtOverrideSeconds, 0.001, 0.05)
			: Math.Clamp((now - _smoothPanLastTimestamp) / (double)System.Diagnostics.Stopwatch.Frequency, 0.001, 0.05);
		_smoothPanLastTimestamp = now;

		Thickness clampedTarget = ClampMargin(_smoothPanTarget);
		_smoothPanTarget = clampedTarget;
		Thickness current = ImageMargin;
		double remX = clampedTarget.Left - current.Left;
		double remY = clampedTarget.Top - current.Top;

		if (Math.Abs(remX) <= SmoothPanSnapEpsilon && Math.Abs(remY) <= SmoothPanSnapEpsilon) {
			ImageMargin = clampedTarget;
			SyncActualFromCurrent();
			StopSmoothPan();
			return;
		}

		double factor = 1.0 - Math.Exp(-SmoothPanDecayRate * dt);
		double nextX = current.Left + (remX * factor);
		double nextY = current.Top + (remY * factor);
		if (Math.Abs(clampedTarget.Left - nextX) <= SmoothPanSnapEpsilon
			&& Math.Abs(clampedTarget.Top - nextY) <= SmoothPanSnapEpsilon) {
			ImageMargin = clampedTarget;
			SyncActualFromCurrent();
			StopSmoothPan();
		} else {
			ImageMargin = new Thickness(nextX, nextY, 0, 0);
			SyncActualFromCurrent();
		}
	}

	private void StopSmoothPan() {
		if (_smoothPanActive) {
			_smoothPanActive = false;
			CompositionTarget.Rendering -= OnSmoothPanRendering;
		}
	}

	private bool IsApproximatelyFitted() {
		double fit = GetFitScale();
		return fit > 0 && Math.Abs(ImageScale - fit) <= Math.Max(fit * FitEpsilon, 0.001);
	}

	private bool IsApproximatelyFitWidth() {
		if (!HasImage || ActualWidth < 1 || ActualHeight < 1) {
			return false;
		}
		(double orientedW, _) = GetOrientedDimensions();
		double fitWidth = ClampScale(ActualWidth / orientedW);
		return fitWidth > 0 && Math.Abs(ImageScale - fitWidth) <= Math.Max(fitWidth * FitEpsilon, 0.001);
	}

	private Thickness CenteredMargin() => new(
		(ActualWidth - ImageWidth) / 2,
		(ActualHeight - ImageHeight) / 2,
		0, 0);

	private Thickness ClampMargin(Thickness margin) => ClampMargin(margin, ImageWidth, ImageHeight);

	private Thickness ClampMargin(Thickness margin, double width, double height) {
		double left = margin.Left;
		double top = margin.Top;

		if (width <= ActualWidth) {
			left = (ActualWidth - width) / 2;
		} else {
			left = Math.Clamp(left, ActualWidth - width, 0);
		}

		if (height <= ActualHeight) {
			top = (ActualHeight - height) / 2;
		} else {
			top = Math.Clamp(top, ActualHeight - height, 0);
		}

		return new Thickness(left, top, 0, 0);
	}

	private Point ViewportCenter() => new(ActualWidth / 2, ActualHeight / 2);

	private void SyncActualFromCurrent() {
		_imgActualScale = ImageScale;
		_imgActualMargin = ImageMargin;
		if (ActualWidth >= 1 && ActualHeight >= 1) {
			_lastViewportSize = new Size(ActualWidth, ActualHeight);
		}
	}

	private void CancelViewAnimation() {
		StopSmoothPan();
		double scale = ImageScale;
		Thickness margin = ImageMargin;
		BeginAnimation(ImageScaleProperty, null);
		BeginAnimation(ImageMarginProperty, null);
		ImageScale = scale;
		ImageMargin = margin;
		SyncActualFromCurrent();
	}

	private void TryLayoutAfterSize() {
		if (!_isLoaded) {
			return;
		}

		if (ActualWidth < 1 || ActualHeight < 1) {
			_needsFit = true;
			return;
		}

		if (_needsFit || !HasImage || ImageWidth < 0.001 || ImageHeight < 0.001) {
			Initialize();
			return;
		}

		AdaptToViewportSize(_lastViewportSize);
	}

	private void RotateImg(double rotate) {
		_imgActualRotate = rotate;
		Initialize();

		DoubleAnimation animation = AnimationHelper.CreateAnimation(rotate);
		animation.Completed += (_, _) => { ImageRotate = rotate; };
		animation.FillBehavior = FillBehavior.Stop;
		BeginAnimation(ImageRotateProperty, animation);
	}

	private MouseButtonState GetMouseButtonState() => MoveGesture.MouseAction switch {
		MouseAction.LeftClick => Mouse.LeftButton,
		MouseAction.RightClick => Mouse.RightButton,
		MouseAction.MiddleClick => Mouse.MiddleButton,
		_ => Mouse.LeftButton
	};

	private void MoveImg() {
		if (_panelMain == null) {
			return;
		}

		_imgCurrentPoint = Mouse.GetPosition(_panelMain);

		if (GetMouseButtonState() == MouseButtonState.Released) {
			return;
		}

		if (!_imgIsMouseDown) {
			return;
		}

		double subX = _imgCurrentPoint.X - _imgMouseDownPoint.X;
		double subY = _imgCurrentPoint.Y - _imgMouseDownPoint.Y;
		ImageMargin = ClampMargin(new Thickness(
			_imgMouseDownMargin.Left + subX,
			_imgMouseDownMargin.Top + subY,
			0, 0));
		_imgActualMargin = ImageMargin;
	}

	private static void OnMoveGestureChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ImageViewer)d).OnMoveGestureChanged((MouseGesture)e.NewValue);

	private void OnMoveGestureChanged(MouseGesture newValue) {
		InputBindings.Remove(_mouseMoveBinding);
		_mouseMoveBinding = new MouseBinding(MouseMoveCommand, newValue);
		InputBindings.Add(_mouseMoveBinding);
	}

	protected virtual void Dispose(bool disposing) {
		if (!_isDisposed) {
			if (disposing) {
				if (_imageMain != null) {
					_imageMain.Clear();
					_imageMain.UpdateLayout();
				}
			}

			_isDisposed = true;
		}
	}

	public void Dispose() {
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}
}
