using RW.Base.WPF.Events;

namespace YiffBrowser.BaseFramework.Events;

public class ThemeChangedEvent : PubSubEvent<ThemeChangedEventArgs> {
	public static event EventHandler<ThemeChangedEventArgs>? GlobalChanged;

	public static void NotifyGlobal(ThemeChangedEventArgs args) => GlobalChanged?.Invoke(null, args);
}

public class ThemeChangedEventArgs(bool isDarkTheme) : EventArgs {
	public bool IsDarkTheme { get; } = isDarkTheme;
}
