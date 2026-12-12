using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;

namespace YiffBrowser.E621.Controls;

public class PostCardListBox : VariableSizedWrapGridView {

	public bool AllowSelection {
		get => (bool)GetValue(AllowSelectionProperty);
		set => SetValue(AllowSelectionProperty, value);
	}

	public static readonly DependencyProperty AllowSelectionProperty = DependencyProperty.Register(
		nameof(AllowSelection),
		typeof(bool),
		typeof(PostCardListBox),
		new PropertyMetadata(false)
	);

	private ScrollViewer? scrollViewer;

	public PostCardListBox() {
		SizeChanged += (_, _) => RefreshDownloadVisibility();
		Loaded += (_, _) => RefreshDownloadVisibility();
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();
		if (scrollViewer != null) {
			scrollViewer.ScrollChanged -= ScrollViewer_ScrollChanged;
		}

		scrollViewer = GetTemplateChild("PART_ScrollViewer") as ScrollViewer;
		if (scrollViewer != null) {
			scrollViewer.ScrollChanged += ScrollViewer_ScrollChanged;
		}
	}

	protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e) {
		base.OnItemsChanged(e);
		Dispatcher.BeginInvoke(RefreshDownloadVisibility, DispatcherPriority.Loaded);
	}

	private void ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e) {
		RefreshDownloadVisibility();
	}

	public void RefreshDownloadVisibility() {
		if (scrollViewer == null) {
			return;
		}

		foreach (object? item in Items) {
			if (item is not PostCardControl card) {
				continue;
			}

			if (ItemContainerGenerator.ContainerFromItem(card) is not FrameworkElement container) {
				card.SetInViewport(false);
				continue;
			}

			card.SetInViewport(IsInViewport(container, scrollViewer));
		}
	}

	private static bool IsInViewport(FrameworkElement element, ScrollViewer viewer) {
		if (!element.IsVisible || element.ActualWidth < 1 || element.ActualHeight < 1) {
			return false;
		}

		try {
			GeneralTransform transform = element.TransformToAncestor(viewer);
			Rect bounds = transform.TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
			Rect viewport = new(0, 0, viewer.ViewportWidth, viewer.ViewportHeight);
			viewport.Inflate(0, 400);
			return viewport.IntersectsWith(bounds);
		} catch (InvalidOperationException) {
			return false;
		}
	}

	protected override void PrepareContainerForItemOverride(DependencyObject element, object item) {
		base.PrepareContainerForItemOverride(element, item);
	}

	protected override DependencyObject GetContainerForItemOverride() => new PostCardListBoxItem(this);

	protected override bool IsItemItsOwnContainerOverride(object item) => item is PostCardListBoxItem;
}

public class PostCardListBoxItem : ListBoxItemEx {
	static PostCardListBoxItem() {
		// Use a dedicated default style key so construction does not pick up the theme
		// ListBoxItem style (RelativeSource FindAncestor ItemsControl → Error 4 off-tree).
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(PostCardListBoxItem),
			new FrameworkPropertyMetadata(typeof(PostCardListBoxItem)));
	}

	public PostCardListBoxItem(PostCardListBox parentListBox) {
		ParentListBox = parentListBox;
	}

	public PostCardListBox ParentListBox { get; }

	protected override void OnSelected(RoutedEventArgs e) {
		base.OnSelected(e);
	}

	protected override void OnUnselected(RoutedEventArgs e) {
		base.OnUnselected(e);
	}

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) {
		base.OnMouseLeftButtonDown(e);
	}

	protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) {
		base.OnMouseRightButtonDown(e);
	}
}
