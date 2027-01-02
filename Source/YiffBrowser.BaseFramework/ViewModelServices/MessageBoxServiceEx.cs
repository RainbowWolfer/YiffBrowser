using DevExpress.Mvvm;
using RW.Base.WPF.ViewModelServices;
using System.Windows;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.BaseFramework.ViewModelServices;

public class MessageBoxServiceEx : MessageBoxService, IMessageBoxServiceEx {
	public MessageBoxServiceEx() => MessageTitle = AppConfig.AppName;

	public override MessageResult Show(string messageBoxText, string caption, MessageButton button, MessageIcon icon, MessageResult defaultResult) {
		Window? window = AssociatedObject != null ? Window.GetWindow(AssociatedObject) : null;
		MessageBoxResult result = ThemedMessageBox.Show(
			window,
			messageBoxText,
			caption,
			button.ToMessageBoxButton(),
			icon.ToMessageBoxImage(),
			defaultResult.ToMessageBoxResult());

		return result switch {
			MessageBoxResult.None => MessageResult.None,
			MessageBoxResult.OK => MessageResult.OK,
			MessageBoxResult.Cancel => MessageResult.Cancel,
			MessageBoxResult.Abort => MessageResult.Cancel,
			MessageBoxResult.Retry => MessageResult.Cancel,
			MessageBoxResult.Ignore => MessageResult.Cancel,
			MessageBoxResult.Yes => MessageResult.Yes,
			MessageBoxResult.No => MessageResult.No,
			MessageBoxResult.TryAgain => MessageResult.Cancel,
			MessageBoxResult.Continue => MessageResult.Cancel,
			_ => MessageResult.None,
		};
	}
}
