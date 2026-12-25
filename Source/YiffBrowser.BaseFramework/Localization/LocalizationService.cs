using HandyControl.Tools;
using RW.Base.WPF.Events;
using RW.Base.WPF.Interfaces;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Localization;

public sealed class LocalizationService : ILocalizationService, IAppInitialize {
	private static readonly CultureInfo InitialSystemUiCulture = CultureInfo.CurrentUICulture;
	private static readonly object InstanceLock = new();
	private static LocalizationService? instance;

	public static LocalizationService Instance {
		get {
			if (instance != null) {
				return instance;
			}
			lock (InstanceLock) {
				return instance ??= new LocalizationService();
			}
		}
	}

	private readonly IEventAggregator? eventAggregator;
	private readonly IAppSettingsService? appSettingsService;
	private readonly AppFolderConfig? appFolderConfig;
	private readonly IAppLog? appLog;

	private readonly object packLock = new();
	private Dictionary<string, string> englishEntries = new(StringComparer.Ordinal);
	private Dictionary<string, ParsedLocalePack> builtInPacks = new(StringComparer.OrdinalIgnoreCase);
	private Dictionary<string, ParsedLocalePack> effectivePacks = new(StringComparer.OrdinalIgnoreCase);
	private readonly ConcurrentDictionary<string, string> computedFurryCache = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, string> computedPseudoCache = new(StringComparer.Ordinal);
	private readonly ObservableCollection<LanguageOptionItem> availableLanguages = [];

	private string requestedLanguageCode = AppLanguageCodes.Auto;
	private string effectiveLanguageCode = AppLanguageCodes.English;
	private CultureInfo currentUiCulture = CultureInfo.GetCultureInfo("en-US");
	private XmlLanguage currentXmlLanguage = XmlLanguage.GetLanguage("en-US");
	private bool initialized;

	public event EventHandler<LanguageChangedEventArgs>? LanguageChanged;

	public string RequestedLanguageCode => requestedLanguageCode;
	public string EffectiveLanguageCode => effectiveLanguageCode;
	public CultureInfo CurrentUiCulture => currentUiCulture;
	public XmlLanguage CurrentXmlLanguage => currentXmlLanguage;

	public string ExternalLanguagesFolder =>
		appFolderConfig != null
			? Path.Combine(appFolderConfig.DataFolder, "Languages")
			: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RainbowWolfer", "YiffBrowser", "Data", "Languages");

	public IReadOnlyList<LanguageOptionItem> AvailableLanguages => availableLanguages;

	string IAppInitialize.Description => "Initializing localization";
	int IPriority.Priority => IntPriority.Higher;

	/// <summary>Standalone constructor for design time and unit tests.</summary>
	public LocalizationService() : this(null, null, null, null, registerAsGlobal: false) { }

	/// <summary>DI constructor invoked by Autofac at application startup.</summary>
	public LocalizationService(
		IEventAggregator eventAggregator,
		IAppSettingsService appSettingsService,
		AppFolderConfig appFolderConfig,
		IAppLog appLog
	) : this(eventAggregator, appSettingsService, appFolderConfig, appLog, registerAsGlobal: true) { }

	internal LocalizationService(
		IEventAggregator? eventAggregator,
		IAppSettingsService? appSettingsService,
		AppFolderConfig? appFolderConfig,
		IAppLog? appLog,
		bool registerAsGlobal
	) {
		this.eventAggregator = eventAggregator;
		this.appSettingsService = appSettingsService;
		this.appFolderConfig = appFolderConfig;
		this.appLog = appLog;

		ClippingBorderSync.EnsureRegistered();
		ReloadLanguagePacks();
		string initialCode = appSettingsService?.Model.Language
			?? (registerAsGlobal ? AppLanguageCodes.Auto : AppLanguageCodes.English);
		ApplyLanguageCore(initialCode, persist: false, notify: false);

		if (registerAsGlobal) {
			lock (InstanceLock) {
				instance = this;
			}
		}
	}

	void IAppInitialize.AppInitialize(IStatusReport statusReport) {
		if (initialized) {
			return;
		}
		initialized = true;

		ApplyLanguageCore(appSettingsService?.Model.Language ?? AppLanguageCodes.Auto, persist: false, notify: true);
		eventAggregator?.GetEvent<AppSettingsChangedEvent>().Subscribe(args => {
			if (!string.Equals(args.Model.Language, requestedLanguageCode, StringComparison.OrdinalIgnoreCase)) {
				ApplyLanguage(args.Model.Language, persist: false);
			}
		});
	}

	public void ReloadLanguagePacks() {
		Dictionary<string, ParsedLocalePack> loadedBuiltIns = new(StringComparer.OrdinalIgnoreCase);

		foreach (string resourceName in LocaleResourceCatalog.EnumerateBuiltInLocales()) {
			try {
				string json = LocaleResourceCatalog.ReadBuiltInLocaleJson(resourceName);
				string fallbackCode = LocaleResourceCatalog.GetCodeFromResourceName(resourceName);
				ParsedLocalePack pack = LocaleJsonParser.Parse(json, fallbackCode);
				loadedBuiltIns[pack.Metadata.Code] = pack;
			} catch (Exception ex) {
				appLog?.For<LocalizationService>().Warn(ex, "Failed to load built-in locale resource {ResourceName}", resourceName);
			}
		}

		Dictionary<string, ParsedLocalePack> merged = new(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, ParsedLocalePack> pair in loadedBuiltIns) {
			merged[pair.Key] = new ParsedLocalePack(
				pair.Value.Metadata,
				new Dictionary<string, string>(pair.Value.Entries, StringComparer.Ordinal));
		}

		// Scan optional external packs/overrides under Data/Languages/*.json.
		string externalDir = ExternalLanguagesFolder;
		if (Directory.Exists(externalDir)) {
			foreach (string filePath in Directory.EnumerateFiles(externalDir, "*.json", SearchOption.TopDirectoryOnly)) {
				try {
					string json = File.ReadAllText(filePath);
					string fallbackCode = Path.GetFileNameWithoutExtension(filePath);
					ParsedLocalePack externalPack = LocaleJsonParser.Parse(json, fallbackCode);
					string code = externalPack.Metadata.Code;
					if (merged.TryGetValue(code, out ParsedLocalePack? existing)) {
						// Partial override patch on top of built-in pack.
						foreach (KeyValuePair<string, string> entry in externalPack.Entries) {
							existing.Entries[entry.Key] = entry.Value;
						}
					} else {
						merged[code] = externalPack;
					}
				} catch (Exception ex) {
					appLog?.For<LocalizationService>().Warn(ex, "Skipping invalid external locale file {FilePath}", filePath);
				}
			}
		}

		List<LanguageOptionItem> rebuilt;
		lock (packLock) {
			builtInPacks = loadedBuiltIns;
			effectivePacks = merged;
			englishEntries = merged.TryGetValue(AppLanguageCodes.English, out ParsedLocalePack? enPack)
				? enPack.Entries
				: new Dictionary<string, string>(StringComparer.Ordinal);
			rebuilt = BuildAvailableLanguagesLocked();
		}

		SyncAvailableLanguagesCollection(rebuilt);

		computedFurryCache.Clear();
		computedPseudoCache.Clear();
	}

	private void SyncAvailableLanguagesCollection(List<LanguageOptionItem> rebuilt) {
		void Apply() {
			bool sameStructure = availableLanguages.Count == rebuilt.Count;
			if (sameStructure) {
				for (int i = 0; i < rebuilt.Count; i++) {
					if (!string.Equals(availableLanguages[i].Code, rebuilt[i].Code, StringComparison.OrdinalIgnoreCase)) {
						sameStructure = false;
						break;
					}
				}
			}

			if (sameStructure) {
				for (int i = 0; i < rebuilt.Count; i++) {
					availableLanguages[i].DisplayName = rebuilt[i].DisplayName;
				}
				return;
			}

			availableLanguages.Clear();
			foreach (LanguageOptionItem item in rebuilt) {
				availableLanguages.Add(item);
			}
		}

		Application? app = Application.Current;
		if (app == null || !ReferenceEquals(this, instance) || app.Dispatcher.CheckAccess()) {
			Apply();
		} else {
			_ = app.Dispatcher.BeginInvoke(Apply);
		}
	}

	private List<LanguageOptionItem> BuildAvailableLanguagesLocked() {
		List<LanguageOptionItem> items = [];

		string autoCode = ResolveEffectiveCodeInternal(AppLanguageCodes.Auto, InitialSystemUiCulture);
		string autoNative = GetNativeNameLocked(autoCode);
		items.Add(new LanguageOptionItem(
			AppLanguageCodes.Auto,
			LanguageKind.Auto,
			FormatFollowSystemDisplay(autoNative)));

		// Core built-ins first.
		AddIfPresentLocked(items, AppLanguageCodes.English, LanguageKind.BuiltIn);
		AddIfPresentLocked(items, AppLanguageCodes.ChineseSimplified, LanguageKind.BuiltIn);

		// External community packs sorted by display name.
		List<LanguageOptionItem> externals = [];
		foreach (KeyValuePair<string, ParsedLocalePack> pair in effectivePacks) {
			string code = pair.Key;
			if (string.Equals(code, AppLanguageCodes.English, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(code, AppLanguageCodes.ChineseSimplified, StringComparison.OrdinalIgnoreCase)
				|| AppLanguageCodes.IsSpecialBuiltIn(code)) {
				continue;
			}
			LanguageKind kind = builtInPacks.ContainsKey(code) ? LanguageKind.BuiltIn : LanguageKind.External;
			externals.Add(new LanguageOptionItem(code, kind, pair.Value.Metadata.GetDropdownDisplay()));
		}
		externals.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
		items.AddRange(externals);

		// Easter egg & developer pseudo-locale always visible at the end.
		AddIfPresentLocked(items, AppLanguageCodes.Furry, LanguageKind.EasterEgg);
		items.Add(new LanguageOptionItem(
			AppLanguageCodes.Pseudo,
			LanguageKind.Developer,
			GetPseudoLocaleDisplayNameLocked()));

		return items;
	}

	private void AddIfPresentLocked(List<LanguageOptionItem> target, string code, LanguageKind kind) {
		if (effectivePacks.TryGetValue(code, out ParsedLocalePack? pack)) {
			target.Add(new LanguageOptionItem(pack.Metadata.Code, kind, pack.Metadata.GetDropdownDisplay()));
		}
	}

	private string GetNativeNameLocked(string code) {
		if (effectivePacks.TryGetValue(code, out ParsedLocalePack? pack)) {
			if (!string.IsNullOrWhiteSpace(pack.Metadata.NativeName)) {
				return pack.Metadata.NativeName;
			}
			if (!string.IsNullOrWhiteSpace(pack.Metadata.EnglishName)) {
				return pack.Metadata.EnglishName;
			}
		}
		return "English";
	}

	private string FormatFollowSystemDisplay(string resolvedNativeName) {
		string template = GetRawStringCore(LocKeys.Settings_General_Language_FollowSystem);
		if (string.IsNullOrEmpty(template)) {
			template = "Follow system ({0})";
		}
		try {
			return LocFormatter.FormatPositional(template, [resolvedNativeName], currentUiCulture);
		} catch {
			return $"Follow system ({resolvedNativeName})";
		}
	}

	private string GetPseudoLocaleDisplayNameLocked() {
		if (effectivePacks.TryGetValue(effectiveLanguageCode, out ParsedLocalePack? pack)
			&& pack.Entries.TryGetValue(LocKeys.Settings_General_Language_PseudoLocale, out string? localized)) {
			return localized;
		}
		if (englishEntries.TryGetValue(LocKeys.Settings_General_Language_PseudoLocale, out string? english)) {
			return english;
		}
		return "Pseudo-Locale [Developer / Stress Test]";
	}

	public string ResolveEffectiveCode(string? requestedCode, CultureInfo? systemCulture = null) {
		lock (packLock) {
			return ResolveEffectiveCodeInternal(requestedCode, systemCulture ?? InitialSystemUiCulture);
		}
	}

	private string ResolveEffectiveCodeInternal(string? requestedCode, CultureInfo systemCulture) {
		string normalized = string.IsNullOrWhiteSpace(requestedCode) ? AppLanguageCodes.Auto : requestedCode.Trim();

		if (string.Equals(normalized, AppLanguageCodes.Auto, StringComparison.OrdinalIgnoreCase)) {
			if (AppLanguageCodes.IsChinese(systemCulture.Name) || AppLanguageCodes.IsChinese(systemCulture.Parent.Name)) {
				return effectivePacks.ContainsKey(AppLanguageCodes.ChineseSimplified)
					? AppLanguageCodes.ChineseSimplified
					: AppLanguageCodes.English;
			}
			if (effectivePacks.TryGetValue(systemCulture.Name, out ParsedLocalePack? exact)) {
				return exact.Metadata.Code;
			}
			if (!string.IsNullOrWhiteSpace(systemCulture.TwoLetterISOLanguageName)
				&& effectivePacks.TryGetValue(systemCulture.TwoLetterISOLanguageName, out ParsedLocalePack? neutral)) {
				return neutral.Metadata.Code;
			}
			return AppLanguageCodes.English;
		}

		if (string.Equals(normalized, AppLanguageCodes.Pseudo, StringComparison.OrdinalIgnoreCase)) {
			return AppLanguageCodes.Pseudo;
		}
		if (string.Equals(normalized, AppLanguageCodes.Furry, StringComparison.OrdinalIgnoreCase)) {
			return AppLanguageCodes.Furry;
		}
		if (AppLanguageCodes.IsChinese(normalized) && effectivePacks.ContainsKey(AppLanguageCodes.ChineseSimplified)) {
			return AppLanguageCodes.ChineseSimplified;
		}
		if (effectivePacks.TryGetValue(normalized, out ParsedLocalePack? match)) {
			return match.Metadata.Code;
		}
		return AppLanguageCodes.English;
	}

	public void ApplyLanguage(string? requestedCode, bool persist) {
		bool isGlobal = ReferenceEquals(this, Instance);
		if (!isGlobal) {
			ApplyLanguageCore(requestedCode, persist, notify: true, isGlobal: false);
			return;
		}

		Action apply = () => ApplyLanguageCore(requestedCode, persist, notify: true, isGlobal: true);
		Application? app = Application.Current;
		if (app == null || app.Dispatcher.CheckAccess()) {
			apply();
		} else {
			_ = app.Dispatcher.BeginInvoke(apply);
		}
	}

	private void ApplyLanguageCore(string? requestedCode, bool persist, bool notify, bool isGlobal = true) {
		string normalizedRequested = string.IsNullOrWhiteSpace(requestedCode) ? AppLanguageCodes.Auto : requestedCode.Trim();
		string resolved = ResolveEffectiveCode(normalizedRequested, InitialSystemUiCulture);

		bool changed = !string.Equals(requestedLanguageCode, normalizedRequested, StringComparison.OrdinalIgnoreCase)
			|| !string.Equals(effectiveLanguageCode, resolved, StringComparison.OrdinalIgnoreCase);

		requestedLanguageCode = normalizedRequested;
		effectiveLanguageCode = resolved;

		bool isChinese = AppLanguageCodes.IsChinese(resolved);
		CultureInfo uiCulture = ResolveCultureInfo(resolved, isChinese);
		currentUiCulture = uiCulture;
		currentXmlLanguage = XmlLanguage.GetLanguage(isChinese ? "zh-CN" : "en-US");

		computedFurryCache.Clear();
		computedPseudoCache.Clear();

		RefreshDynamicOptionLabels();

		if (isGlobal) {
			// Only update DefaultThreadCurrentUICulture so numeric/protocol formatting stays safe.
			CultureInfo.DefaultThreadCurrentUICulture = uiCulture;
			SyncHandyControlAndWindows(isChinese);
		}

		if (persist && appSettingsService != null) {
			appSettingsService.Model.Language = normalizedRequested;
			appSettingsService.SaveSettings();
		}

		if (notify && (changed || persist || !initialized)) {
			if (isGlobal) {
				TranslationSource.Instance.NotifyLanguageChanged();
			}
			LanguageChanged?.Invoke(this, new LanguageChangedEventArgs(normalizedRequested, resolved, uiCulture));
		}
	}

	private void RefreshDynamicOptionLabels() {
		List<(LanguageOptionItem Item, string NewDisplay)> updates = [];
		lock (packLock) {
			string autoCode = ResolveEffectiveCodeInternal(AppLanguageCodes.Auto, InitialSystemUiCulture);
			string autoNative = GetNativeNameLocked(autoCode);
			foreach (LanguageOptionItem item in availableLanguages) {
				if (item.Kind == LanguageKind.Auto) {
					updates.Add((item, FormatFollowSystemDisplay(autoNative)));
				} else if (item.Kind == LanguageKind.Developer) {
					string label = effectiveLanguageCode == AppLanguageCodes.Pseudo
						? PseudoLocalizer.Transform(GetEnglishStringLocked(LocKeys.Settings_General_Language_PseudoLocale))
						: effectiveLanguageCode == AppLanguageCodes.Furry
							? GetFurryStringLocked(LocKeys.Settings_General_Language_PseudoLocale)
							: GetPseudoLocaleDisplayNameLocked();
					updates.Add((item, label));
				}
			}
		}

		foreach ((LanguageOptionItem item, string newDisplay) in updates) {
			item.DisplayName = newDisplay;
		}
	}

	private string GetEnglishStringLocked(string key) =>
		englishEntries.TryGetValue(key, out string? value) ? value : key;

	private string GetFurryStringLocked(string key) {
		if (effectivePacks.TryGetValue(AppLanguageCodes.Furry, out ParsedLocalePack? furryPack)
			&& furryPack.Entries.TryGetValue(key, out string? curated)) {
			return curated;
		}
		string english = GetEnglishStringLocked(key);
		return string.Equals(english, key, StringComparison.Ordinal)
			? key
			: FurryTextTransformer.Transform(key, english);
	}

	private void SyncHandyControlAndWindows(bool isChinese) {
		try {
			ConfigHelper.Instance.SetLang(isChinese ? "zh-cn" : "en");
		} catch {
			// Safe to ignore when running headless unit tests without HandyControl initialized.
		}

		Application? app = Application.Current;
		if (app == null) {
			return;
		}
		if (!app.Dispatcher.CheckAccess()) {
			return;
		}
		foreach (Window window in app.Windows) {
			window.Language = currentXmlLanguage;
		}
	}

	private static CultureInfo ResolveCultureInfo(string effectiveCode, bool isChinese) {
		if (isChinese) {
			return CultureInfo.GetCultureInfo("zh-CN");
		}
		if (string.Equals(effectiveCode, AppLanguageCodes.English, StringComparison.OrdinalIgnoreCase)
			|| AppLanguageCodes.IsSpecialBuiltIn(effectiveCode)) {
			return CultureInfo.GetCultureInfo("en-US");
		}
		try {
			return CultureInfo.GetCultureInfo(effectiveCode);
		} catch (CultureNotFoundException) {
			return CultureInfo.GetCultureInfo("en-US");
		}
	}

	public string GetString(string key) {
		if (string.IsNullOrEmpty(key)) {
			return string.Empty;
		}

		string value = GetRawStringCore(key);
		return value;
	}

	public string GetEnglishString(string key) {
		if (string.IsNullOrEmpty(key)) {
			return string.Empty;
		}
		lock (packLock) {
			return englishEntries.TryGetValue(key, out string? value) ? value : key;
		}
	}

	private string GetRawStringCore(string key) {
		string code = effectiveLanguageCode;
		if (string.Equals(code, AppLanguageCodes.Pseudo, StringComparison.OrdinalIgnoreCase)) {
			return computedPseudoCache.GetOrAdd(key, k => {
				string english = GetEnglishString(k);
				return PseudoLocalizer.Transform(english);
			});
		}

		if (string.Equals(code, AppLanguageCodes.Furry, StringComparison.OrdinalIgnoreCase)) {
			return GetFurryString(key);
		}

		lock (packLock) {
			if (effectivePacks.TryGetValue(code, out ParsedLocalePack? pack)
				&& pack.Entries.TryGetValue(key, out string? localized)) {
				return localized;
			}
			if (englishEntries.TryGetValue(key, out string? english)) {
				return english;
			}
		}

		return key;
	}

	private string GetFurryString(string key) {
		lock (packLock) {
			if (effectivePacks.TryGetValue(AppLanguageCodes.Furry, out ParsedLocalePack? furryPack)
				&& furryPack.Entries.TryGetValue(key, out string? curated)) {
				return curated;
			}
		}

		return computedFurryCache.GetOrAdd(key, k => {
			string english = GetEnglishString(k);
			return string.Equals(english, k, StringComparison.Ordinal)
				? k
				: FurryTextTransformer.Transform(k, english);
		});
	}

	public string Format(string key, params object?[] args) {
		string template = GetString(key);
		try {
			return LocFormatter.FormatPositional(template, args, currentUiCulture);
		} catch (Exception ex) {
			appLog?.For<LocalizationService>().Warn(ex, "Failed to format localization key '{Key}' for language '{Lang}'", key, effectiveLanguageCode);
			string fallback = GetEnglishString(key);
			try {
				return LocFormatter.FormatPositional(fallback, args, CultureInfo.GetCultureInfo("en-US"));
			} catch {
				return fallback;
			}
		}
	}

	public string FormatNamed(string key, params (string Name, object? Value)[] args) {
		string template = GetString(key);
		try {
			return LocFormatter.FormatNamed(template, args, currentUiCulture);
		} catch (Exception ex) {
			appLog?.For<LocalizationService>().Warn(ex, "Failed to format named localization key '{Key}' for language '{Lang}'", key, effectiveLanguageCode);
			string fallback = GetEnglishString(key);
			try {
				return LocFormatter.FormatNamed(fallback, args, CultureInfo.GetCultureInfo("en-US"));
			} catch {
				return fallback;
			}
		}
	}

	public string GetEnumDisplay(Enum value) => GetEnumDisplay(value.GetType(), value);

	public string GetEnumDisplay(Type enumType, object value) {
		string? memberName = Enum.GetName(enumType, value);
		if (string.IsNullOrEmpty(memberName)) {
			return value.ToString() ?? string.Empty;
		}

		string key = $"Enum.{enumType.Name}.{memberName}";
		bool existsInBase;
		lock (packLock) {
			existsInBase = englishEntries.ContainsKey(key)
				|| (effectivePacks.TryGetValue(effectiveLanguageCode, out ParsedLocalePack? pack) && pack.Entries.ContainsKey(key));
		}

		if (existsInBase) {
			return GetString(key);
		}

		FieldInfo? field = enumType.GetField(memberName);
		DescriptionAttribute? desc = field?.GetCustomAttribute<DescriptionAttribute>();
		string fallback = desc?.Description ?? memberName;

		if (string.Equals(effectiveLanguageCode, AppLanguageCodes.Pseudo, StringComparison.OrdinalIgnoreCase)) {
			return PseudoLocalizer.Transform(fallback);
		}
		if (string.Equals(effectiveLanguageCode, AppLanguageCodes.Furry, StringComparison.OrdinalIgnoreCase)) {
			return FurryTextTransformer.Transform(key, fallback);
		}
		return fallback;
	}
}
