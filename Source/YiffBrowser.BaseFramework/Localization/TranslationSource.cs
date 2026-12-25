using System.ComponentModel;
using System.Windows;

namespace YiffBrowser.BaseFramework.Localization;

public sealed class TranslationSource : INotifyPropertyChanged {
	public static TranslationSource Instance { get; } = new();

	private int version;

	public event PropertyChangedEventHandler? PropertyChanged;

	private TranslationSource() { }

	public int Version => version;

	public string this[string key] => LocalizationService.Instance.GetString(key);

	public void NotifyLanguageChanged() {
		Action raise = () => {
			version++;
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Version)));
			LocalizedEnumRegistry.RefreshAll();
		};

		Application? app = Application.Current;
		if (app == null || app.Dispatcher.CheckAccess()) {
			raise();
		} else {
			_ = app.Dispatcher.BeginInvoke(raise);
		}
	}
}
