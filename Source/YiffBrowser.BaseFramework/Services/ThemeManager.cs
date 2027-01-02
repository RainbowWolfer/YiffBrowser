using HandyControl.Themes;
using Microsoft.Win32;
using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Events;
using RW.Base.WPF.Interfaces;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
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
	private Color lastAppliedAccent;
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
		if (e.Category != UserPreferenceCategory.General) {
			return;
		}

		Application.Current?.Dispatcher.BeginInvoke(() => {
			ApplyTheme(appSettingsService.Model.ThemeMode, persist: false);
		});
	}

	public void SetCustomResources(bool isDark, Color systemAccent) {
		if (Application.Current is null) {
			return;
		}

		const string ThemePrefix = "/YiffBrowser.Resources;component/";
		string themeName = isDark ? "Dark.xaml" : "Light.xaml";
		Uri newThemeUri = new($"{ThemePrefix}{themeName}", UriKind.RelativeOrAbsolute);
		ResourceDictionary newDict = new() { Source = newThemeUri };

		ApplyAccentPalette(newDict, systemAccent, isDark);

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
		Color systemAccent = ResolveSystemAccentColor();

		if (applied && lastAppliedMode == mode && lastAppliedDark == isDark && lastAppliedAccent == systemAccent) {
			if (persist) {
				appSettingsService.Model.ThemeMode = mode;
				appSettingsService.SaveSettings();
			}

			return;
		}

		lastAppliedMode = mode;
		lastAppliedDark = isDark;
		lastAppliedAccent = systemAccent;
		applied = true;

		WindowFrameTheme.SetCurrentIsDark(isDark);

		// Kept temporarily during Phases 1-3 for remaining HandyControl specialized controls; removed in Phase 4.
		HandyControl.Themes.ThemeManager.Current.UsingSystemTheme = mode == AppThemeMode.FollowSystem;
		HandyControl.Themes.ThemeManager.Current.ApplicationTheme = isDark
			? ApplicationTheme.Dark
			: ApplicationTheme.Light;

		if (Application.Current != null) {
			foreach (WindowBase window in Application.Current.Windows.OfType<WindowBase>()) {
				WindowFrameTheme.Apply(window.WindowHandle, isDark);
			}
		}

		SetCustomResources(isDark, systemAccent);

		if (persist) {
			appSettingsService.Model.ThemeMode = mode;
			appSettingsService.SaveSettings();
		}

		ThemeChangedEventArgs args = new(isDark);
		eventAggregator.GetEvent<ThemeChangedEvent>().Publish(args);
		ThemeChangedEvent.NotifyGlobal(args);
		ThemeChanged?.Invoke(this, args);
	}

	private static Color ResolveSystemAccentColor() {
		try {
			Color glass = SystemParameters.WindowGlassColor;
			if (glass.A > 0) {
				return Color.FromRgb(glass.R, glass.G, glass.B);
			}
		} catch {
		}
		return Color.FromRgb(0x3E, 0xA6, 0x3E);
	}

	private static void ApplyAccentPalette(ResourceDictionary dict, Color accent, bool isDark) {
		Color primary = Color.FromRgb(accent.R, accent.G, accent.B);
		Color darkPrimary = AdjustLightness(primary, -0.08);
		Color lightPrimary = Color.FromArgb(isDark ? (byte)38 : (byte)28, primary.R, primary.G, primary.B);
		Color accentText = EnsureReadableAccentText(primary, isDark);

		dict["PrimaryColor"] = primary;
		dict["DarkPrimaryColor"] = darkPrimary;
		dict["LightPrimaryColor"] = lightPrimary;
		dict["TitleColor"] = primary;
		dict["AccentTextColor"] = accentText;

		dict["PrimaryBrush"] = CreateFrozenBrush(primary);
		dict["DarkPrimaryBrush"] = CreateFrozenBrush(darkPrimary);
		dict["LightPrimaryBrush"] = CreateFrozenBrush(lightPrimary);
		dict["TitleBrush"] = CreateFrozenBrush(primary);
		dict["AccentTextBrush"] = CreateFrozenBrush(accentText);
	}

	private static SolidColorBrush CreateFrozenBrush(Color color) {
		SolidColorBrush brush = new(color);
		brush.Freeze();
		return brush;
	}

	private static Color EnsureReadableAccentText(Color color, bool isDark) {
		(double h, double s, double l) = RgbToHsl(color);
		if (isDark && l < 0.58) {
			l = 0.62;
		} else if (!isDark && l > 0.36) {
			l = 0.32;
		}
		return HslToRgb(h, s, l);
	}

	private static Color AdjustLightness(Color color, double delta) {
		(double h, double s, double l) = RgbToHsl(color);
		return HslToRgb(h, s, Math.Clamp(l + delta, 0.05, 0.95));
	}

	private static (double H, double S, double L) RgbToHsl(Color c) {
		double r = c.R / 255.0;
		double g = c.G / 255.0;
		double b = c.B / 255.0;
		double max = Math.Max(r, Math.Max(g, b));
		double min = Math.Min(r, Math.Min(g, b));
		double l = (max + min) * 0.5;
		if (Math.Abs(max - min) < 1e-6) {
			return (0.0, 0.0, l);
		}
		double d = max - min;
		double s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
		double h;
		if (Math.Abs(max - r) < 1e-6) {
			h = ((g - b) / d) + (g < b ? 6.0 : 0.0);
		} else if (Math.Abs(max - g) < 1e-6) {
			h = ((b - r) / d) + 2.0;
		} else {
			h = ((r - g) / d) + 4.0;
		}
		return (h / 6.0, s, l);
	}

	private static Color HslToRgb(double h, double s, double l) {
		if (s <= 1e-6) {
			byte gray = (byte)Math.Round(l * 255.0);
			return Color.FromRgb(gray, gray, gray);
		}
		double q = l < 0.5 ? l * (1.0 + s) : l + s - (l * s);
		double p = (2.0 * l) - q;
		byte r = (byte)Math.Round(HueToRgb(p, q, h + (1.0 / 3.0)) * 255.0);
		byte g = (byte)Math.Round(HueToRgb(p, q, h) * 255.0);
		byte b = (byte)Math.Round(HueToRgb(p, q, h - (1.0 / 3.0)) * 255.0);
		return Color.FromRgb(r, g, b);
	}

	private static double HueToRgb(double p, double q, double t) {
		if (t < 0.0) {
			t += 1.0;
		}
		if (t > 1.0) {
			t -= 1.0;
		}
		if (t < 1.0 / 6.0) {
			return p + ((q - p) * 6.0 * t);
		}
		if (t < 0.5) {
			return q;
		}
		if (t < 2.0 / 3.0) {
			return p + ((q - p) * ((2.0 / 3.0) - t) * 6.0);
		}
		return p;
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
