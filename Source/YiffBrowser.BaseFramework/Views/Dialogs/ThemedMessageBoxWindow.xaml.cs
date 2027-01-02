using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Views.Dialogs;

/// <summary>
/// Self-owned themed MessageBox window (Variant B: compact header-first + selectable scrollable body + left Copy button).
/// </summary>
public partial class ThemedMessageBoxWindow : WindowBase {
	private readonly MessageBoxButton buttonLayout;
	private readonly string rawCaption;
	private readonly string rawMessage;
	private DispatcherTimer? copyResetTimer;

	public MessageBoxResult Result { get; private set; } = MessageBoxResult.None;

	public ThemedMessageBoxWindow(
		string messageBoxText,
		string caption,
		MessageBoxButton button,
		MessageBoxImage icon,
		MessageBoxResult defaultResult) {
		InitializeComponent();

		rawCaption = string.IsNullOrWhiteSpace(caption) ? AppConfig.AppName : caption;
		rawMessage = messageBoxText ?? string.Empty;
		buttonLayout = button;

		Title = AppConfig.AppName;
		HeaderTitleText.Text = rawCaption;
		BodyMessageTextBox.Text = rawMessage;
		BodyMessageTextBox.Visibility = string.IsNullOrEmpty(rawMessage) ? Visibility.Collapsed : Visibility.Visible;

		ConfigureIcon(icon);
		ConfigureCopyButton();
		BuildActionButtons(button, defaultResult);

		PreviewKeyDown += ThemedMessageBoxWindow_PreviewKeyDown;
		Closed += (_, _) => copyResetTimer?.Stop();
	}

	private void ConfigureIcon(MessageBoxImage icon) {
		switch (icon) {
			case MessageBoxImage.Information:
				HeaderIconView.Icon = IconNameEnum.Info_Filled;
				HeaderIconView.SetResourceReference(Control.ForegroundProperty, "InfoBrush");
				HeaderIconView.Visibility = Visibility.Visible;
				break;
			case MessageBoxImage.Warning:
				HeaderIconView.Icon = IconNameEnum.Warning_Filled;
				HeaderIconView.SetResourceReference(Control.ForegroundProperty, "WarningBrush");
				HeaderIconView.Visibility = Visibility.Visible;
				break;
			case MessageBoxImage.Error:
				HeaderIconView.Icon = IconNameEnum.ErrorCircle_Filled;
				HeaderIconView.SetResourceReference(Control.ForegroundProperty, "DangerBrush");
				HeaderIconView.Visibility = Visibility.Visible;
				break;
			case MessageBoxImage.Question:
				HeaderIconView.Icon = IconNameEnum.QuestionCircle_Filled;
				HeaderIconView.SetResourceReference(Control.ForegroundProperty, "PrimaryBrush");
				HeaderIconView.Visibility = Visibility.Visible;
				break;
			default:
				HeaderIconView.Visibility = Visibility.Collapsed;
				break;
		}
	}

	private void ConfigureCopyButton() {
		CopyButtonText.Text = LocalizationService.Instance.GetString(LocKeys.Common_Copy);
	}

	private void BuildActionButtons(MessageBoxButton button, MessageBoxResult defaultResult) {
		ActionButtonsPanel.Children.Clear();
		LocalizationService loc = LocalizationService.Instance;

		MessageBoxResult effectiveDefault = defaultResult != MessageBoxResult.None
			? defaultResult
			: button switch {
				MessageBoxButton.OK => MessageBoxResult.OK,
				MessageBoxButton.OKCancel => MessageBoxResult.OK,
				MessageBoxButton.YesNo => MessageBoxResult.Yes,
				MessageBoxButton.YesNoCancel => MessageBoxResult.Yes,
				_ => MessageBoxResult.OK,
			};

		switch (button) {
			case MessageBoxButton.OK:
				AddActionButton(loc.GetString(LocKeys.Common_OK), MessageBoxResult.OK, isPrimary: true, isDefault: true, isCancel: true);
				break;

			case MessageBoxButton.OKCancel:
				AddActionButton(loc.GetString(LocKeys.Common_Cancel), MessageBoxResult.Cancel, isPrimary: false, isDefault: effectiveDefault == MessageBoxResult.Cancel, isCancel: true);
				AddActionButton(loc.GetString(LocKeys.Common_OK), MessageBoxResult.OK, isPrimary: true, isDefault: effectiveDefault != MessageBoxResult.Cancel, isCancel: false);
				break;

			case MessageBoxButton.YesNo:
				AddActionButton(loc.GetString(LocKeys.Common_No), MessageBoxResult.No, isPrimary: false, isDefault: effectiveDefault == MessageBoxResult.No, isCancel: true);
				AddActionButton(loc.GetString(LocKeys.Common_Yes), MessageBoxResult.Yes, isPrimary: true, isDefault: effectiveDefault != MessageBoxResult.No, isCancel: false);
				break;

			case MessageBoxButton.YesNoCancel:
				AddActionButton(loc.GetString(LocKeys.Common_Cancel), MessageBoxResult.Cancel, isPrimary: false, isDefault: effectiveDefault == MessageBoxResult.Cancel, isCancel: true);
				AddActionButton(loc.GetString(LocKeys.Common_No), MessageBoxResult.No, isPrimary: false, isDefault: effectiveDefault == MessageBoxResult.No, isCancel: false);
				AddActionButton(loc.GetString(LocKeys.Common_Yes), MessageBoxResult.Yes, isPrimary: true, isDefault: effectiveDefault == MessageBoxResult.Yes, isCancel: false);
				break;

			default:
				AddActionButton(loc.GetString(LocKeys.Common_OK), MessageBoxResult.OK, isPrimary: true, isDefault: true, isCancel: true);
				break;
		}
	}

	private void AddActionButton(string label, MessageBoxResult targetResult, bool isPrimary, bool isDefault, bool isCancel) {
		Button btn = new() {
			Content = label,
			MinWidth = 76,
			Height = 28,
			Padding = new Thickness(14, 0, 14, 0),
			Margin = ActionButtonsPanel.Children.Count > 0 ? new Thickness(8, 0, 0, 0) : new Thickness(0),
			IsDefault = isDefault,
			IsCancel = isCancel,
		};

		string styleKey = isPrimary ? "ButtonPrimary" : "ButtonDefault";
		if (TryFindResource(styleKey) is Style style) {
			btn.Style = style;
		}

		btn.Click += (_, _) => {
			Result = targetResult;
			DialogResult = targetResult is MessageBoxResult.OK or MessageBoxResult.Yes;
			Close();
		};

		ActionButtonsPanel.Children.Add(btn);
	}

	private void CopyButton_Click(object sender, RoutedEventArgs e) => CopyFullMessageToClipboard();

	private void CopyFullMessageToClipboard() {
		string payload = string.IsNullOrEmpty(rawMessage)
			? rawCaption
			: $"{rawCaption}{Environment.NewLine}{Environment.NewLine}{rawMessage}";

		try {
			Clipboard.SetText(payload);
		} catch {
			return;
		}

		LocalizationService loc = LocalizationService.Instance;
		CopyButtonIcon.Icon = IconNameEnum.Checkmark_Regular;
		CopyButtonIcon.SetResourceReference(Control.ForegroundProperty, "SuccessBrush");
		CopyButtonText.Text = loc.GetString(LocKeys.Common_Copied);
		CopyButtonText.SetResourceReference(TextBlock.ForegroundProperty, "SuccessBrush");

		copyResetTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
		copyResetTimer.Stop();
		copyResetTimer.Tick -= CopyResetTimer_Tick;
		copyResetTimer.Tick += CopyResetTimer_Tick;
		copyResetTimer.Start();
	}

	private void CopyResetTimer_Tick(object? sender, EventArgs e) {
		copyResetTimer?.Stop();
		CopyButtonIcon.Icon = IconNameEnum.Copy_Regular;
		CopyButtonIcon.SetResourceReference(Control.ForegroundProperty, "SecondaryTextBrush");
		CopyButtonText.Text = LocalizationService.Instance.GetString(LocKeys.Common_Copy);
		CopyButtonText.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryTextBrush");
	}

	private void ThemedMessageBoxWindow_PreviewKeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) {
			if (BodyMessageTextBox.SelectionLength == 0) {
				CopyFullMessageToClipboard();
				e.Handled = true;
			}
			return;
		}

		if (Keyboard.Modifiers == ModifierKeys.None && buttonLayout is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel) {
			if (e.Key == Key.Y) {
				Result = MessageBoxResult.Yes;
				DialogResult = true;
				Close();
				e.Handled = true;
			} else if (e.Key == Key.N) {
				Result = MessageBoxResult.No;
				DialogResult = false;
				Close();
				e.Handled = true;
			}
		}
	}
}
