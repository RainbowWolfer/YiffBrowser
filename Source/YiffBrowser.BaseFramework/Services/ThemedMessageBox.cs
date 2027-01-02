using System.Windows;
using YiffBrowser.BaseFramework.Views.Dialogs;

namespace YiffBrowser.BaseFramework.Services;

public sealed record ThemedMessageBoxRequest(
	Window? Owner,
	string MessageBoxText,
	string Caption,
	MessageBoxButton Button,
	MessageBoxImage Icon,
	MessageBoxResult DefaultResult);

/// <summary>
/// Application-wide themed MessageBox entry point replacing HandyControl.Controls.MessageBox.
/// </summary>
public static class ThemedMessageBox {
	/// <summary>
	/// Optional override hook for automated unit tests to intercept dialogs without showing a modal window.
	/// </summary>
	public static Func<ThemedMessageBoxRequest, MessageBoxResult>? TestOverrideHandler { get; set; }

	public static MessageBoxResult Show(
		string messageBoxText,
		string caption = "",
		MessageBoxButton button = MessageBoxButton.OK,
		MessageBoxImage icon = MessageBoxImage.None,
		MessageBoxResult defaultResult = MessageBoxResult.None) =>
		Show(null, messageBoxText, caption, button, icon, defaultResult);

	public static MessageBoxResult Show(
		Window? owner,
		string messageBoxText,
		string caption = "",
		MessageBoxButton button = MessageBoxButton.OK,
		MessageBoxImage icon = MessageBoxImage.None,
		MessageBoxResult defaultResult = MessageBoxResult.None) {
		ThemedMessageBoxRequest request = new(owner, messageBoxText, caption, button, icon, defaultResult);
		if (TestOverrideHandler is { } handler) {
			return handler(request);
		}

		Window? resolvedOwner = ResolveOwner(owner);
		ThemedMessageBoxWindow dialog = new(messageBoxText, caption, button, icon, defaultResult);
		if (resolvedOwner is not null) {
			dialog.Owner = resolvedOwner;
			dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		} else {
			dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
		}

		_ = dialog.ShowDialog();
		return ResolveFinalResult(dialog.Result, button);
	}

	internal static MessageBoxResult ResolveFinalResult(MessageBoxResult rawResult, MessageBoxButton button) {
		if (rawResult != MessageBoxResult.None) {
			return rawResult;
		}
		return button switch {
			MessageBoxButton.OK => MessageBoxResult.OK,
			MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
			MessageBoxButton.YesNo => MessageBoxResult.No,
			MessageBoxButton.YesNoCancel => MessageBoxResult.Cancel,
			_ => MessageBoxResult.None,
		};
	}

	private static Window? ResolveOwner(Window? explicitOwner) {
		if (explicitOwner is not null && explicitOwner.IsVisible && explicitOwner.IsLoaded) {
			return explicitOwner;
		}
		Application? app = Application.Current;
		if (app is null) {
			return null;
		}
		foreach (Window window in app.Windows) {
			if (window.IsActive && window.IsVisible && window.IsLoaded) {
				return window;
			}
		}
		return app.MainWindow is { IsVisible: true, IsLoaded: true } main ? main : null;
	}
}
