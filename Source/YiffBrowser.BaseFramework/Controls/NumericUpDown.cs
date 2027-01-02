using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Self-owned numeric spinbox with up/down RepeatButtons, keyboard stepping, mouse-wheel support,
/// and clamped TwoWay Value binding.
/// </summary>
[TemplatePart(Name = ElementTextBox, Type = typeof(TextBox))]
[TemplatePart(Name = ElementUpButton, Type = typeof(RepeatButton))]
[TemplatePart(Name = ElementDownButton, Type = typeof(RepeatButton))]
public class NumericUpDown : Control {
	private const string ElementTextBox = "PART_TextBox";
	private const string ElementUpButton = "PART_UpButton";
	private const string ElementDownButton = "PART_DownButton";

	private TextBox? textBox;
	private RepeatButton? upButton;
	private RepeatButton? downButton;
	private bool isSyncingText;

	static NumericUpDown() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(NumericUpDown),
			new FrameworkPropertyMetadata(typeof(NumericUpDown)));
	}

	public static readonly RoutedEvent ValueChangedEvent = EventManager.RegisterRoutedEvent(
		nameof(ValueChanged),
		RoutingStrategy.Bubble,
		typeof(RoutedPropertyChangedEventHandler<double>),
		typeof(NumericUpDown));

	public event RoutedPropertyChangedEventHandler<double> ValueChanged {
		add => AddHandler(ValueChangedEvent, value);
		remove => RemoveHandler(ValueChangedEvent, value);
	}

	public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
		nameof(Value),
		typeof(double),
		typeof(NumericUpDown),
		new FrameworkPropertyMetadata(
			0.0,
			FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.Journal,
			OnValueChanged,
			CoerceValue));

	public double Value {
		get => (double)GetValue(ValueProperty);
		set => SetValue(ValueProperty, value);
	}

	public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
		nameof(Minimum),
		typeof(double),
		typeof(NumericUpDown),
		new PropertyMetadata(0.0, OnRangeChanged));

	public double Minimum {
		get => (double)GetValue(MinimumProperty);
		set => SetValue(MinimumProperty, value);
	}

	public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
		nameof(Maximum),
		typeof(double),
		typeof(NumericUpDown),
		new PropertyMetadata(double.MaxValue, OnRangeChanged));

	public double Maximum {
		get => (double)GetValue(MaximumProperty);
		set => SetValue(MaximumProperty, value);
	}

	public static readonly DependencyProperty IncrementProperty = DependencyProperty.Register(
		nameof(Increment),
		typeof(double),
		typeof(NumericUpDown),
		new PropertyMetadata(1.0));

	public double Increment {
		get => (double)GetValue(IncrementProperty);
		set => SetValue(IncrementProperty, value);
	}

	public static readonly DependencyProperty DecimalPlacesProperty = DependencyProperty.Register(
		nameof(DecimalPlaces),
		typeof(int?),
		typeof(NumericUpDown),
		new PropertyMetadata(null, OnFormatChanged));

	public int? DecimalPlaces {
		get => (int?)GetValue(DecimalPlacesProperty);
		set => SetValue(DecimalPlacesProperty, value);
	}

	public static readonly DependencyProperty ValueFormatProperty = DependencyProperty.Register(
		nameof(ValueFormat),
		typeof(string),
		typeof(NumericUpDown),
		new PropertyMetadata(null, OnFormatChanged));

	public string? ValueFormat {
		get => (string?)GetValue(ValueFormatProperty);
		set => SetValue(ValueFormatProperty, value);
	}

	public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
		nameof(IsReadOnly),
		typeof(bool),
		typeof(NumericUpDown),
		new PropertyMetadata(false));

	public bool IsReadOnly {
		get => (bool)GetValue(IsReadOnlyProperty);
		set => SetValue(IsReadOnlyProperty, value);
	}

	private static object CoerceValue(DependencyObject d, object baseValue) {
		NumericUpDown control = (NumericUpDown)d;
		double raw = baseValue is double v && double.IsFinite(v) ? v : control.Minimum;
		double min = control.Minimum;
		double max = Math.Max(min, control.Maximum);
		double clamped = Math.Clamp(raw, min, max);
		if (control.DecimalPlaces is int places && places >= 0) {
			clamped = Math.Round(clamped, places, MidpointRounding.AwayFromZero);
		}
		return clamped;
	}

	private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		NumericUpDown control = (NumericUpDown)d;
		control.SyncTextFromValue();
		control.RaiseEvent(new RoutedPropertyChangedEventArgs<double>((double)e.OldValue, (double)e.NewValue, ValueChangedEvent));
	}

	private static void OnRangeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		NumericUpDown control = (NumericUpDown)d;
		control.CoerceValue(ValueProperty);
	}

	private static void OnFormatChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		NumericUpDown control = (NumericUpDown)d;
		control.SyncTextFromValue();
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		if (textBox is not null) {
			textBox.TextChanged -= TextBox_TextChanged;
			textBox.LostKeyboardFocus -= TextBox_LostKeyboardFocus;
			textBox.PreviewKeyDown -= TextBox_PreviewKeyDown;
		}
		if (upButton is not null) {
			upButton.Click -= UpButton_Click;
		}
		if (downButton is not null) {
			downButton.Click -= DownButton_Click;
		}

		textBox = GetTemplateChild(ElementTextBox) as TextBox;
		upButton = GetTemplateChild(ElementUpButton) as RepeatButton;
		downButton = GetTemplateChild(ElementDownButton) as RepeatButton;

		if (textBox is not null) {
			textBox.TextChanged += TextBox_TextChanged;
			textBox.LostKeyboardFocus += TextBox_LostKeyboardFocus;
			textBox.PreviewKeyDown += TextBox_PreviewKeyDown;
		}
		if (upButton is not null) {
			upButton.Click += UpButton_Click;
		}
		if (downButton is not null) {
			downButton.Click += DownButton_Click;
		}

		SyncTextFromValue();
	}

	protected override void OnPreviewMouseWheel(MouseWheelEventArgs e) {
		base.OnPreviewMouseWheel(e);
		if (!IsReadOnly && IsKeyboardFocusWithin && e.Delta != 0) {
			Step(e.Delta > 0 ? Increment : -Increment);
			e.Handled = true;
		}
	}

	private void UpButton_Click(object sender, RoutedEventArgs e) {
		if (!IsReadOnly) {
			Step(Increment);
		}
	}

	private void DownButton_Click(object sender, RoutedEventArgs e) {
		if (!IsReadOnly) {
			Step(-Increment);
		}
	}

	private void TextBox_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (IsReadOnly) {
			return;
		}

		if (e.Key == Key.Up) {
			Step(Increment);
			e.Handled = true;
		} else if (e.Key == Key.Down) {
			Step(-Increment);
			e.Handled = true;
		} else if (e.Key == Key.Enter) {
			CommitText();
		}
	}

	private void TextBox_TextChanged(object sender, TextChangedEventArgs e) {
		if (isSyncingText || textBox is null) {
			return;
		}

		string raw = textBox.Text.Trim();
		if (string.IsNullOrEmpty(raw) || raw is "-" or "." or "-.") {
			return;
		}

		if (double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed)
			|| double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) {
			double min = Minimum;
			double max = Math.Max(min, Maximum);
			if (parsed >= min && parsed <= max) {
				isSyncingText = true;
				try {
					SetCurrentValue(ValueProperty, parsed);
				} finally {
					isSyncingText = false;
				}
			}
		}
	}

	private void TextBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => CommitText();

	private void CommitText() {
		if (textBox is null) {
			return;
		}

		string raw = textBox.Text.Trim();
		if (double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed)
			|| double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) {
			SetCurrentValue(ValueProperty, Math.Clamp(parsed, Minimum, Math.Max(Minimum, Maximum)));
		}
		SyncTextFromValue();
	}

	private void Step(double delta) {
		double next = Math.Clamp(Value + delta, Minimum, Math.Max(Minimum, Maximum));
		if (DecimalPlaces is int places && places >= 0) {
			next = Math.Round(next, places, MidpointRounding.AwayFromZero);
		}
		SetCurrentValue(ValueProperty, next);
		SyncTextFromValue();
	}

	private void SyncTextFromValue() {
		if (isSyncingText || textBox is null) {
			return;
		}

		isSyncingText = true;
		try {
			string formatted = FormatValue(Value);
			if (!string.Equals(textBox.Text, formatted, StringComparison.Ordinal)) {
				textBox.Text = formatted;
				textBox.CaretIndex = formatted.Length;
			}
		} finally {
			isSyncingText = false;
		}
	}

	private string FormatValue(double value) {
		if (!string.IsNullOrEmpty(ValueFormat)) {
			return value.ToString(ValueFormat, CultureInfo.CurrentCulture);
		}
		if (DecimalPlaces is int places && places >= 0) {
			return value.ToString($"F{places}", CultureInfo.CurrentCulture);
		}
		return value.ToString(CultureInfo.CurrentCulture);
	}
}
