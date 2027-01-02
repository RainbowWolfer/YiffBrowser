using System.Windows;
using System.Windows.Controls;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Bindable password input with reveal eye toggle, replacing HandyControl PasswordBox.
/// </summary>
[TemplatePart(Name = ElementPasswordBox, Type = typeof(PasswordBox))]
[TemplatePart(Name = ElementPlainTextBox, Type = typeof(TextBox))]
public class PasswordBoxEx : Control {
	private const string ElementPasswordBox = "PART_PasswordBox";
	private const string ElementPlainTextBox = "PART_PlainTextBox";

	private PasswordBox? passwordBox;
	private TextBox? plainTextBox;
	private bool isSyncing;

	static PasswordBoxEx() {
		DefaultStyleKeyProperty.OverrideMetadata(
			typeof(PasswordBoxEx),
			new FrameworkPropertyMetadata(typeof(PasswordBoxEx)));
	}

	public static readonly DependencyProperty UnsafePasswordProperty = DependencyProperty.Register(
		nameof(UnsafePassword),
		typeof(string),
		typeof(PasswordBoxEx),
		new FrameworkPropertyMetadata(
			string.Empty,
			FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
			OnUnsafePasswordChanged));

	public string UnsafePassword {
		get => (string)GetValue(UnsafePasswordProperty);
		set => SetValue(UnsafePasswordProperty, value);
	}

	public static readonly DependencyProperty ShowEyeButtonProperty = DependencyProperty.Register(
		nameof(ShowEyeButton),
		typeof(bool),
		typeof(PasswordBoxEx),
		new PropertyMetadata(true));

	public bool ShowEyeButton {
		get => (bool)GetValue(ShowEyeButtonProperty);
		set => SetValue(ShowEyeButtonProperty, value);
	}

	public static readonly DependencyProperty IsPasswordRevealedProperty = DependencyProperty.Register(
		nameof(IsPasswordRevealed),
		typeof(bool),
		typeof(PasswordBoxEx),
		new PropertyMetadata(false, OnIsPasswordRevealedChanged));

	public bool IsPasswordRevealed {
		get => (bool)GetValue(IsPasswordRevealedProperty);
		set => SetValue(IsPasswordRevealedProperty, value);
	}

	private static void OnUnsafePasswordChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PasswordBoxEx box) {
			box.SyncFromProperty();
		}
	}

	private static void OnIsPasswordRevealedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PasswordBoxEx box) {
			box.SyncFromProperty();
		}
	}

	public override void OnApplyTemplate() {
		base.OnApplyTemplate();

		if (passwordBox is not null) {
			passwordBox.PasswordChanged -= PasswordBox_PasswordChanged;
		}
		if (plainTextBox is not null) {
			plainTextBox.TextChanged -= PlainTextBox_TextChanged;
		}

		passwordBox = GetTemplateChild(ElementPasswordBox) as PasswordBox;
		plainTextBox = GetTemplateChild(ElementPlainTextBox) as TextBox;

		if (passwordBox is not null) {
			passwordBox.PasswordChanged += PasswordBox_PasswordChanged;
		}
		if (plainTextBox is not null) {
			plainTextBox.TextChanged += PlainTextBox_TextChanged;
		}

		SyncFromProperty();
	}

	private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e) {
		if (isSyncing || passwordBox is null) {
			return;
		}

		isSyncing = true;
		try {
			string pwd = passwordBox.Password;
			SetCurrentValue(UnsafePasswordProperty, pwd);
			if (plainTextBox is not null && !string.Equals(plainTextBox.Text, pwd, StringComparison.Ordinal)) {
				plainTextBox.Text = pwd;
			}
		} finally {
			isSyncing = false;
		}
	}

	private void PlainTextBox_TextChanged(object sender, TextChangedEventArgs e) {
		if (isSyncing || plainTextBox is null) {
			return;
		}

		isSyncing = true;
		try {
			string pwd = plainTextBox.Text;
			SetCurrentValue(UnsafePasswordProperty, pwd);
			if (passwordBox is not null && !string.Equals(passwordBox.Password, pwd, StringComparison.Ordinal)) {
				passwordBox.Password = pwd;
			}
		} finally {
			isSyncing = false;
		}
	}

	private void SyncFromProperty() {
		if (isSyncing) {
			return;
		}

		isSyncing = true;
		try {
			string pwd = UnsafePassword ?? string.Empty;
			if (passwordBox is not null && !string.Equals(passwordBox.Password, pwd, StringComparison.Ordinal)) {
				passwordBox.Password = pwd;
			}
			if (plainTextBox is not null && !string.Equals(plainTextBox.Text, pwd, StringComparison.Ordinal)) {
				plainTextBox.Text = pwd;
			}
		} finally {
			isSyncing = false;
		}
	}
}
