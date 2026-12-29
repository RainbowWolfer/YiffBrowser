using RW.Base.WPF.Events;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.BaseFramework.Events;

public class AppSettingsChangedEvent : PubSubEvent<AppSettingsChangedEventArgs> {
	public static event EventHandler<AppSettingsChangedEventArgs>? GlobalChanged;

	public static void RaiseGlobalChanged(AppSettingsModel model) =>
		GlobalChanged?.Invoke(null, new AppSettingsChangedEventArgs(model));
}

public class AppSettingsChangedEventArgs(AppSettingsModel model) : EventArgs {
	public AppSettingsModel Model { get; } = model;
}