using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

internal static class LocalCollectionDialogs {
	public static string? PromptName(Window? owner, string title, string initialValue = "", string? placeholder = null) {
		LocalizationService loc = LocalizationService.Instance;
		string resolvedPlaceholder = placeholder ?? loc.GetString(LocKeys.E621_Collections_NamePlaceholder);
		WindowBase dialog = new() {
			Title = title,
			Width = 380,
			SizeToContent = SizeToContent.Height,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = false,
			WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
			Owner = owner,
		};

		if (Application.Current?.TryFindResource("WindowBaseStyle") is Style winStyle) {
			dialog.Style = winStyle;
		}

		TextBox nameBox = new() {
			Text = initialValue ?? string.Empty,
			Margin = new Thickness(0, 6, 0, 14),
			Padding = new Thickness(8, 6, 8, 6),
			FontSize = 14,
		};
		HandyControl.Controls.InfoElement.SetPlaceholder(nameBox, resolvedPlaceholder);

		Button cancelBtn = new() {
			Content = loc.GetString(LocKeys.Common_Cancel),
			MinWidth = 76,
			Height = 30,
			Margin = new Thickness(0, 0, 8, 0),
			IsCancel = true,
		};

		Button okBtn = new() {
			Content = loc.GetString(LocKeys.Common_OK),
			MinWidth = 76,
			Height = 30,
			IsDefault = true,
		};
		if (Application.Current?.TryFindResource("ButtonPrimary") is Style primaryStyle) {
			okBtn.Style = primaryStyle;
		}

		string? result = null;
		okBtn.Click += (_, _) => {
			string trimmed = nameBox.Text.Trim();
			if (string.IsNullOrWhiteSpace(trimmed)) {
				nameBox.Focus();
				return;
			}
			result = trimmed;
			dialog.DialogResult = true;
		};

		StackPanel buttons = new() {
			Orientation = Orientation.Horizontal,
			HorizontalAlignment = HorizontalAlignment.Right,
		};
		buttons.Children.Add(cancelBtn);
		buttons.Children.Add(okBtn);

		StackPanel body = new() {
			Margin = new Thickness(16),
		};
		body.Children.Add(new TextBlock {
			Text = loc.GetString(LocKeys.E621_Collections_NameLabel),
			FontSize = 12,
			Opacity = 0.78,
		});
		body.Children.Add(nameBox);
		body.Children.Add(buttons);

		Border rootBorder = new() {
			Child = body,
		};
		rootBorder.SetResourceReference(Border.BackgroundProperty, "RegionBrush");

		dialog.Content = new WindowContent { Content = rootBorder };
		dialog.Loaded += (_, _) => {
			nameBox.Focus();
			nameBox.SelectAll();
			Keyboard.Focus(nameBox);
		};

		return dialog.ShowDialog() == true ? result : null;
	}
}
