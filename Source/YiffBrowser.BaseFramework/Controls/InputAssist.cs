using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace YiffBrowser.BaseFramework.Controls;

/// <summary>
/// Minimal attached properties for native TextBox / ComboBox inputs:
/// watermark placeholder, clear button visibility, and optional leading icon.
/// </summary>
public static class InputAssist {
	public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.RegisterAttached(
		"Placeholder",
		typeof(string),
		typeof(InputAssist),
		new FrameworkPropertyMetadata(string.Empty));

	public static string GetPlaceholder(DependencyObject obj) => (string)obj.GetValue(PlaceholderProperty);
	public static void SetPlaceholder(DependencyObject obj, string value) => obj.SetValue(PlaceholderProperty, value);

	public static readonly DependencyProperty ShowClearButtonProperty = DependencyProperty.RegisterAttached(
		"ShowClearButton",
		typeof(bool),
		typeof(InputAssist),
		new FrameworkPropertyMetadata(false));

	public static bool GetShowClearButton(DependencyObject obj) => (bool)obj.GetValue(ShowClearButtonProperty);
	public static void SetShowClearButton(DependencyObject obj, bool value) => obj.SetValue(ShowClearButtonProperty, value);

	public static readonly DependencyProperty LeadingIconProperty = DependencyProperty.RegisterAttached(
		"LeadingIcon",
		typeof(IconNameEnum?),
		typeof(InputAssist),
		new FrameworkPropertyMetadata(null));

	public static IconNameEnum? GetLeadingIcon(DependencyObject obj) => (IconNameEnum?)obj.GetValue(LeadingIconProperty);
	public static void SetLeadingIcon(DependencyObject obj, IconNameEnum? value) => obj.SetValue(LeadingIconProperty, value);

	public static ICommand ClearInputCommand { get; } = new ClearInputCommandImpl();

	private sealed class ClearInputCommandImpl : ICommand {
		public event EventHandler? CanExecuteChanged {
			add { }
			remove { }
		}

		public bool CanExecute(object? parameter) => parameter is TextBox or ComboBox or PasswordBox;

		public void Execute(object? parameter) {
			switch (parameter) {
				case TextBox tb:
					tb.Clear();
					_ = tb.Focus();
					break;
				case ComboBox cb:
					cb.SelectedIndex = -1;
					cb.SelectedItem = null;
					cb.Text = string.Empty;
					break;
				case PasswordBox pb:
					pb.Clear();
					_ = pb.Focus();
					break;
			}
		}
	}
}
