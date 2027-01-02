using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Controls;

public partial class ShortcutCaptureBox : UserControl {
	public static readonly DependencyProperty GestureProperty = DependencyProperty.Register(
		nameof(Gesture),
		typeof(ShortcutGesture),
		typeof(ShortcutCaptureBox),
		new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnVisualStatePropertyChanged));

	public ShortcutGesture? Gesture {
		get => (ShortcutGesture?)GetValue(GestureProperty);
		set => SetValue(GestureProperty, value);
	}

	public static readonly DependencyProperty HasConflictProperty = DependencyProperty.Register(
		nameof(HasConflict),
		typeof(bool),
		typeof(ShortcutCaptureBox),
		new PropertyMetadata(false, OnVisualStatePropertyChanged));

	public bool HasConflict {
		get => (bool)GetValue(HasConflictProperty);
		set => SetValue(HasConflictProperty, value);
	}

	public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(
		nameof(Placeholder),
		typeof(string),
		typeof(ShortcutCaptureBox),
		new PropertyMetadata(null, OnVisualStatePropertyChanged));

	public string? Placeholder {
		get => (string?)GetValue(PlaceholderProperty);
		set => SetValue(PlaceholderProperty, value);
	}

	public static readonly DependencyProperty IsRecordingProperty = DependencyProperty.Register(
		nameof(IsRecording),
		typeof(bool),
		typeof(ShortcutCaptureBox),
		new PropertyMetadata(false, OnRecordingChanged));

	public bool IsRecording {
		get => (bool)GetValue(IsRecordingProperty);
		private set => SetValue(IsRecordingProperty, value);
	}

	public event EventHandler<ShortcutGesture?>? GestureRecorded;

	public ShortcutCaptureBox() {
		InitializeComponent();
		Loaded += (_, _) => UpdateDisplay();
		LostKeyboardFocus += (_, _) => StopRecording();
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			(_, _) => UpdateDisplay());
	}

	private static void OnVisualStatePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ShortcutCaptureBox box) {
			box.UpdateDisplay();
		}
	}

	private static void OnRecordingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is ShortcutCaptureBox box) {
			ShortcutInputGuard.SetIsShortcutCaptureActive(box, box.IsRecording);
			box.UpdateDisplay();
		}
	}

	private void UpdateDisplay() {
		if (IsRecording) {
			DisplayText.Text = LocalizationService.Instance.GetString(LocKeys.Common_PressKey);
			DisplayText.Opacity = 0.95;
			DisplayText.FontStyle = FontStyles.Italic;
			DisplayText.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
			ClearButton.IsEnabled = false;
			ClearButton.Opacity = 0.25;
			return;
		}

		DisplayText.FontStyle = FontStyles.Normal;
		if (Gesture is { IsEmpty: false } g) {
			DisplayText.Text = g.ToDisplayString();
			DisplayText.Opacity = 1.0;
			DisplayText.SetResourceReference(TextBlock.ForegroundProperty, HasConflict ? "DangerBrush" : "PrimaryTextBrush");
			ClearButton.IsEnabled = true;
			ClearButton.Opacity = 1.0;
		} else {
			DisplayText.Text = Placeholder ?? LocalizationService.Instance.GetString(LocKeys.Common_Unbound);
			DisplayText.Opacity = 0.48;
			DisplayText.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryTextBrush");
			ClearButton.IsEnabled = false;
			ClearButton.Opacity = 0.25;
		}
	}

	private void CaptureBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) {
		e.Handled = true;
		if (IsRecording) {
			StopRecording();
		} else {
			StartRecording();
		}
	}

	private void ClearButton_Click(object sender, RoutedEventArgs e) {
		StopRecording();
		CommitGesture(null);
	}

	private void StartRecording() {
		IsRecording = true;
		Focus();
		Keyboard.Focus(this);
	}

	private void StopRecording() {
		if (IsRecording) {
			IsRecording = false;
		}
	}

	private void CommitGesture(ShortcutGesture? gesture) {
		Gesture = gesture;
		GestureRecorded?.Invoke(this, gesture);
	}

	protected override void OnPreviewKeyDown(KeyEventArgs e) {
		if (!IsRecording) {
			base.OnPreviewKeyDown(e);
			return;
		}

		e.Handled = true;
		Key resolved = ShortcutGesture.ResolveEventKey(e);
		if (resolved == Key.None) {
			// Bare modifier key (Ctrl/Shift/Alt) — keep listening for the main key.
			return;
		}

		ShortcutGesture recorded = ShortcutGesture.FromKey(resolved, Keyboard.Modifiers);
		StopRecording();
		CommitGesture(recorded);
	}

	protected override void OnPreviewMouseDown(MouseButtonEventArgs e) {
		if (!IsRecording) {
			base.OnPreviewMouseDown(e);
			return;
		}

		ShortcutMouseButton mouseBtn = ShortcutGesture.ToShortcutMouseButton(e.ChangedButton);
		if (mouseBtn != ShortcutMouseButton.None) {
			e.Handled = true;
			ShortcutGesture recorded = ShortcutGesture.FromMouse(mouseBtn, Keyboard.Modifiers);
			StopRecording();
			CommitGesture(recorded);
			return;
		}

		if (e.ChangedButton == MouseButton.Right) {
			e.Handled = true;
			StopRecording();
			return;
		}

		base.OnPreviewMouseDown(e);
	}
}
