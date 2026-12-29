using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;
using File = System.IO.File;

namespace YiffBrowser.E621.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LocalizationStatefulTestCollection {
	public const string Name = "LocalizationStateful";
}

[Collection(LocalizationStatefulTestCollection.Name)]
public sealed class LocalizationIntegrityTests {
	private static ParsedLocalePack LoadBuiltInPack(string code) {
		foreach (string resourceName in LocaleResourceCatalog.EnumerateBuiltInLocales()) {
			if (string.Equals(LocaleResourceCatalog.GetCodeFromResourceName(resourceName), code, StringComparison.OrdinalIgnoreCase)) {
				string json = LocaleResourceCatalog.ReadBuiltInLocaleJson(resourceName);
				return LocaleJsonParser.Parse(json, fallbackCode: code, strict: true);
			}
		}
		throw new FileNotFoundException($"Built-in locale '{code}' not found.");
	}

	[Fact]
	public void BuiltInLocalePacks_ParseStrictly_WithValidMetaAndUniqueNonEmptyKeys() {
		IReadOnlyList<string> resources = LocaleResourceCatalog.EnumerateBuiltInLocales();
		Assert.Contains(resources, r => r.EndsWith(".en.json", StringComparison.OrdinalIgnoreCase));
		Assert.Contains(resources, r => r.EndsWith(".zh-Hans.json", StringComparison.OrdinalIgnoreCase));
		Assert.Contains(resources, r => r.EndsWith(".furry.json", StringComparison.OrdinalIgnoreCase));

		foreach (string resourceName in resources) {
			string json = LocaleResourceCatalog.ReadBuiltInLocaleJson(resourceName);
			ParsedLocalePack pack = LocaleJsonParser.Parse(json, strict: true);
			Assert.False(string.IsNullOrWhiteSpace(pack.Metadata.Code));
			Assert.False(string.IsNullOrWhiteSpace(pack.Metadata.NativeName));
			Assert.NotEmpty(pack.Entries);
		}
	}

	[Fact]
	public void ZhHansAndLocKeys_AlignStrictlyWithEnglish_AndFurryHasNoGhostKeys() {
		ParsedLocalePack en = LoadBuiltInPack(AppLanguageCodes.English);
		ParsedLocalePack zh = LoadBuiltInPack(AppLanguageCodes.ChineseSimplified);
		ParsedLocalePack furry = LoadBuiltInPack(AppLanguageCodes.Furry);

		List<string> missingInZh = [.. en.Entries.Keys.Except(zh.Entries.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal)];
		List<string> extraInZh = [.. zh.Entries.Keys.Except(en.Entries.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal)];
		Assert.True(missingInZh.Count == 0, $"Missing keys in zh-Hans.json:\n{string.Join("\n", missingInZh)}");
		Assert.True(extraInZh.Count == 0, $"Extra ghost keys in zh-Hans.json:\n{string.Join("\n", extraInZh)}");

		List<string> extraInFurry = [.. furry.Entries.Keys.Except(en.Entries.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal)];
		Assert.True(extraInFurry.Count == 0, $"Extra ghost keys in furry.json:\n{string.Join("\n", extraInFurry)}");

		HashSet<string> generatedKeys = new(LocKeys.All, StringComparer.Ordinal);
		Assert.Equal(en.Entries.Count, generatedKeys.Count);
		Assert.All(en.Entries.Keys, key => Assert.Contains(key, generatedKeys));
	}

	[Fact]
	public void BuiltInLocalePacks_PreservePlaceholdersAndMacrosFromEnglish() {
		ParsedLocalePack en = LoadBuiltInPack(AppLanguageCodes.English);

		foreach (string code in new[] { AppLanguageCodes.ChineseSimplified, AppLanguageCodes.Furry }) {
			ParsedLocalePack pack = LoadBuiltInPack(code);
			List<string> errors = [];
			foreach ((string key, string value) in pack.Entries) {
				if (!en.Entries.TryGetValue(key, out string? enValue)) {
					continue;
				}
				HashSet<string> enPlaceholders = LocFormatter.ExtractPlaceholders(enValue);
				HashSet<string> locPlaceholders = LocFormatter.ExtractPlaceholders(value);
				if (!enPlaceholders.SetEquals(locPlaceholders)) {
					errors.Add($"[{code}] {key}: placeholders expected [{string.Join(", ", enPlaceholders)}] got [{string.Join(", ", locPlaceholders)}]");
				}

				HashSet<string> enMacros = LocFormatter.ExtractMacros(enValue);
				HashSet<string> locMacros = LocFormatter.ExtractMacros(value);
				if (!enMacros.SetEquals(locMacros)) {
					errors.Add($"[{code}] {key}: macros expected [{string.Join(", ", enMacros)}] got [{string.Join(", ", locMacros)}]");
				}
			}
			Assert.True(errors.Count == 0, string.Join("\n", errors));
		}
	}

	[Fact]
	public void AllBaseFrameworkEnums_AndShortcutScopes_HaveEnAndZhEntries() {
		ParsedLocalePack en = LoadBuiltInPack(AppLanguageCodes.English);
		ParsedLocalePack zh = LoadBuiltInPack(AppLanguageCodes.ChineseSimplified);

		Type[] allUiEnums = [
			typeof(AppThemeMode),
			typeof(BlacklistDisplayMode),
			typeof(DetailPrefetchMode),
			typeof(DownloadItemState),
			typeof(FileCollisionBehaviorType),
			typeof(GifAutoPlayType),
			typeof(HolidayOverrideMode),
			typeof(ImageFitMode),
			typeof(MediaCursorAutoHideMode),
			typeof(PostCardTypeBadgeMode),
			typeof(PreviewQuality),
			typeof(ProxyMode),
			typeof(ScrubberBarHeight),
			typeof(TimeProgressFormat),
			typeof(VerticalPlacement),
			typeof(VisualWrapping),
			typeof(DownloadMode),
			typeof(E621FileType),
			typeof(ModuleType),
			typeof(PageDownloadFilter),
			typeof(PageMediaFilter),
			typeof(PageQuickSort),
			typeof(PostTabKind),
			typeof(RelationGraphOrientation),
			typeof(RelationNodeRole),
			typeof(SearchRating),
			typeof(MetaCompare),
			typeof(SortBy),
			typeof(SoundWarningType),
			typeof(E621Rating),
			typeof(E621TagCategory),
			typeof(TrafficCategory),
			typeof(TrafficTimeRange),
			typeof(HolidayKind),
			typeof(YiffBrowser.E621.Views.StatisticsTab),
		];

		foreach (Type enumType in allUiEnums) {
			foreach (string member in Enum.GetNames(enumType)) {
				string key = $"Enum.{enumType.Name}.{member}";
				Assert.True(en.Entries.ContainsKey(key), $"Missing '{key}' in en.json");
				Assert.True(zh.Entries.ContainsKey(key), $"Missing '{key}' in zh-Hans.json");
			}
		}

		foreach (ShortcutScope scope in Enum.GetValues<ShortcutScope>()) {
			string key = $"Shortcut.Scope.{scope}";
			Assert.True(en.Entries.ContainsKey(key), $"Missing '{key}' in en.json");
			Assert.True(zh.Entries.ContainsKey(key), $"Missing '{key}' in zh-Hans.json");
		}
		Assert.True(en.Entries.ContainsKey(LocKeys.Shortcut_Scope_All));
		Assert.True(zh.Entries.ContainsKey(LocKeys.Shortcut_Scope_All));
	}

	[Fact]
	public void AllShortcutActions_HaveEnAndZhEntries_MatchingRegistryBaseline() {
		ParsedLocalePack en = LoadBuiltInPack(AppLanguageCodes.English);
		ParsedLocalePack zh = LoadBuiltInPack(AppLanguageCodes.ChineseSimplified);
		List<string> errors = [];

		foreach (ShortcutActionDefinition def in ShortcutRegistry.All) {
			if (!en.Entries.TryGetValue(def.TitleKey, out string? enTitle)) {
				errors.Add($"Missing en.json '{def.TitleKey}'");
			} else if (!string.Equals(enTitle, def.Title, StringComparison.Ordinal)) {
				errors.Add($"Mismatch en.json '{def.TitleKey}': expected '{def.Title}' got '{enTitle}'");
			}

			if (!en.Entries.TryGetValue(def.DescriptionKey, out string? enDesc)) {
				errors.Add($"Missing en.json '{def.DescriptionKey}'");
			} else if (!string.Equals(enDesc, def.Description, StringComparison.Ordinal)) {
				errors.Add($"Mismatch en.json '{def.DescriptionKey}': expected '{def.Description}' got '{enDesc}'");
			}

			if (!zh.Entries.ContainsKey(def.TitleKey)) {
				errors.Add($"Missing zh-Hans.json '{def.TitleKey}'");
			}
			if (!zh.Entries.ContainsKey(def.DescriptionKey)) {
				errors.Add($"Missing zh-Hans.json '{def.DescriptionKey}'");
			}
		}

		Assert.True(errors.Count == 0, string.Join("\n", errors));
	}

	[Fact]
	public void ShortcutLocalization_AndNameTemplateValidation_RespondToLanguageSwitch() {
		WpfTestApplicationHost.Run(() => {
			LocalizationService loc = LocalizationService.Instance;
			string original = loc.RequestedLanguageCode;
			try {
				ShortcutActionDefinition bossKey = ShortcutRegistry.Find(ShortcutActions.GlobalBossKey)!;
				ShortcutEditorItemViewModel item = new(bossKey, bossKey.CreateDefaultPair(), (_, _, _) => { }, _ => { }, _ => { });

				loc.ApplyLanguage(AppLanguageCodes.English, persist: false);
				Assert.Equal("Quick Blur / Boss Key", item.Title);
				Assert.False(NameTemplateHandler.ValidateTemplate("   ", out string enEmptyErr));
				Assert.Equal("File name template cannot be empty.", enEmptyErr);
				Assert.False(NameTemplateHandler.ValidateTemplate("<id>_<foo>", out string enFlagErr));
				Assert.Contains("<foo>", enFlagErr);

				loc.ApplyLanguage(AppLanguageCodes.ChineseSimplified, persist: false);
				item.RefreshLocalization();
				Assert.Contains("老板键", item.Title);
				Assert.Contains("Boss", item.Definition.Title, StringComparison.OrdinalIgnoreCase);
				Assert.False(NameTemplateHandler.ValidateTemplate("   ", out string zhEmptyErr));
				Assert.Equal("文件名模板不能为空。", zhEmptyErr);
				Assert.False(NameTemplateHandler.ValidateTemplate("<id>_<foo>", out string zhFlagErr));
				Assert.Contains("<foo>", zhFlagErr);
				Assert.Contains("不支持", zhFlagErr);

				loc.ApplyLanguage(AppLanguageCodes.Furry, persist: false);
				item.RefreshLocalization();
				Assert.Contains("Hides Under Tail", item.Title);
			} finally {
				loc.ApplyLanguage(original, persist: false);
			}
		});
	}

	[Fact]
	public void EnumTextExtension_PathForm_HotSwitchesInsideDataTemplate() {
		WpfTestApplicationHost.Run(() => {
			LocalizationService loc = LocalizationService.Instance;
			string original = loc.RequestedLanguageCode;
			try {
				loc.ApplyLanguage(AppLanguageCodes.English, persist: false);

				const string xaml = """
					<ContentControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					                xmlns:loc="clr-namespace:YiffBrowser.BaseFramework.Localization;assembly=YiffBrowser.BaseFramework">
						<ContentControl.ContentTemplate>
							<DataTemplate>
								<TextBlock x:Name="StateText" Text="{loc:EnumText Path=State}"/>
							</DataTemplate>
						</ContentControl.ContentTemplate>
					</ContentControl>
					""";

				ContentControl host = (ContentControl)XamlReader.Parse(xaml);
				host.Content = new DummyStateModel();
				host.Measure(new Size(200, 50));
				host.Arrange(new Rect(0, 0, 200, 50));
				host.UpdateLayout();

				TextBlock? stateText = FindDescendant<TextBlock>(host);
				Assert.NotNull(stateText);
				Assert.Equal("Downloading", stateText!.Text);

				loc.ApplyLanguage(AppLanguageCodes.ChineseSimplified, persist: false);
				host.UpdateLayout();
				Assert.Equal("下载中", stateText.Text);

				loc.ApplyLanguage(AppLanguageCodes.Pseudo, persist: false);
				host.UpdateLayout();
				Assert.StartsWith("[!! ", stateText.Text);
			} finally {
				loc.ApplyLanguage(original, persist: false);
			}
		});
	}

	private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject {
		int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < count; i++) {
			DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
			if (child is T match) {
				return match;
			}
			T? nested = FindDescendant<T>(child);
			if (nested != null) {
				return nested;
			}
		}
		return null;
	}

	public sealed class DummyStateModel {
		public DownloadItemState State { get; set; } = DownloadItemState.Downloading;
	}

	[Fact]
	public void LocFormatter_HandlesPositionalNamedPluralEscapesAndMissingArgs() {
		Assert.Equal("Hello, E621!", LocFormatter.FormatPositional("Hello, {0}!", ["E621"]));
		Assert.Equal("Preview: 12345.png", LocFormatter.FormatNamed("Preview: {name}", [("name", "12345.png")]));
		Assert.Equal("{literal} 5", LocFormatter.FormatPositional("{{literal}} {0}", [5]));

		const string plural = "{count, plural, one {# shortcut action has conflicts.} other {# shortcut actions have conflicts.}}";
		Assert.Equal("1 shortcut action has conflicts.", LocFormatter.FormatNamed(plural, [("count", 1)], CultureInfo.GetCultureInfo("en-US")));
		Assert.Equal("3 shortcut actions have conflicts.", LocFormatter.FormatNamed(plural, [("count", 3)], CultureInfo.GetCultureInfo("en-US")));

		const string zhTemplate = "{count} 个快捷键动作冲突。";
		Assert.Equal("3 个快捷键动作冲突。", LocFormatter.FormatNamed(zhTemplate, [("count", 3)], CultureInfo.GetCultureInfo("zh-CN")));

		Assert.Throws<FormatException>(() => LocFormatter.FormatNamed("Missing {foo}", [("bar", 1)]));
	}

	[Fact]
	public void FurryAndPseudoTransformers_AreDeterministicAndPreserveTokensOnAllEnglishEntries() {
		ParsedLocalePack en = LoadBuiltInPack(AppLanguageCodes.English);

		foreach ((string key, string value) in en.Entries) {
			HashSet<string> enPlaceholders = LocFormatter.ExtractPlaceholders(value);
			HashSet<string> enMacros = LocFormatter.ExtractMacros(value);

			string furry1 = FurryTextTransformer.Transform(key, value);
			string furry2 = FurryTextTransformer.Transform(key, value);
			Assert.False(string.IsNullOrWhiteSpace(furry1));
			Assert.Equal(furry1, furry2);
			Assert.True(enPlaceholders.SetEquals(LocFormatter.ExtractPlaceholders(furry1)), $"Furry broke placeholders on '{key}': {furry1}");
			Assert.True(enMacros.SetEquals(LocFormatter.ExtractMacros(furry1)), $"Furry broke macros on '{key}': {furry1}");

			string pseudo1 = PseudoLocalizer.Transform(value);
			string pseudo2 = PseudoLocalizer.Transform(value);
			Assert.False(string.IsNullOrWhiteSpace(pseudo1));
			Assert.Equal(pseudo1, pseudo2);
			Assert.True(enPlaceholders.SetEquals(LocFormatter.ExtractPlaceholders(pseudo1)), $"Pseudo broke placeholders on '{key}': {pseudo1}");
			Assert.True(enMacros.SetEquals(LocFormatter.ExtractMacros(pseudo1)), $"Pseudo broke macros on '{key}': {pseudo1}");
			if (!string.Equals(pseudo1, value, StringComparison.Ordinal) && !value.Contains('|')) {
				Assert.StartsWith("[!! ", pseudo1);
				Assert.EndsWith(" !!]", pseudo1);
			}
		}

		string langTitlePseudo = PseudoLocalizer.Transform(en.Entries[LocKeys.Settings_General_Language_Title]);
		Assert.StartsWith("[!! ", langTitlePseudo);
		Assert.EndsWith(" !!]", langTitlePseudo);
	}

	[Fact]
	public void LocalizationService_ResolvesAuto_LoadsExternalOverridesAndCustomPacks_SafelySkipsBrokenJson() {
		string tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_LocTests_{Guid.NewGuid():N}");
		string appDir = Path.Combine(tempRoot, "App");
		string localDir = Path.Combine(tempRoot, "LocalAppData");
		Directory.CreateDirectory(appDir);
		Directory.CreateDirectory(localDir);

		try {
			AppFolderConfig folderConfig = new(new AppManagerEx(), appDir, localDir, setGlobalInstance: false);
			folderConfig.Initialize();

			string langDir = Path.Combine(folderConfig.DataFolder, "Languages");
			Directory.CreateDirectory(langDir);

			// Override patch for zh-Hans.
			File.WriteAllText(Path.Combine(langDir, "zh-Hans.json"), """
				{
					"$meta": { "code": "zh-Hans" },
					"Common": { "Confirm": "确认啦！" }
				}
				""");

			// Brand new external pack (partial, should fall back to English for missing keys).
			File.WriteAllText(Path.Combine(langDir, "ja.json"), """
				{
					"$meta": { "code": "ja", "nativeName": "日本語", "englishName": "Japanese" },
					"Common": { "Confirm": "確認" }
				}
				""");

			// Broken JSON should be skipped without throwing.
			File.WriteAllText(Path.Combine(langDir, "broken.json"), "{ invalid json");

			LocalizationService service = new(null, null, folderConfig, null, registerAsGlobal: false);

			Assert.Equal(AppLanguageCodes.ChineseSimplified, service.ResolveEffectiveCode("auto", CultureInfo.GetCultureInfo("zh-CN")));
			Assert.Equal(AppLanguageCodes.ChineseSimplified, service.ResolveEffectiveCode("auto", CultureInfo.GetCultureInfo("zh-TW")));
			Assert.Equal(AppLanguageCodes.ChineseSimplified, service.ResolveEffectiveCode("auto", CultureInfo.GetCultureInfo("zh-HK")));
			Assert.Equal(AppLanguageCodes.English, service.ResolveEffectiveCode("auto", CultureInfo.GetCultureInfo("de-DE")));
			Assert.Equal("ja", service.ResolveEffectiveCode("auto", CultureInfo.GetCultureInfo("ja-JP")));

			Assert.Contains(service.AvailableLanguages, l => l.Code == "ja" && l.Kind == LanguageKind.External);
			Assert.Contains(service.AvailableLanguages, l => l.Code == AppLanguageCodes.Furry && l.Kind == LanguageKind.EasterEgg);
			Assert.Contains(service.AvailableLanguages, l => l.Code == AppLanguageCodes.Pseudo && l.Kind == LanguageKind.Developer);

			service.ApplyLanguage(AppLanguageCodes.ChineseSimplified, persist: false);
			Assert.Equal("确认啦！", service.GetString(LocKeys.Common_Confirm));
			Assert.Equal("取消", service.GetString(LocKeys.Common_Cancel));

			service.ApplyLanguage("ja", persist: false);
			Assert.Equal("確認", service.GetString(LocKeys.Common_Confirm));
			Assert.Equal("Cancel", service.GetString(LocKeys.Common_Cancel));
		} finally {
			try {
				if (Directory.Exists(tempRoot)) {
					Directory.Delete(tempRoot, recursive: true);
				}
			} catch (IOException) {
			}
		}
	}

	[Fact]
	public void SettingsPackageService_PreservesLanguageOnExportAndImport() {
		AppSettingsServiceStub settingsService = new();
		settingsService.Model.Language = AppLanguageCodes.ChineseSimplified;

		SettingsPackageService pkgService = new(
			settingsService,
			new AppProfileServiceStub(),
			new VideoControlsServiceStub(),
			new ShortcutService(settingsService));

		SettingsPackageModel exported = pkgService.CreatePackage(SettingsPackageSections.GeneralSettings);
		string json = pkgService.SerializePackage(exported);
		SettingsPackageModel loaded = pkgService.DeserializePackage(json);

		settingsService.Model.Language = AppLanguageCodes.English;
		_ = pkgService.ImportPackage(loaded, SettingsPackageSections.GeneralSettings, ListImportMode.MergeDeduplicate);

		Assert.Equal(AppLanguageCodes.ChineseSimplified, settingsService.Model.Language);
	}

	[Fact]
	public void Phase3HotSwitching_PreservesSearchComboSelections_AndRefreshesShellHelpers() {
		WpfTestApplicationHost.Run(() => {
			LocalizationService loc = LocalizationService.Instance;
			string original = loc.RequestedLanguageCode;
			try {
				loc.ApplyLanguage(AppLanguageCodes.English, persist: false);

				const string xaml = """
					<StackPanel xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					            xmlns:enums="clr-namespace:YiffBrowser.E621.Enums;assembly=YiffBrowser.E621"
					            xmlns:loc="clr-namespace:YiffBrowser.BaseFramework.Localization;assembly=YiffBrowser.BaseFramework"
					            xmlns:str="clr-namespace:YiffBrowser.Strings;assembly=YiffBrowser.Strings">
						<ComboBox x:Name="SortCombo"
						          DisplayMemberPath="Display"
						          SelectedValuePath="Value"
						          ItemsSource="{loc:EnumItems EnumType={x:Type enums:SortBy}}"
						          SelectedValue="{Binding Sort, Mode=TwoWay}"/>
						<ComboBox x:Name="RatingCombo"
						          DisplayMemberPath="Display"
						          SelectedValuePath="Value"
						          ItemsSource="{loc:EnumItems EnumType={x:Type enums:SearchRating}}"
						          SelectedValue="{Binding Rating, Mode=TwoWay}"/>
						<ComboBox x:Name="FileTypeCombo"
						          DisplayMemberPath="Display"
						          SelectedValuePath="Value"
						          ItemsSource="{loc:EnumItems EnumType={x:Type enums:E621FileType}, AllowNull=True, NullKey={x:Static str:LocKeys.Common_All}}"
						          SelectedValue="{Binding FileType, Mode=TwoWay}"/>
					</StackPanel>
					""";

				Phase3DummySearchModel model = new();
				StackPanel panel = (StackPanel)XamlReader.Parse(xaml);
				panel.DataContext = model;
				panel.Measure(new Size(400, 200));
				panel.Arrange(new Rect(0, 0, 400, 200));
				panel.UpdateLayout();

				ComboBox sortCombo = (ComboBox)panel.FindName("SortCombo");
				ComboBox ratingCombo = (ComboBox)panel.FindName("RatingCombo");
				ComboBox fileTypeCombo = (ComboBox)panel.FindName("FileTypeCombo");

				Assert.Equal(SortBy.Score, sortCombo.SelectedValue);
				Assert.Equal(SearchRating.Safe, ratingCombo.SelectedValue);
				Assert.Null(fileTypeCombo.SelectedValue);
				Assert.Equal("All", ((LocalizedEnumItem)fileTypeCombo.SelectedItem).Display);

				TabGroupItem group = new("g1", string.Empty, "blue");
				EmptyStateTip tip = SearchTipsHelper.GetRandom();
				string enTabTitle = PostTabTitleHelper.ForPool(42, null);
				string enTipDesc = tip.DisplayDescription;
				string enGroupName = group.DisplayName;
				string enSession = SessionStatsService.Instance.CompactSummary;

				Assert.Equal("Pool #42", enTabTitle);
				Assert.Equal("Group", enGroupName);
				Assert.False(string.IsNullOrWhiteSpace(enTipDesc));
				Assert.False(string.IsNullOrWhiteSpace(enSession));

				loc.ApplyLanguage(AppLanguageCodes.ChineseSimplified, persist: false);
				panel.UpdateLayout();
				group.RefreshLocalization();
				Assert.Equal(SortBy.Score, sortCombo.SelectedValue);
				Assert.Equal(SearchRating.Safe, ratingCombo.SelectedValue);
				Assert.Null(fileTypeCombo.SelectedValue);
				Assert.Equal("全部", ((LocalizedEnumItem)fileTypeCombo.SelectedItem).Display);
				Assert.NotEqual(enTabTitle, PostTabTitleHelper.ForPool(42, null));
				Assert.NotEqual(enGroupName, group.DisplayName);
				Assert.NotEqual(enTipDesc, tip.DisplayDescription);

				model.FileType = E621FileType.PNG;
				fileTypeCombo.GetBindingExpression(ComboBox.SelectedValueProperty)?.UpdateTarget();
				Assert.Equal(E621FileType.PNG, fileTypeCombo.SelectedValue);

				loc.ApplyLanguage(AppLanguageCodes.Furry, persist: false);
				panel.UpdateLayout();
				Assert.Equal(SortBy.Score, sortCombo.SelectedValue);
				Assert.Equal(SearchRating.Safe, ratingCombo.SelectedValue);
				Assert.Equal(E621FileType.PNG, fileTypeCombo.SelectedValue);

				loc.ApplyLanguage(AppLanguageCodes.Pseudo, persist: false);
				panel.UpdateLayout();
				Assert.Equal(SortBy.Score, sortCombo.SelectedValue);
				Assert.Equal(SearchRating.Safe, ratingCombo.SelectedValue);
				Assert.Equal(E621FileType.PNG, fileTypeCombo.SelectedValue);
				Assert.StartsWith("[!! ", ((LocalizedEnumItem)sortCombo.SelectedItem).Display);
			} finally {
				loc.ApplyLanguage(original, persist: false);
			}
		});
	}

	public sealed class Phase3DummySearchModel {
		public SortBy Sort { get; set; } = SortBy.Score;
		public SearchRating Rating { get; set; } = SearchRating.Safe;
		public E621FileType? FileType { get; set; } = null;
	}

	[Fact]
	public void Phase4HotSwitching_LocalizesDataGridHeadersDetailHelpersAndDockModels() {
		WpfTestApplicationHost.Run(() => {
			LocalizationService loc = LocalizationService.Instance;
			string original = loc.RequestedLanguageCode;
			try {
				loc.ApplyLanguage(AppLanguageCodes.English, persist: false);

				const string xaml = """
					<DataGrid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					          xmlns:loc="clr-namespace:YiffBrowser.BaseFramework.Localization;assembly=YiffBrowser.BaseFramework"
					          xmlns:str="clr-namespace:YiffBrowser.Strings;assembly=YiffBrowser.Strings"
					          AutoGenerateColumns="False">
						<DataGrid.Columns>
							<DataGridTextColumn Header="{loc:Tr Key={x:Static str:LocKeys.E621_PoolsPanel_ColName}}"/>
							<DataGridTextColumn Header="{loc:Tr Key={x:Static str:LocKeys.E621_PoolsPanel_ColPosts}}"/>
						</DataGrid.Columns>
					</DataGrid>
					""";

				DataGrid grid = (DataGrid)XamlReader.Parse(xaml);
				grid.Measure(new Size(400, 120));
				grid.Arrange(new Rect(0, 0, 400, 120));
				grid.UpdateLayout();

				Assert.Equal("Name", grid.Columns[0].Header);
				Assert.Equal("Posts", grid.Columns[1].Header);

				YiffBrowser.E621.Models.RelationTreeNode root = new() {
					Post = new E621Post { ID = 10, Rating = E621Rating.Safe },
					Depth = 0,
					IsSeed = true,
				};
				YiffBrowser.E621.Models.RelationTreeNode child = new() {
					Post = new E621Post { ID = 11, Rating = E621Rating.Safe },
					Depth = 1,
					IsSeed = false,
				};
				root.Children.Add(child);

				BookmarkNode bookmark = BookmarkNode.CreateBookmark([], page: 3);
				BlockGroupItem accountGroup = new(new TagBlockGroupState { Name = "Account", IsAccount = true }, _ => { });
				HighlightGroupItem followGroup = new(new HighlightGroupState { Name = "Followed", IsFollow = true }, _ => { });
				ClosedTabGridRow closedRow = new(new ClosedTabBatch {
					Tabs = [new ClosedTabRecord { Tags = [], Page = 2 }],
				});

				Assert.Equal("Current · Root", RelationGraphLayoutEngine.ComputeRoles(root, 10)[10].BadgeText);
				Assert.Equal("Unknown", PostHeaderInfoFormatter.FormatFileSummary(null));
				Assert.Equal("just now", E621CommentViewModel.FormatRelativeTime(DateTime.UtcNow, DateTime.UtcNow));
				Assert.Equal("Account (Cloud)", accountGroup.DisplayName);
				Assert.Equal("Followed (cloud)", followGroup.DisplayName);
				Assert.Equal("(empty) · p.3", bookmark.DisplayText);
				Assert.Equal("1 tab", closedRow.CountLabel);
				Assert.False(TagMatcher.ValidateExpression("(", out string? enTagErr));
				Assert.Equal("Unexpected end of expression", enTagErr);

				// DText quote MUST remain English even in zh-Hans (posted publicly to e621).
				loc.ApplyLanguage(AppLanguageCodes.ChineseSimplified, persist: false);
				grid.UpdateLayout();
				accountGroup.RefreshLocalization();
				followGroup.RefreshLocalization();
				bookmark.RefreshLocalization();
				closedRow.RefreshLocalization();

				Assert.Equal("名称", grid.Columns[0].Header);
				Assert.Equal("帖子数", grid.Columns[1].Header);
				Assert.Equal("当前 · 根", RelationGraphLayoutEngine.ComputeRoles(root, 10)[10].BadgeText);
				Assert.Equal("未知", PostHeaderInfoFormatter.FormatFileSummary(null));
				Assert.Equal("刚刚", E621CommentViewModel.FormatRelativeTime(DateTime.UtcNow, DateTime.UtcNow));
				Assert.Equal("Account（云端）", accountGroup.DisplayName);
				Assert.Equal("Followed（云端）", followGroup.DisplayName);
				Assert.Equal("(空白) · 第 3 页", bookmark.DisplayText);
				Assert.Equal("1 个标签页", closedRow.CountLabel);
				Assert.False(TagMatcher.ValidateExpression("(", out string? zhTagErr));
				Assert.Equal("表达式意外结束", zhTagErr);
				Assert.Equal("[quote]\"Wolf\":/users/42 said:\nhello\n[/quote]\n\n", E621CommentViewModel.FormatDTextQuote("Wolf", 42, "hello"));

				loc.ApplyLanguage(AppLanguageCodes.Furry, persist: false);
				grid.UpdateLayout();
				Assert.Equal("Here · Den Root", RelationGraphLayoutEngine.ComputeRoles(root, 10)[10].BadgeText);

				loc.ApplyLanguage(AppLanguageCodes.Pseudo, persist: false);
				grid.UpdateLayout();
				Assert.StartsWith("[!! ", (string)grid.Columns[0].Header);
			} finally {
				loc.ApplyLanguage(original, persist: false);
			}
		});
	}

	[Fact]
	public void DataGridLocalization_ResetAutoColumnWidths_ClearsCachedAutoSizesAndPreservesFixedColumns() {
		WpfTestApplicationHost.Run(() => {
			DataGrid grid = new() { AutoGenerateColumns = false };
			DataGridTextColumn autoCol = new() {
				Header = "Posts",
				Width = new DataGridLength(1.0, DataGridLengthUnitType.Auto, 172.0, 172.0),
			};
			DataGridTextColumn cellsCol = new() {
				Header = "Updated",
				Width = new DataGridLength(1.0, DataGridLengthUnitType.SizeToCells, 210.0, 210.0),
			};
			DataGridTextColumn headerCol = new() {
				Header = "Action",
				Width = new DataGridLength(1.0, DataGridLengthUnitType.SizeToHeader, 188.0, 188.0),
			};
			DataGridTextColumn starCol = new() {
				Header = "Name",
				Width = new DataGridLength(1.0, DataGridLengthUnitType.Star),
			};
			DataGridTextColumn pixelCol = new() {
				Header = "Id",
				Width = new DataGridLength(140.0, DataGridLengthUnitType.Pixel),
			};

			grid.Columns.Add(autoCol);
			grid.Columns.Add(cellsCol);
			grid.Columns.Add(headerCol);
			grid.Columns.Add(starCol);
			grid.Columns.Add(pixelCol);

			Assert.Equal(172.0, autoCol.Width.DesiredValue);
			Assert.Equal(210.0, cellsCol.Width.DesiredValue);
			Assert.Equal(188.0, headerCol.Width.DesiredValue);

			DataGridLocalization.ResetAutoColumnWidths(grid);

			Assert.Equal(DataGridLengthUnitType.Auto, autoCol.Width.UnitType);
			Assert.Equal(0.0, autoCol.Width.DesiredValue);
			Assert.True(autoCol.Width.DisplayValue < 172.0);

			Assert.Equal(DataGridLengthUnitType.SizeToCells, cellsCol.Width.UnitType);
			Assert.Equal(0.0, cellsCol.Width.DesiredValue);
			Assert.True(cellsCol.Width.DisplayValue < 210.0);

			Assert.Equal(DataGridLengthUnitType.SizeToHeader, headerCol.Width.UnitType);
			Assert.Equal(0.0, headerCol.Width.DesiredValue);
			Assert.True(headerCol.Width.DisplayValue < 188.0);

			Assert.True(starCol.Width.IsStar);
			Assert.Equal(1.0, starCol.Width.Value);
			Assert.True(pixelCol.Width.IsAbsolute);
			Assert.Equal(140.0, pixelCol.Width.Value);
		});
	}

	[Fact]
	public void Phase5HotSwitching_LocalizesAccountHolidayStatsAndRemovesLegacyResx() {
		string[] resources = typeof(LocaleResourceCatalog).Assembly.GetManifestResourceNames();
		Assert.DoesNotContain(resources, r => r.Contains("AppStrings", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(resources, r => r.EndsWith(".resources", StringComparison.OrdinalIgnoreCase));

		WpfTestApplicationHost.Run(() => {
			LocalizationService loc = LocalizationService.Instance;
			string original = loc.RequestedLanguageCode;
			try {
				DateTime normalDay = new(2026, 4, 10);
				DateTime created5YearsAgo = new(2021, 4, 10);

				loc.ApplyLanguage(AppLanguageCodes.English, persist: false);
				WelcomeGreeting? enAnniv = WelcomeInLanguages.GetSpecialGreeting(normalDay, created5YearsAgo, false, forceAnniversary: true, false, false, false);
				WelcomeGreeting? enXmas = WelcomeInLanguages.GetSpecialGreeting(normalDay, null, false, false, false, false, forceChristmas: true);
				Assert.Equal("Happy 5th Anniversary!", enAnniv?.Text);
				Assert.Equal("Merry Christmas!", enXmas?.Text);
				Assert.Contains("maintenance", E621UserService.FormatLoginFailure(new HttpResult<string>(
					HttpResultType.Error, System.Net.HttpStatusCode.ServiceUnavailable, null, 10, DateTime.Now,
					FailureKind: HttpFailureKind.Maintenance)), StringComparison.OrdinalIgnoreCase);

				loc.ApplyLanguage(AppLanguageCodes.ChineseSimplified, persist: false);
				WelcomeGreeting? zhAnniv = WelcomeInLanguages.GetSpecialGreeting(normalDay, created5YearsAgo, false, forceAnniversary: true, false, false, false);
				WelcomeGreeting? zhXmas = WelcomeInLanguages.GetSpecialGreeting(normalDay, null, false, false, false, false, forceChristmas: true);
				Assert.Equal("注册 5 周年快乐！", zhAnniv?.Text);
				Assert.Equal("圣诞快乐！", zhXmas?.Text);
				Assert.Contains("维护", E621UserService.FormatLoginFailure(new HttpResult<string>(
					HttpResultType.Error, System.Net.HttpStatusCode.ServiceUnavailable, null, 10, DateTime.Now,
					FailureKind: HttpFailureKind.Maintenance)));

				loc.ApplyLanguage(AppLanguageCodes.Furry, persist: false);
				WelcomeGreeting? furryXmas = WelcomeInLanguages.GetSpecialGreeting(normalDay, null, false, false, false, false, forceChristmas: true);
				Assert.Contains("Fluffmas", furryXmas?.Text);

				loc.ApplyLanguage(AppLanguageCodes.Pseudo, persist: false);
				WelcomeGreeting? pseudoXmas = WelcomeInLanguages.GetSpecialGreeting(normalDay, null, false, false, false, false, forceChristmas: true);
				Assert.StartsWith("[!! ", pseudoXmas?.Text);
				Assert.StartsWith("[!! ", E621UserService.FormatLoginFailure(new HttpResult<string>(
					HttpResultType.Error, System.Net.HttpStatusCode.Unauthorized, null, 10, DateTime.Now)));
			} finally {
				loc.ApplyLanguage(original, persist: false);
			}
		});
	}

	[Fact]
	public void ClippingBorder_AutoSizedButtonHotSwitch_ExpandsChildClipWithoutTruncatingContent() {
		WpfTestApplicationHost.Run(() => {
			ClippingBorderSync.EnsureRegistered();

			TextBlock textBlock = new() {
				Text = "重置",
				FontSize = 12,
				Margin = new Thickness(10, 0, 10, 0),
				VerticalAlignment = VerticalAlignment.Center,
				Foreground = Brushes.White,
			};

			Grid innerGrid = new();
			innerGrid.Children.Add(textBlock);

			RW.Common.WPF.Controls.ClippingBorder clippingBorder = new() {
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Center,
				Height = 28,
				BorderThickness = new Thickness(1),
				BorderBrush = Brushes.Gray,
				CornerRadius = new CornerRadius(4),
				Child = innerGrid,
			};

			Grid host = new() {
				Width = 320,
				Height = 40,
				Background = Brushes.Black,
			};
			host.Children.Add(clippingBorder);

			host.Measure(new Size(320, 40));
			host.Arrange(new Rect(0, 0, 320, 40));
			host.UpdateLayout();

			RenderTargetBitmap initialBitmap = new(320, 40, 96, 96, PixelFormats.Pbgra32);
			initialBitmap.Render(host);
			double narrowWidth = clippingBorder.ActualWidth;

			textBlock.Text = "[!! Rêšéŧ～～～～ !!]";
			host.UpdateLayout();

			Assert.True(clippingBorder.ActualWidth > narrowWidth + 50,
				$"Expected button width to expand significantly beyond {narrowWidth}, got {clippingBorder.ActualWidth}.");

			RectangleGeometry clip = Assert.IsType<RectangleGeometry>(clippingBorder.Child.Clip);
			Assert.True(clip.Rect.Width >= clippingBorder.ActualWidth - 2.5,
				$"Expected child clip width >= {clippingBorder.ActualWidth - 2.5}, got {clip.Rect.Width}.");

			RenderTargetBitmap expandedBitmap = new(320, 40, 96, 96, PixelFormats.Pbgra32);
			expandedBitmap.Render(host);

			int stride = 320 * 4;
			byte[] pixels = new byte[stride * 40];
			expandedBitmap.CopyPixels(pixels, stride, 0);

			int startX = (int)narrowWidth + 8;
			int endX = Math.Min(319, (int)clippingBorder.ActualWidth - 10);
			bool hasBrightGlyphPixel = false;
			for (int y = 0; y < 40 && !hasBrightGlyphPixel; y++) {
				int rowOffset = y * stride;
				for (int x = startX; x <= endX; x++) {
					int idx = rowOffset + (x * 4);
					byte b = pixels[idx];
					byte g = pixels[idx + 1];
					byte r = pixels[idx + 2];
					if (r > 180 && g > 180 && b > 180) {
						hasBrightGlyphPixel = true;
						break;
					}
				}
			}

			Assert.True(hasBrightGlyphPixel,
				$"Expected bright rendered glyph pixels between x={startX} and x={endX} (narrowWidth={narrowWidth}, actualWidth={clippingBorder.ActualWidth}).");
		});
	}

	[Fact]
	public void WpfMarkupExtensions_HotSwitchTextFormattedTextAndEnumComboWithoutClearingSelection() {
		WpfTestApplicationHost.Run(() => {
			LocalizationService loc = LocalizationService.Instance;
			string original = loc.RequestedLanguageCode;
			try {
				loc.ApplyLanguage(AppLanguageCodes.English, persist: false);

				const string xaml = """
					<StackPanel xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
					            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
					            xmlns:enums="clr-namespace:YiffBrowser.BaseFramework.Enums;assembly=YiffBrowser.BaseFramework"
					            xmlns:loc="clr-namespace:YiffBrowser.BaseFramework.Localization;assembly=YiffBrowser.BaseFramework"
					            xmlns:str="clr-namespace:YiffBrowser.Strings;assembly=YiffBrowser.Strings">
						<TextBlock x:Name="StaticLabel" Text="{loc:Tr Key={x:Static str:LocKeys.Settings_General_Language_Title}}"/>
						<TextBlock x:Name="FmtLabel" Text="{loc:TrFmt Key={x:Static str:LocKeys.Settings_DialogTitle}, Arg0={Binding AppName}}"/>
						<ComboBox x:Name="ThemeCombo"
						          DisplayMemberPath="Display"
						          SelectedValuePath="Value"
						          ItemsSource="{loc:EnumItems EnumType={x:Type enums:AppThemeMode}}"
						          SelectedValue="{Binding Mode, Mode=TwoWay}"/>
					</StackPanel>
					""";

				StackPanel panel = (StackPanel)XamlReader.Parse(xaml);
				panel.DataContext = new DummyBindingModel();
				panel.Measure(new Size(400, 200));
				panel.Arrange(new Rect(0, 0, 400, 200));
				panel.UpdateLayout();

				TextBlock staticLabel = (TextBlock)panel.FindName("StaticLabel");
				TextBlock fmtLabel = (TextBlock)panel.FindName("FmtLabel");
				ComboBox combo = (ComboBox)panel.FindName("ThemeCombo");

				Assert.Equal("Language", staticLabel.Text);
				Assert.Equal("Yiff Browser - Settings", fmtLabel.Text);
				Assert.Equal(AppThemeMode.Dark, combo.SelectedValue);
				Assert.Equal("Dark", ((LocalizedEnumItem)combo.SelectedItem).Display);

				loc.ApplyLanguage(AppLanguageCodes.ChineseSimplified, persist: false);
				panel.UpdateLayout();
				Assert.Equal("界面语言", staticLabel.Text);
				Assert.Equal("Yiff Browser - 设置", fmtLabel.Text);
				Assert.Equal(AppThemeMode.Dark, combo.SelectedValue);
				Assert.Equal("深色", ((LocalizedEnumItem)combo.SelectedItem).Display);

				loc.ApplyLanguage(AppLanguageCodes.Furry, persist: false);
				panel.UpdateLayout();
				Assert.Equal("Speak / Bark", staticLabel.Text);
				Assert.Equal(AppThemeMode.Dark, combo.SelectedValue);

				loc.ApplyLanguage(AppLanguageCodes.Pseudo, persist: false);
				panel.UpdateLayout();
				Assert.StartsWith("[!! ", staticLabel.Text);
				Assert.Equal(AppThemeMode.Dark, combo.SelectedValue);
			} finally {
				loc.ApplyLanguage(original, persist: false);
			}
		});
	}

	public sealed class DummyBindingModel {
		public string AppName { get; } = "Yiff Browser";
		public AppThemeMode Mode { get; set; } = AppThemeMode.Dark;
	}

	private sealed class AppSettingsServiceStub : IAppSettingsService {
		public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
		public string FilePath => string.Empty;
		public AppSettingsModel Model { get; set; } = new();
		public AppSettingsModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void SaveSettings(AppSettingsModel model) => Model = model;
		public void ResetSettings() => Model = new();
	}

	private sealed class AppProfileServiceStub : IAppProfileService {
		public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
		public string FilePath => string.Empty;
		public AppProfileModel Model { get; set; } = new();
		public AppProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void SaveSettings(AppProfileModel model) => Model = model;
		public void ResetSettings() => Model = new();
		public void ScheduleSave() { }
		public void FlushSave() { }
	}

	private sealed class VideoControlsServiceStub : IVideoControlsService {
		public VideoControlsParameters Parameters { get; } = new();
		public void ApplyFromProfile() { }
		public void SaveToProfile() { }
	}
}
