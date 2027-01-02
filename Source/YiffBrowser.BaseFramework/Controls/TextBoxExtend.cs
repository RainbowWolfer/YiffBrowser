using System.Windows;
using System.Windows.Controls;

namespace YiffBrowser.BaseFramework.Controls;

public class TextBoxExtend : TextBox {
	public static readonly DependencyProperty BindableSelectionStartProperty = DependencyProperty.Register(
		nameof(BindableSelectionStart),
		typeof(int),
		typeof(TextBoxExtend),
		new PropertyMetadata(OnBindableSelectionStartChanged)
	);

	public static readonly DependencyProperty BindableSelectionLengthProperty = DependencyProperty.Register(
		nameof(BindableSelectionLength),
		typeof(int),
		typeof(TextBoxExtend),
		new PropertyMetadata(OnBindableSelectionLengthChanged)
	);

	private bool changeFromUI;

	public TextBoxExtend() : base() => SelectionChanged += OnSelectionChanged;

	public int BindableSelectionStart {
		get => (int)GetValue(BindableSelectionStartProperty);
		set => SetValue(BindableSelectionStartProperty, value);
	}

	public int BindableSelectionLength {
		get => (int)GetValue(BindableSelectionLengthProperty);
		set => SetValue(BindableSelectionLengthProperty, value);
	}

	private static void OnBindableSelectionStartChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args) {
		TextBoxExtend textBox = (TextBoxExtend)dependencyObject;

		if (!textBox.changeFromUI) {
			int newValue = (int)args.NewValue;
			textBox.SelectionStart = newValue;
		} else {
			textBox.changeFromUI = false;
		}
	}

	private static void OnBindableSelectionLengthChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args) {
		TextBoxExtend textBox = (TextBoxExtend)dependencyObject;

		if (!textBox.changeFromUI) {
			int newValue = (int)args.NewValue;
			textBox.SelectionLength = newValue;
		} else {
			textBox.changeFromUI = false;
		}
	}

	private void OnSelectionChanged(object sender, RoutedEventArgs e) {
		if (BindableSelectionStart != SelectionStart) {
			changeFromUI = true;
			BindableSelectionStart = SelectionStart;
		}

		if (BindableSelectionLength != SelectionLength) {
			changeFromUI = true;
			BindableSelectionLength = SelectionLength;
		}
	}
}
