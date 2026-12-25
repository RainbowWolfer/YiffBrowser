using RW.Common.WPF.Helpers;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Localization;

namespace YiffBrowser.BaseFramework.Shortcuts;

/// <summary>
/// Attached properties for dynamically displaying configured shortcuts on MenuItems and ToolTips.
/// </summary>
public static class ShortcutUI {
	private static readonly List<WeakReference<FrameworkElement>> TrackedElements = [];
	private static bool subscribed;
	private static bool languageSubscribed;

	private static void EnsureSubscribed() {
		if (!subscribed && ShortcutService.Instance is { } svc) {
			svc.ShortcutsChanged += OnShortcutsChanged;
			subscribed = true;
		}
		if (!languageSubscribed) {
			TranslationSource.Instance.PropertyChanged += OnTranslationPropertyChanged;
			languageSubscribed = true;
		}
	}

	private static void OnTranslationPropertyChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(TranslationSource.Version)) {
			OnShortcutsChanged(sender, EventArgs.Empty);
		}
	}

	private static void Track(FrameworkElement element) {
		EnsureSubscribed();
		foreach (WeakReference<FrameworkElement> wr in TrackedElements) {
			if (wr.TryGetTarget(out FrameworkElement? existing) && ReferenceEquals(existing, element)) {
				return;
			}
		}
		TrackedElements.Add(new WeakReference<FrameworkElement>(element));
	}

	private static void OnShortcutsChanged(object? sender, EventArgs e) {
		for (int i = TrackedElements.Count - 1; i >= 0; i--) {
			if (!TrackedElements[i].TryGetTarget(out FrameworkElement? el)) {
				TrackedElements.RemoveAt(i);
				continue;
			}

			void Update() {
				RefreshMenuGesture(el);
				RefreshToolTip(el);
			}

			if (el.Dispatcher.CheckAccess()) {
				Update();
			} else {
				el.Dispatcher.BeginInvoke(Update);
			}
		}
	}

	#region MenuItem InputGestureText (ActionId)

	public static readonly DependencyProperty ActionIdProperty = DependencyProperty.RegisterAttached(
		"ActionId",
		typeof(string),
		typeof(ShortcutUI),
		new PropertyMetadata(null, OnActionIdChanged));

	public static string? GetActionId(DependencyObject obj) => (string?)obj.GetValue(ActionIdProperty);
	public static void SetActionId(DependencyObject obj, string? value) => obj.SetValue(ActionIdProperty, value);

	private static void OnActionIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is FrameworkElement el) {
			Track(el);
			RefreshMenuGesture(el);
		}
	}

	private static void RefreshMenuGesture(FrameworkElement el) {
		if (el is not MenuItem menuItem) {
			return;
		}
		string? actionId = GetActionId(menuItem);
		if (string.IsNullOrWhiteSpace(actionId)) {
			return;
		}
		menuItem.InputGestureText = FormatPrimary(actionId);
	}

	#endregion

	#region Dynamic ToolTip (ToolTipPrefix + ToolTipActionId)

	public static readonly DependencyProperty ToolTipPrefixProperty = DependencyProperty.RegisterAttached(
		"ToolTipPrefix",
		typeof(string),
		typeof(ShortcutUI),
		new PropertyMetadata(null, OnToolTipPropertyChanged));

	public static string? GetToolTipPrefix(DependencyObject obj) => (string?)obj.GetValue(ToolTipPrefixProperty);
	public static void SetToolTipPrefix(DependencyObject obj, string? value) => obj.SetValue(ToolTipPrefixProperty, value);

	public static readonly DependencyProperty ToolTipActionIdProperty = DependencyProperty.RegisterAttached(
		"ToolTipActionId",
		typeof(string),
		typeof(ShortcutUI),
		new PropertyMetadata(null, OnToolTipPropertyChanged));

	public static string? GetToolTipActionId(DependencyObject obj) => (string?)obj.GetValue(ToolTipActionIdProperty);
	public static void SetToolTipActionId(DependencyObject obj, string? value) => obj.SetValue(ToolTipActionIdProperty, value);

	private static void OnToolTipPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is FrameworkElement el) {
			Track(el);
			RefreshToolTip(el);
		}
	}

	private static void RefreshToolTip(FrameworkElement el) {
		string? actionId = GetToolTipActionId(el);
		if (string.IsNullOrWhiteSpace(actionId)) {
			return;
		}
		string prefix = GetToolTipPrefix(el) ?? string.Empty;
		string gesture = FormatPrimary(actionId);
		if (string.IsNullOrEmpty(gesture)) {
			el.ToolTip = prefix;
		} else if (string.IsNullOrEmpty(prefix)) {
			el.ToolTip = gesture;
		} else {
			el.ToolTip = $"{prefix} ({gesture})";
		}
	}

	#endregion

	public static string FormatPrimary(string actionId) {
		if (ShortcutService.Instance is { } svc) {
			return svc.GetDisplayText(actionId, includeSecondary: false);
		}
		return ShortcutRegistry.Find(actionId)?.CreateDefaultPair().ToPrimaryDisplayString() ?? string.Empty;
	}

	public static string FormatCombined(string actionId) {
		if (ShortcutService.Instance is { } svc) {
			return svc.GetDisplayText(actionId, includeSecondary: true);
		}
		return ShortcutRegistry.Find(actionId)?.CreateDefaultPair().ToCombinedDisplayString() ?? string.Empty;
	}
}

public static class ShortcutInputGuard {
	/// <summary>
	/// Attached flag set to true on controls that capture raw keystrokes (e.g. ShortcutCaptureBox).
	/// </summary>
	public static readonly DependencyProperty IsShortcutCaptureActiveProperty = DependencyProperty.RegisterAttached(
		"IsShortcutCaptureActive",
		typeof(bool),
		typeof(ShortcutInputGuard),
		new PropertyMetadata(false));

	public static bool GetIsShortcutCaptureActive(DependencyObject obj) => (bool)obj.GetValue(IsShortcutCaptureActiveProperty);
	public static void SetIsShortcutCaptureActive(DependencyObject obj, bool value) => obj.SetValue(IsShortcutCaptureActiveProperty, value);

	public static bool IsLiveInputElement(DependencyObject? focused) {
		if (focused == null) {
			return false;
		}
		if (focused is UIElement rootUi && (!rootUi.IsVisible || !rootUi.IsEnabled)) {
			return false;
		}
		if (focused is ContentElement { IsEnabled: false }) {
			return false;
		}

		UIElement? deepestUi = focused as UIElement;
		for (DependencyObject? current = focused; current != null; current = ViewHelper.GetParent(current)) {
			if (current is UIElement currentUi) {
				deepestUi ??= currentUi;
				if (currentUi.Visibility != Visibility.Visible || !currentUi.IsEnabled) {
					return false;
				}
				if (currentUi is FrameworkElement { IsLoaded: true } fe && (fe.ActualWidth <= 0.5 || fe.ActualHeight <= 0.5)) {
					return false;
				}
			} else if (current is ContentElement { IsEnabled: false }) {
				return false;
			}

			if (current is Popup { IsOpen: false }
				|| current is FrameworkElement { Parent: Popup { IsOpen: false } }) {
				return false;
			}
		}

		return deepestUi != null && PresentationSource.FromVisual(deepestUi) is { IsDisposed: false };
	}

	public static bool IsCapturingShortcut(DependencyObject? focused) {
		if (!IsLiveInputElement(focused)) {
			return false;
		}
		for (DependencyObject? current = focused; current != null; current = ViewHelper.GetParent(current)) {
			if (GetIsShortcutCaptureActive(current)) {
				return true;
			}
		}
		return false;
	}

	public static bool IsTextInputElement(DependencyObject? focused) {
		if (!IsLiveInputElement(focused)) {
			return false;
		}
		for (DependencyObject? current = focused; current != null; current = ViewHelper.GetParent(current)) {
			if (current is TextBoxBase or PasswordBox) {
				if (current is TextBoxBase tb && tb.IsReadOnly) {
					return false;
				}
				return true;
			}
			if (current is ComboBox { IsEditable: true }) {
				return true;
			}
		}
		return false;
	}

	public static bool IsSelectableReadOnlyDocumentFocused(DependencyObject? focused) {
		if (!IsLiveInputElement(focused)) {
			return false;
		}
		for (DependencyObject? current = focused; current != null; current = ViewHelper.GetParent(current)) {
			if (current is TextBoxBase { IsReadOnly: true } or FlowDocumentScrollViewer { IsSelectionEnabled: true }) {
				return true;
			}
		}
		return false;
	}

	/// <summary>
	/// Determines whether a key event should be suppressed from shortcut dispatching because a text
	/// input control has focus. Allows Escape, F1-F12, and non-editing Ctrl/Alt chords.
	/// For read-only selectable documents, preserves Ctrl+C and Ctrl+A while allowing single-key navigation.
	/// </summary>
	public static bool ShouldSuppressForTextInput(DependencyObject? focused, Key key, ModifierKeys modifiers) {
		ModifierKeys mods = ShortcutGesture.NormalizeModifiers(modifiers);
		if (!IsTextInputElement(focused)) {
			return IsSelectableReadOnlyDocumentFocused(focused)
				&& mods == ModifierKeys.Control
				&& key is Key.C or Key.A;
		}

		if (key == Key.Escape) {
			return false;
		}
		if (key is >= Key.F1 and <= Key.F24) {
			return false;
		}
		if (mods == ModifierKeys.None || mods == ModifierKeys.Shift) {
			return true;
		}

		// Preserve standard text-editing Ctrl shortcuts inside focused text boxes.
		if (mods == ModifierKeys.Control && key is Key.A or Key.C or Key.V or Key.X or Key.Z or Key.Y
			or Key.Left or Key.Right or Key.Home or Key.End or Key.Back or Key.Delete) {
			return true;
		}
		if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key is Key.Left or Key.Right or Key.Home or Key.End or Key.Z) {
			return true;
		}

		return false;
	}
}
