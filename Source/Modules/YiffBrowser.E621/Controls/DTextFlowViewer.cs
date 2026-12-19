using RW.Common.WPF.Helpers;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.E621.DText;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Controls;

internal sealed class DTextSpoilerState {
	public bool IsRevealed { get; set; }
	public string? CustomTitle { get; init; }
	public List<(TextElement Element, object? OriginalForeground, TextDecorationCollection? OriginalDecorations)> SavedStyles { get; } = [];
	public Brush HiddenBackground { get; set; } = new SolidColorBrush(Color.FromRgb(42, 42, 46));
	public Brush RevealedBackground { get; set; } = new SolidColorBrush(Color.FromArgb(28, 128, 128, 128));
	public Brush? RevealedForeground { get; set; }
}

internal sealed class DTextFlowViewer : FlowDocumentScrollViewer {
	private Point? mouseDownPoint;
	private MouseButton? mouseDownButton;
	private DependencyObject? mouseDownTarget;
	private ScrollViewer? innerContentHost;

	public ModuleType ModuleType { get; set; } = ModuleType.E621;
	public E621MainViewModel? MainViewModel { get; set; }
	public Action<DTextLinkTarget>? OnLinkNavigated { get; set; }

	public DTextFlowViewer() {
		IsToolBarVisible = false;
		IsSelectionEnabled = true;
		InputMethod.SetIsInputMethodEnabled(this, false);
		HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
		VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
		MinZoom = 100;
		MaxZoom = 100;
		Zoom = 100;
		IsTabStop = false;
		FocusVisualStyle = null;
		Background = Brushes.Transparent;
		BorderThickness = new Thickness(0);
		Padding = new Thickness(0);
		Margin = new Thickness(0);

		PreviewMouseDown += OnViewerPreviewMouseDown;
		PreviewMouseUp += OnViewerPreviewMouseUp;
	}

	public override void OnApplyTemplate() {
		if (innerContentHost != null) {
			innerContentHost.PreviewMouseWheel -= OnInnerHostPreviewMouseWheel;
		}
		base.OnApplyTemplate();
		innerContentHost = GetTemplateChild("PART_ContentHost") as ScrollViewer;
		if (innerContentHost != null) {
			innerContentHost.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
			innerContentHost.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
			innerContentHost.PreviewMouseWheel += OnInnerHostPreviewMouseWheel;
		}
	}

	protected override void OnMouseWheel(MouseWheelEventArgs e) {
		e.Handled = true;
		ForwardWheelToParent(e);
	}

	private void OnInnerHostPreviewMouseWheel(object sender, MouseWheelEventArgs e) {
		e.Handled = true;
		ForwardWheelToParent(e);
	}

	private void ForwardWheelToParent(MouseWheelEventArgs e) {
		if (ViewHelper.GetParent(this) is UIElement parent) {
			MouseWheelEventArgs forwarded = new(e.MouseDevice, e.Timestamp, e.Delta) {
				RoutedEvent = MouseWheelEvent,
				Source = this,
			};
			parent.RaiseEvent(forwarded);
		}
	}

	public DTextLinkTarget? FindLinkTargetAt(DependencyObject? source) {
		for (DependencyObject? current = source; current != null && !ReferenceEquals(current, this); current = ViewHelper.GetParent(current)) {
			if (current is Span { Tag: DTextSpoilerState { IsRevealed: false } }) {
				return null;
			}
			if (current is Hyperlink { Tag: DTextLinkTarget target }) {
				return target;
			}
		}
		return null;
	}

	private (Hyperlink? Link, Span? UnrevealedSpoiler, Span? RevealedSpoiler) HitTestInteractive(DependencyObject? source) {
		Hyperlink? link = null;
		Span? innerMostSpoiler = null;
		for (DependencyObject? current = source; current != null && !ReferenceEquals(current, this); current = ViewHelper.GetParent(current)) {
			if (link == null && current is Hyperlink h && h.Tag is DTextLinkTarget) {
				link = h;
			}
			if (innerMostSpoiler == null && current is Span s && s.Tag is DTextSpoilerState) {
				innerMostSpoiler = s;
			}
		}
		if (innerMostSpoiler is { Tag: DTextSpoilerState { IsRevealed: false } }) {
			return (null, innerMostSpoiler, null);
		}
		return (link, null, innerMostSpoiler);
	}

	private void OnViewerPreviewMouseDown(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton is not (MouseButton.Left or MouseButton.Middle)) {
			mouseDownPoint = null;
			mouseDownButton = null;
			mouseDownTarget = null;
			return;
		}

		(Hyperlink? link, Span? unrevealedSpoiler, Span? revealedSpoiler) = HitTestInteractive(e.OriginalSource as DependencyObject);
		mouseDownPoint = e.GetPosition(this);
		mouseDownButton = e.ChangedButton;
		mouseDownTarget = (DependencyObject?)unrevealedSpoiler ?? (DependencyObject?)link ?? revealedSpoiler;

		// Prevent middle-click auto-scroll panning widget when clicking a link.
		if (e.ChangedButton == MouseButton.Middle && link != null) {
			e.Handled = true;
		}
	}

	private void OnViewerPreviewMouseUp(object sender, MouseButtonEventArgs e) {
		Point? startPoint = mouseDownPoint;
		MouseButton? startButton = mouseDownButton;
		DependencyObject? startTarget = mouseDownTarget;
		mouseDownPoint = null;
		mouseDownButton = null;
		mouseDownTarget = null;

		if (startPoint == null || startButton != e.ChangedButton || startTarget == null) {
			return;
		}

		Point endPoint = e.GetPosition(this);
		if (Math.Abs(endPoint.X - startPoint.Value.X) > SystemParameters.MinimumHorizontalDragDistance
			|| Math.Abs(endPoint.Y - startPoint.Value.Y) > SystemParameters.MinimumVerticalDragDistance) {
			return;
		}

		if (Selection != null && !Selection.IsEmpty) {
			return;
		}

		(Hyperlink? link, Span? unrevealedSpoiler, Span? revealedSpoiler) = HitTestInteractive(e.OriginalSource as DependencyObject);

		if (e.ChangedButton == MouseButton.Left && unrevealedSpoiler != null && ReferenceEquals(startTarget, unrevealedSpoiler)) {
			SetSpoilerRevealed(unrevealedSpoiler, true);
			e.Handled = true;
			return;
		}

		if (link is { Tag: DTextLinkTarget target } && ReferenceEquals(startTarget, link)) {
			bool background = e.ChangedButton == MouseButton.Middle
				|| Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
			if (DTextLinkNavigator.Navigate(target, ModuleType, this, MainViewModel, openInBackground: background)) {
				OnLinkNavigated?.Invoke(target);
			}
			e.Handled = true;
			return;
		}

		if (e.ChangedButton == MouseButton.Left && revealedSpoiler != null && ReferenceEquals(startTarget, revealedSpoiler)) {
			SetSpoilerRevealed(revealedSpoiler, false);
			e.Handled = true;
		}
	}

	internal static void CaptureSpoilerStyles(Span spoilerSpan, DTextSpoilerState state) {
		state.SavedStyles.Clear();
		CaptureRecursive(spoilerSpan, state);
		SetSpoilerRevealed(spoilerSpan, false);
	}

	private static void CaptureRecursive(TextElement element, DTextSpoilerState state) {
		object? origFg = element.ReadLocalValue(TextElement.ForegroundProperty);
		TextDecorationCollection? origDec = element is Inline inl && inl.ReadLocalValue(Inline.TextDecorationsProperty) is TextDecorationCollection dc
			? dc
			: null;
		state.SavedStyles.Add((element, origFg, origDec));

		if (element is Span span) {
			foreach (Inline child in span.Inlines) {
				CaptureRecursive(child, state);
			}
		}
	}

	internal static void SetSpoilerRevealed(Span spoilerSpan, bool revealed) {
		if (spoilerSpan.Tag is not DTextSpoilerState state) {
			return;
		}

		state.IsRevealed = revealed;
		if (revealed) {
			spoilerSpan.Background = state.RevealedBackground;
			spoilerSpan.ToolTip = "Click to hide spoiler";
			foreach ((TextElement element, object? origFg, TextDecorationCollection? origDec) in state.SavedStyles) {
				if (origFg == DependencyProperty.UnsetValue) {
					element.ClearValue(TextElement.ForegroundProperty);
				} else if (origFg is Brush b) {
					element.Foreground = b;
				}
				if (element is Inline inl) {
					if (origDec != null) {
						inl.TextDecorations = origDec;
					} else {
						inl.ClearValue(Inline.TextDecorationsProperty);
					}
				}
			}
			if (state.RevealedForeground != null && ReferenceEquals(spoilerSpan.ReadLocalValue(TextElement.ForegroundProperty), DependencyProperty.UnsetValue)) {
				spoilerSpan.Foreground = state.RevealedForeground;
			}
		} else {
			spoilerSpan.Background = state.HiddenBackground;
			spoilerSpan.ToolTip = string.IsNullOrWhiteSpace(state.CustomTitle)
				? "Spoiler (click to reveal)"
				: $"{state.CustomTitle} (click to reveal)";
			foreach ((TextElement element, _, _) in state.SavedStyles) {
				element.Foreground = Brushes.Transparent;
				if (element is Inline inl) {
					inl.TextDecorations = null;
				}
			}
		}
	}
}
