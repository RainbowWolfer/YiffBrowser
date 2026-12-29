using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace YiffBrowser.BaseFramework.Controls;

public class VariableSizedWrapGrid : Panel, IScrollInfo {

	public double? VerticalScrollAmount {
		get => (double?)GetValue(VerticalScrollAmountProperty);
		set => SetValue(VerticalScrollAmountProperty, value);
	}

	public static readonly DependencyProperty VerticalScrollAmountProperty = DependencyProperty.Register(
		nameof(VerticalScrollAmount),
		typeof(double?),
		typeof(VariableSizedWrapGrid),
		new PropertyMetadata(null)
	);

	#region HorizontalAlignment HorizontalChildrenAlignment
	public HorizontalAlignment HorizontalChildrenAlignment {
		get => (HorizontalAlignment)GetValue(HorizontalChildrenAlignmentProperty); set => SetValue(HorizontalChildrenAlignmentProperty, value);
	}

	public static readonly DependencyProperty HorizontalChildrenAlignmentProperty =
		DependencyProperty.Register("HorizontalChildrenAlignment", typeof(HorizontalAlignment), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(HorizontalAlignment.Left, FrameworkPropertyMetadataOptions.AffectsArrange));
	#endregion

	#region double ItemHeight
	public double ItemHeight {
		get => (double)GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value);
	}

	public static readonly DependencyProperty ItemHeightProperty =
		DependencyProperty.Register("ItemHeight", typeof(double), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsMeasure));
	#endregion

	#region double ItemWidth
	public double ItemWidth {
		get => (double)GetValue(ItemWidthProperty); set => SetValue(ItemWidthProperty, value);
	}

	public static readonly DependencyProperty ItemWidthProperty =
		DependencyProperty.Register("ItemWidth", typeof(double), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsMeasure));
	#endregion

	#region bool LatchItemSize
	public bool LatchItemSize {
		get => (bool)GetValue(LatchItemSizeProperty); set => SetValue(LatchItemSizeProperty, value);
	}

	public static readonly DependencyProperty LatchItemSizeProperty =
		DependencyProperty.Register("LatchItemSize", typeof(bool), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsMeasure));
	#endregion

	#region int MaximumRowsOrColumns
	public int MaximumRowsOrColumns {
		get => (int)GetValue(MaximumRowsOrColumnsProperty); set => SetValue(MaximumRowsOrColumnsProperty, value);
	}

	public static readonly DependencyProperty MaximumRowsOrColumnsProperty =
		DependencyProperty.Register("MaximumRowsOrColumns", typeof(int), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsMeasure));
	#endregion

	#region Orientation Orientation
	public Orientation Orientation {
		get => (Orientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value);
	}

	public static readonly DependencyProperty OrientationProperty =
		DependencyProperty.Register("Orientation", typeof(Orientation), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(Orientation.Vertical, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsMeasure));
	#endregion

	#region bool StrictItemOrder
	public bool StrictItemOrder {
		get => (bool)GetValue(StrictItemOrderProperty); set => SetValue(StrictItemOrderProperty, value);
	}

	public static readonly DependencyProperty StrictItemOrderProperty =
		DependencyProperty.Register("StrictItemOrder", typeof(bool), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsMeasure));
	#endregion

	#region bool StretchItemsToFill
	public bool StretchItemsToFill {
		get => (bool)GetValue(StretchItemsToFillProperty);
		set => SetValue(StretchItemsToFillProperty, value);
	}

	public static readonly DependencyProperty StretchItemsToFillProperty =
		DependencyProperty.Register(
			nameof(StretchItemsToFill),
			typeof(bool),
			typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsMeasure));
	#endregion

	#region VerticalAlignment VerticalChildrenAlignment
	public VerticalAlignment VerticalChildrenAlignment {
		get => (VerticalAlignment)GetValue(VerticalChildrenAlignmentProperty); set => SetValue(VerticalChildrenAlignmentProperty, value);
	}

	public static readonly DependencyProperty VerticalChildrenAlignmentProperty =
		DependencyProperty.Register("VerticalChildrenAlignment", typeof(VerticalAlignment), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(VerticalAlignment.Top, FrameworkPropertyMetadataOptions.AffectsArrange));
	#endregion

	#region int ColumnSpan
	public static int GetColumnSpan(DependencyObject obj) => (int)obj.GetValue(ColumnSpanProperty);

	public static void SetColumnSpan(DependencyObject obj, int value) => obj.SetValue(ColumnSpanProperty, value);

	public static readonly DependencyProperty ColumnSpanProperty =
		DependencyProperty.RegisterAttached("ColumnSpan", typeof(int), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsParentArrange | FrameworkPropertyMetadataOptions.AffectsParentMeasure));
	#endregion

	#region int RowSpan
	public static int GetRowSpan(DependencyObject obj) => (int)obj.GetValue(RowSpanProperty);

	public static void SetRowSpan(DependencyObject obj, int value) => obj.SetValue(RowSpanProperty, value);

	public static readonly DependencyProperty RowSpanProperty =
		DependencyProperty.RegisterAttached("RowSpan", typeof(int), typeof(VariableSizedWrapGrid),
			new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsParentArrange | FrameworkPropertyMetadataOptions.AffectsParentMeasure));
	#endregion

	private class PlotSorterVertical : IComparer<Rect> {
		public int Compare(Rect x, Rect y) {
			if (x.Left < y.Left) {
				return -1;
			}

			if (x.Left > y.Left) {
				return 1;
			}

			if (x.Top < y.Top) {
				return -1;
			}

			if (x.Top > y.Top) {
				return 1;
			}

			return 0;
		}
	}

	private class PlotSorterHorizontal : IComparer<Rect> {
		public int Compare(Rect x, Rect y) {
			if (x.Top < y.Top) {
				return -1;
			}

			if (x.Top > y.Top) {
				return 1;
			}

			if (x.Left < y.Left) {
				return -1;
			}

			if (x.Left > y.Left) {
				return 1;
			}

			return 0;
		}
	}

	private static IEnumerable<Rect> ReserveAcreage(Rect acreage, Rect plot) {
		if (acreage.IntersectsWith(plot)) {
			// Above?
			if (plot.Top < acreage.Top) {
				Rect rest = new(plot.Location, new Size(plot.Width, acreage.Top - plot.Top));
				yield return rest;
			}

			// Below?
			if (plot.Bottom > acreage.Bottom) {
				Rect rest = new(new Point(plot.Left, acreage.Bottom), new Size(plot.Width, plot.Bottom - acreage.Bottom));
				yield return rest;
			}

			// Left?
			if (plot.Left < acreage.Left) {
				Rect rest = new(plot.Location, new Size(acreage.Left - plot.Left, plot.Height));
				yield return rest;
			}

			// Right?
			if (plot.Right > acreage.Right) {
				Rect rest = new(new Point(acreage.Right, plot.Top), new Size(plot.Right - acreage.Right, plot.Height));
				yield return rest;
			}
		} else {
			yield return plot;
		}
	}

	internal static Point PlaceElementReference(
		Size requiredSize,
		ref List<Rect> plots,
		double itemWidth,
		double itemHeight,
		Orientation orientation,
		bool strictItemOrder
	) {
		Point location = new();

		foreach (Rect plot in plots) {
			if ((plot.Height >= requiredSize.Height) && (plot.Width >= requiredSize.Width)) {
				Rect acreage = new(plot.Location, requiredSize);

				Rect innerRect;
				Rect outerRect;
				IComparer<Rect> plotSorter;

				if (orientation == Orientation.Vertical) {
					innerRect = new Rect(0, 0, acreage.X + itemWidth, acreage.Y);
					outerRect = new Rect(0, 0, acreage.X, double.MaxValue);
					plotSorter = new PlotSorterVertical();
				} else {
					innerRect = new Rect(0, 0, acreage.X, acreage.Y + itemHeight);
					outerRect = new Rect(0, 0, double.MaxValue, acreage.Y);
					plotSorter = new PlotSorterHorizontal();
				}

				List<Rect> localPlots;

				if (strictItemOrder) {
					localPlots = plots.SelectMany(p => ReserveAcreage(acreage, p))
						.SelectMany(p => ReserveAcreage(outerRect, p))
						.SelectMany(p => ReserveAcreage(innerRect, p)).Distinct().ToList();
				} else {
					localPlots = plots.SelectMany(p => ReserveAcreage(acreage, p)).Distinct().ToList();
				}

				localPlots.RemoveAll(x => localPlots.Any(y => y.Contains(x) && !y.Equals(x)));
				localPlots.Sort(plotSorter);
				plots = localPlots;

				location = acreage.Location;
				break;
			}
		}

		return location;
	}

	private Point PlaceElement(Size requiredSize, ref List<Rect> plots, double itemWidth, double itemHeight) =>
		PlaceElementReference(requiredSize, ref plots, itemWidth, itemHeight, Orientation, StrictItemOrder);

	private Rect ArrangeElement(Rect acreage, Size desiredSize, Vector offset) {
		Rect rect = acreage;

		// Adjust horizontal location and size for alignment
		switch (HorizontalChildrenAlignment) {
			case HorizontalAlignment.Center:
				rect.X += Math.Max(0, (acreage.Width - desiredSize.Width) / 2);
				rect.Width = desiredSize.Width;
				break;
			case HorizontalAlignment.Left:
				rect.Width = desiredSize.Width;
				break;
			case HorizontalAlignment.Right:
				rect.X += Math.Max(0, acreage.Width - desiredSize.Width);
				rect.Width = desiredSize.Width;
				break;
			case HorizontalAlignment.Stretch:
			default:
				break;
		}

		// Adjust vertical location and size for alignment
		switch (VerticalChildrenAlignment) {
			case VerticalAlignment.Bottom:
				rect.Y += Math.Max(0, acreage.Height - desiredSize.Height);
				rect.Height = desiredSize.Height;
				break;
			case VerticalAlignment.Center:
				rect.Y += Math.Max(0, (acreage.Height - desiredSize.Height) / 2);
				rect.Height = desiredSize.Height;
				break;
			case VerticalAlignment.Top:
				rect.Height = desiredSize.Height;
				break;
			case VerticalAlignment.Stretch:
			default:
				break;
		}

		// Adjust location for scrolling offset
		rect.Location -= offset;

		return rect;
	}

	private double _itemHeight;
	private double _itemWidth;
	private Size _extent;
	private Size _viewport = new();
	private Vector _offset = new();

	private void SetViewport(Size size) {
		if (_viewport != size) {
			_viewport = size;
			ScrollOwner?.InvalidateScrollInfo();
		}
	}

	private void SetExtent(Size size) {
		if (_extent != size) {
			_extent = size;
			ScrollOwner?.InvalidateScrollInfo();
		}
	}

	private readonly List<Rect> finalRects = [];
	private readonly List<Size> elementSizesBuffer = [];
	private readonly List<int> elementPrimarySpansBuffer = [];
	private double[] skylineBuffer = [];

	public IReadOnlyList<Rect> ItemRects => finalRects;

	public bool TryGetItemRect(int index, out Rect rect) {
		if ((uint)index < (uint)finalRects.Count) {
			rect = finalRects[index];
			return true;
		}
		rect = default;
		return false;
	}

	protected override Size MeasureOverride(Size availableSize) {
		int childCount = InternalChildren.Count;
		Size desiredSizeMin = new();
		elementSizesBuffer.Clear();
		elementPrimarySpansBuffer.Clear();
		if (elementSizesBuffer.Capacity < childCount) {
			elementSizesBuffer.Capacity = childCount;
		}
		if (elementPrimarySpansBuffer.Capacity < childCount) {
			elementPrimarySpansBuffer.Capacity = childCount;
		}

		_itemHeight = ItemHeight;
		_itemWidth = ItemWidth;
		bool isHorizontal = Orientation == Orientation.Horizontal;
		int stretchedHorizontalLanes = 0;
		if (StretchItemsToFill
			&& isHorizontal
			&& !double.IsInfinity(availableSize.Width)
			&& availableSize.Width > 0
			&& ItemWidth > 0 && !double.IsNaN(ItemWidth) && !double.IsInfinity(ItemWidth)
			&& ItemHeight > 0 && !double.IsNaN(ItemHeight) && !double.IsInfinity(ItemHeight)) {
			stretchedHorizontalLanes = ComputeStretchedColumnCount(availableSize.Width, ItemWidth, MaximumRowsOrColumns);
			_itemWidth = availableSize.Width / stretchedHorizontalLanes;
			_itemHeight = ItemHeight * (_itemWidth / ItemWidth);
		}

		bool allSpansPositive = true;

		foreach (UIElement element in InternalChildren) {
			int colSpan = GetColumnSpan(element);
			int rowSpan = GetRowSpan(element);
			if (colSpan < 1 || rowSpan < 1) {
				allSpansPositive = false;
			}

			Size elementSize = LatchItemSize ?
				new Size(double.IsNaN(_itemWidth) ? double.MaxValue : _itemWidth * colSpan, double.IsNaN(_itemHeight) ? double.MaxValue : _itemHeight * rowSpan) :
				new Size(double.IsNaN(ItemWidth) ? double.MaxValue : _itemWidth * colSpan, double.IsNaN(ItemHeight) ? double.MaxValue : _itemHeight * rowSpan);

			// Measure each element providing allocated plot size.
			element.Measure(elementSize);

			// Use the elements desired size as item size in the undefined dimension(s)
			if (double.IsNaN(_itemHeight) || (!LatchItemSize && double.IsNaN(ItemHeight))) {
				elementSize.Height = element.DesiredSize.Height;
			}

			if (double.IsNaN(_itemWidth) || (!LatchItemSize && double.IsNaN(ItemWidth))) {
				elementSize.Width = element.DesiredSize.Width;
			}

			if (double.IsNaN(_itemHeight)) {
				_itemHeight = element.DesiredSize.Height / rowSpan;
			}

			if (double.IsNaN(_itemWidth)) {
				_itemWidth = element.DesiredSize.Width / colSpan;
			}

			// The minimum size of the panel is equal to the largest element in each dimension.
			desiredSizeMin.Height = Math.Max(desiredSizeMin.Height, elementSize.Height);
			desiredSizeMin.Width = Math.Max(desiredSizeMin.Width, elementSize.Width);

			elementSizesBuffer.Add(elementSize);
			elementPrimarySpansBuffer.Add(isHorizontal ? colSpan : rowSpan);
		}

		// Always use at least the available size for the panel unless infinite.
		Size desiredSize = new() {
			Height = double.IsPositiveInfinity(availableSize.Height) ? 0 : availableSize.Height,
			Width = double.IsPositiveInfinity(availableSize.Width) ? 0 : availableSize.Width
		};

		// Calculate maximum size
		Size maxSize = (MaximumRowsOrColumns > 0) ?
			new Size(_itemWidth * MaximumRowsOrColumns, _itemHeight * MaximumRowsOrColumns) :
			new Size(double.MaxValue, double.MaxValue);

		double estateExtent = isHorizontal
			? Math.Max(Math.Min(availableSize.Width, maxSize.Width), desiredSizeMin.Width)
			: Math.Max(Math.Min(availableSize.Height, maxSize.Height), desiredSizeMin.Height);

		finalRects.Clear();
		if (finalRects.Capacity < childCount) {
			finalRects.Capacity = childCount;
		}

		bool canUseFastSkyline = childCount > 0
			&& StrictItemOrder
			&& LatchItemSize
			&& allSpansPositive
			&& _itemWidth > 0 && !double.IsNaN(_itemWidth) && !double.IsInfinity(_itemWidth)
			&& _itemHeight > 0 && !double.IsNaN(_itemHeight) && !double.IsInfinity(_itemHeight);

		if (canUseFastSkyline) {
			double laneUnit = isHorizontal ? _itemWidth : _itemHeight;
			double crossStep = isHorizontal ? _itemHeight : _itemWidth;
			int laneCount = stretchedHorizontalLanes > 0
				? stretchedHorizontalLanes
				: ComputeExactLaneCount(estateExtent, laneUnit, elementPrimarySpansBuffer);
			if (skylineBuffer.Length < laneCount) {
				skylineBuffer = new double[Math.Max(laneCount, 16)];
			} else {
				Array.Clear(skylineBuffer, 0, laneCount);
			}

			PlaceElementsSkyline(
				elementSizesBuffer,
				elementPrimarySpansBuffer,
				laneCount,
				laneUnit,
				crossStep,
				isHorizontal,
				skylineBuffer,
				finalRects,
				ref desiredSize);

			if (stretchedHorizontalLanes > 0 && !double.IsInfinity(availableSize.Width)) {
				desiredSize.Width = availableSize.Width;
			}
		} else if (childCount > 0) {
			List<Rect> plots = [
				new Rect(
					new Point(0, 0),
					isHorizontal
						? new Size(estateExtent, double.MaxValue)
						: new Size(double.MaxValue, estateExtent)),
			];

			for (int i = 0; i < childCount; i++) {
				Size elementSize = elementSizesBuffer[i];
				Rect acreage = new(PlaceElement(elementSize, ref plots, _itemWidth, _itemHeight), elementSize);
				finalRects.Add(acreage);
				desiredSize.Height = Math.Max(desiredSize.Height, acreage.Bottom);
				desiredSize.Width = Math.Max(desiredSize.Width, acreage.Right);
			}
		}

		SetViewport(availableSize);
		SetExtent(desiredSize);

		return desiredSize;
	}

	internal static int ComputeStretchedColumnCount(double availableWidth, double nominalItemWidth, int maxColumns = -1) {
		if (availableWidth <= 0 || double.IsNaN(availableWidth) || double.IsInfinity(availableWidth)
			|| nominalItemWidth <= 0 || double.IsNaN(nominalItemWidth) || double.IsInfinity(nominalItemWidth)) {
			return 1;
		}

		int columns = Math.Max(1, (int)Math.Round(availableWidth / nominalItemWidth, MidpointRounding.AwayFromZero));
		if (maxColumns > 0 && columns > maxColumns) {
			columns = maxColumns;
		}
		return columns;
	}

	internal static int ComputeExactLaneCount(double estateExtent, double laneUnit, IReadOnlyList<int> primarySpans) {
		if (double.IsInfinity(estateExtent) || estateExtent >= double.MaxValue * 0.5) {
			int totalSpans = 0;
			for (int i = 0; i < primarySpans.Count; i++) {
				totalSpans += Math.Max(1, primarySpans[i]);
			}
			return Math.Max(1, totalSpans);
		}

		const double Epsilon = 1e-6;
		int laneCount = Math.Max(1, (int)Math.Floor((estateExtent + Epsilon) / laneUnit));
		while ((laneCount + 1) * laneUnit <= estateExtent + Epsilon) {
			laneCount++;
		}
		while (laneCount > 1 && laneCount * laneUnit > estateExtent + Epsilon) {
			laneCount--;
		}
		return laneCount;
	}

	internal static void PlaceElementsSkyline(
		IReadOnlyList<Size> elementSizes,
		IReadOnlyList<int> primarySpans,
		int laneCount,
		double laneUnit,
		double crossStep,
		bool isHorizontal,
		double[] skyline,
		List<Rect> outputRects,
		ref Size desiredSize
	) {
		int count = elementSizes.Count;
		for (int i = 0; i < count; i++) {
			Size elementSize = elementSizes[i];
			int span = Math.Clamp(primarySpans[i], 1, laneCount);

			int bestLane = 0;
			double bestCross = double.MaxValue;
			int maxStartLane = laneCount - span;
			for (int lane = 0; lane <= maxStartLane; lane++) {
				double candidateCross = skyline[lane];
				for (int s = 1; s < span; s++) {
					double v = skyline[lane + s];
					if (v > candidateCross) {
						candidateCross = v;
					}
				}
				if (candidateCross < bestCross) {
					bestCross = candidateCross;
					bestLane = lane;
				}
			}

			Rect acreage = isHorizontal
				? new Rect(bestLane * laneUnit, bestCross, elementSize.Width, elementSize.Height)
				: new Rect(bestCross, bestLane * laneUnit, elementSize.Width, elementSize.Height);

			outputRects.Add(acreage);
			desiredSize.Height = Math.Max(desiredSize.Height, acreage.Bottom);
			desiredSize.Width = Math.Max(desiredSize.Width, acreage.Right);

			double crossExtent = isHorizontal ? elementSize.Height : elementSize.Width;
			double newEnd = bestCross + crossExtent;
			for (int s = 0; s < span; s++) {
				skyline[bestLane + s] = newEnd;
			}

			for (int lane = 0; lane < laneCount; lane++) {
				if (skyline[lane] < bestCross) {
					skyline[lane] = bestCross;
				}
			}

			double innerFloor = bestCross + crossStep;
			for (int lane = 0; lane < bestLane; lane++) {
				if (skyline[lane] < innerFloor) {
					skyline[lane] = innerFloor;
				}
			}
		}
	}

	protected override Size ArrangeOverride(Size finalSize) {
		Size actualSize = new() {
			Height = double.IsPositiveInfinity(finalSize.Height) ? 0 : finalSize.Height,
			Width = double.IsPositiveInfinity(finalSize.Width) ? 0 : finalSize.Width
		};

		int count = Math.Min(InternalChildren.Count, finalRects.Count);
		for (int i = 0; i < count; i++) {
			UIElement element = InternalChildren[i];
			Rect acreage = finalRects[i];

			actualSize.Height = Math.Max(actualSize.Height, acreage.Bottom);
			actualSize.Width = Math.Max(actualSize.Width, acreage.Right);

			element.Arrange(ArrangeElement(acreage, element.DesiredSize, _offset));
		}

		// Adjust offset when the viewport size changes
		SetHorizontalOffset(Math.Max(0, Math.Min(HorizontalOffset, ExtentWidth - ViewportWidth)));
		SetVerticalOffset(Math.Max(0, Math.Min(VerticalOffset, ExtentHeight - ViewportHeight)));

		return actualSize;
	}

	#region IScrollInfo
	// This property is not intended for use in your code. It is exposed publicly to fulfill an interface contract (IScrollInfo). Setting this property has no effect.
	public bool CanVerticallyScroll {
		get => false;
		set { }
	}

	// This property is not intended for use in your code. It is exposed publicly to fulfill an interface contract (IScrollInfo). Setting this property has no effect.
	public bool CanHorizontallyScroll {
		get => false;
		set { }
	}

	public double ExtentWidth => _extent.Width;

	public double ExtentHeight => _extent.Height;

	public double ViewportWidth => _viewport.Width;

	public double ViewportHeight => _viewport.Height;

	public double HorizontalOffset => _offset.X;

	public double VerticalOffset => _offset.Y;

	public ScrollViewer? ScrollOwner { get; set; }

	public void LineUp() {
		double amount = VerticalScrollAmount ?? _itemHeight;
		SetVerticalOffset(VerticalOffset - amount);
	}

	public void LineDown() {
		double amount = VerticalScrollAmount ?? _itemHeight;
		SetVerticalOffset(VerticalOffset + amount);
	}

	public void LineLeft() => SetHorizontalOffset(HorizontalOffset - _itemWidth);

	public void LineRight() => SetHorizontalOffset(HorizontalOffset + _itemWidth);

	public void PageUp() => SetVerticalOffset(VerticalOffset - Math.Max(_itemHeight, Math.Max(0, _viewport.Height - _itemHeight)));

	public void PageDown() => SetVerticalOffset(VerticalOffset + Math.Max(_itemHeight, Math.Max(0, _viewport.Height - _itemHeight)));

	public void PageLeft() => SetHorizontalOffset(HorizontalOffset - Math.Max(_itemWidth, Math.Max(0, _viewport.Width - _itemWidth)));

	public void PageRight() => SetHorizontalOffset(HorizontalOffset + Math.Max(_itemWidth, Math.Max(0, _viewport.Width - _itemWidth)));

	public void MouseWheelUp() => LineUp();

	public void MouseWheelDown() => LineDown();

	public void MouseWheelLeft() => LineLeft();

	public void MouseWheelRight() => LineRight();

	public void SetHorizontalOffset(double offset) {
		offset = Math.Max(0, Math.Min(offset, ExtentWidth - ViewportWidth));
		if (offset != _offset.X) {
			_offset.X = offset;
			ScrollOwner?.InvalidateScrollInfo();
			InvalidateArrange();
		}
	}

	public void SetVerticalOffset(double offset) {
		offset = Math.Max(0, Math.Min(offset, ExtentHeight - ViewportHeight));
		if (offset != _offset.Y) {
			_offset.Y = offset;
			ScrollOwner?.InvalidateScrollInfo();
			InvalidateArrange();
		}
	}

	public Rect MakeVisible(Visual visual, Rect rectangle) {
		if (rectangle.IsEmpty || visual == null || visual == this || !IsAncestorOf(visual)) {
			return Rect.Empty;
		}

		rectangle = visual.TransformToAncestor(this).TransformBounds(rectangle);

		Rect viewRect = new(HorizontalOffset, VerticalOffset, ViewportWidth, ViewportHeight);

		// Horizontal
		if (rectangle.Right + HorizontalOffset > viewRect.Right) {
			viewRect.X = viewRect.X + rectangle.Right + HorizontalOffset - viewRect.Right;
		}
		if (rectangle.Left + HorizontalOffset < viewRect.Left) {
			viewRect.X -= viewRect.Left - (rectangle.Left + HorizontalOffset);
		}

		// Vertical
		if (rectangle.Bottom + VerticalOffset > viewRect.Bottom) {
			viewRect.Y = viewRect.Y + rectangle.Bottom + VerticalOffset - viewRect.Bottom;
		}
		if (rectangle.Top + VerticalOffset < viewRect.Top) {
			viewRect.Y -= viewRect.Top - (rectangle.Top + VerticalOffset);
		}

		SetHorizontalOffset(viewRect.X);
		SetVerticalOffset(viewRect.Y);

		rectangle.Intersect(viewRect);

		return rectangle;
	}
	#endregion
}
