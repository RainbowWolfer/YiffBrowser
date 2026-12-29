using HandyControl.Themes;
using Microsoft.Win32;
using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Events;
using RW.Base.WPF.Interfaces;
using System.Collections.ObjectModel;
using System.Windows;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;

namespace YiffBrowser.BaseFramework.Services;

public interface IThemeManager : ISingletonDependency, IDisposable {
	event TypedEventHandler<IThemeManager, ThemeChangedEventArgs>? ThemeChanged;

	bool IsDarkTheme();
	void ToggleTheme();
	void ApplyTheme(AppThemeMode mode, bool persist);
}

internal class ThemeManager(IEventAggregator eventAggregator, IAppSettingsService appSettingsService) : IThemeManager, IAppInitialize {
	public event TypedEventHandler<IThemeManager, ThemeChangedEventArgs>? ThemeChanged;

	private AppThemeMode lastAppliedMode;
	private bool lastAppliedDark;
	private bool applied;
	private bool systemEventsSubscribed;

	string IAppInitialize.Description => "";
	int IPriority.Priority => IntPriority.Higher;

	void IAppInitialize.AppInitialize(IStatusReport statusReport) {
		ApplyTheme(appSettingsService.Model.ThemeMode, persist: false);
		eventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(args => ApplyTheme(args.Model.ThemeMode, persist: false));
		if (!systemEventsSubscribed) {
			systemEventsSubscribed = true;
			SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
		}
	}

	public void Dispose() {
		if (systemEventsSubscribed) {
			systemEventsSubscribed = false;
			SystemEvents.UserPreferenceChanged -= SystemEvents_UserPreferenceChanged;
		}
	}

	private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) {
		if (e.Category != UserPreferenceCategory.General || appSettingsService.Model.ThemeMode != AppThemeMode.FollowSystem) {
			return;
		}

		Application.Current?.Dispatcher.BeginInvoke(() => {
			if (appSettingsService.Model.ThemeMode == AppThemeMode.FollowSystem) {
				ApplyTheme(AppThemeMode.FollowSystem, persist: false);
			}
		});
	}

	public void SetCustomResources(bool isDark) {
		const string ThemePrefix = "/YiffBrowser.Resources;component/";
		string themeName = isDark ? "Dark.xaml" : "Light.xaml";
		Uri newThemeUri = new($"{ThemePrefix}{themeName}", UriKind.RelativeOrAbsolute);
		ResourceDictionary newDict = new() { Source = newThemeUri };
		Collection<ResourceDictionary> mergedDicts = Application.Current.Resources.MergedDictionaries;

		bool themeReplaced = false;
		for (int i = 0; i < mergedDicts.Count; i++) {
			ResourceDictionary dict = mergedDicts[i];
			if (dict.Source != null && dict.Source.OriginalString.Contains(ThemePrefix) && (
				dict.Source.OriginalString.Contains("Light.xaml")
				|| dict.Source.OriginalString.Contains("Dark.xaml")
			)) {
				mergedDicts[i] = newDict;
				themeReplaced = true;
				break;
			}
		}

		if (!themeReplaced) {
			mergedDicts.Add(newDict);
		}
	}

	public bool IsDarkTheme() => WindowFrameTheme.IsDark();

	public void ToggleTheme() {
		bool isDark = !IsDarkTheme();
		ApplyTheme(isDark ? AppThemeMode.Dark : AppThemeMode.Light, persist: true);
	}

	public void ApplyTheme(AppThemeMode mode, bool persist) {
		bool isDark = mode switch {
			AppThemeMode.Light => false,
			AppThemeMode.Dark => true,
			_ => IsWindowsDarkTheme(),
		};

		if (applied && lastAppliedMode == mode && lastAppliedDark == isDark) {
			if (persist) {
				appSettingsService.Model.ThemeMode = mode;
				appSettingsService.SaveSettings();
			}

			return;
		}

		lastAppliedMode = mode;
		lastAppliedDark = isDark;
		applied = true;

		HandyControl.Themes.ThemeManager.Current.UsingSystemTheme = mode == AppThemeMode.FollowSystem;
		HandyControl.Themes.ThemeManager.Current.ApplicationTheme = isDark
			? ApplicationTheme.Dark
			: ApplicationTheme.Light;

		if (Application.Current != null) {
			foreach (WindowBase window in Application.Current.Windows.OfType<WindowBase>()) {
				WindowFrameTheme.Apply(window.WindowHandle, isDark);
			}
		}

		SetCustomResources(isDark);

		if (persist) {
			appSettingsService.Model.ThemeMode = mode;
			appSettingsService.SaveSettings();
		}

		ThemeChangedEventArgs args = new(isDark);
		eventAggregator.GetEvent<ThemeChangedEvent>().Publish(args);
		ThemeChangedEvent.NotifyGlobal(args);
		ThemeChanged?.Invoke(this, args);
	}

	private static bool IsWindowsDarkTheme() {
		try {
			using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
			object? value = key?.GetValue("AppsUseLightTheme");
			return value is int light && light == 0;
		} catch {
			return true;
		}
	}
}
