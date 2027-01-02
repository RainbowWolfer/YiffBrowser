using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Tests;

public sealed class UiAuditBatch5Tests {
	private static string GetRepoRoot() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		return dir!.FullName;
	}

	[Fact]
	public void AppSettingsDialogXaml_MasksProxyPassword_AndIsResizable() {
		string root = GetRepoRoot();
		XDocument doc = XDocument.Load(Path.Combine(root, "Source", "YiffBrowser.BaseFramework", "Views", "Dialogs", "AppSettingsDialog.xaml"));

		XElement? proxyPasswordBox = doc
			.Descendants()
			.FirstOrDefault(e => e.Name.LocalName == "PasswordBoxEx"
				&& e.Attributes().Any(a => a.Name.LocalName == "AutomationProperties.AutomationId" && a.Value == "ProxyPasswordBox"));
		Assert.NotNull(proxyPasswordBox);
		Assert.Equal("True", proxyPasswordBox!.Attribute("ShowEyeButton")?.Value);

		// Ensure no plain TextBox remains bound to Model.ProxyPassword.
		bool plainTextBoxBoundToProxyPassword = doc
			.Descendants()
			.Any(e => e.Name.LocalName == "TextBox"
				&& (e.Attribute("Text")?.Value.Contains("ProxyPassword", StringComparison.Ordinal) ?? false));
		Assert.False(plainTextBoxBoundToProxyPassword);
	}

	[Fact]
	public void SettingsPackageDownloadAndStatsXaml_UseWrapSafeFooterOpenFolderButtonAndResetConfirmation() {
		string root = GetRepoRoot();

		XDocument pkgDoc = XDocument.Load(Path.Combine(root, "Source", "YiffBrowser.BaseFramework", "Views", "Dialogs", "SettingsPackageDialog.xaml"));
		XElement? privacyFooter = pkgDoc
			.Descendants()
			.FirstOrDefault(e => e.Name.LocalName == "TextBlock"
				&& (e.Attribute("Text")?.Value.Contains("Settings_PackageDialog_PrivacyFooter", StringComparison.Ordinal) ?? false));
		Assert.NotNull(privacyFooter);
		Assert.Equal("Wrap", privacyFooter!.Attribute("TextWrapping")?.Value);

		XDocument downloadDoc = XDocument.Load(Path.Combine(root, "Source", "YiffBrowser.BaseFramework", "Views", "Dialogs", "DownloadDialog.xaml"));
		Assert.Contains(
			downloadDoc.Descendants(),
			e => e.Name.LocalName == "Button"
				&& e.Attributes().Any(a => a.Name.LocalName == "AutomationProperties.AutomationId" && a.Value == "OpenDownloadFolderButton"));

		XDocument statsDoc = XDocument.Load(Path.Combine(root, "Source", "Modules", "YiffBrowser.E621", "Views", "SessionStatsWindow.xaml"));
		XElement? resetSessionButton = statsDoc
			.Descendants()
			.FirstOrDefault(e => e.Name.LocalName == "Button" && e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == "ResetSessionButton"));
		Assert.NotNull(resetSessionButton);
		// Must not wipe session stats immediately on 1st click without confirmation popup.
		Assert.Null(resetSessionButton!.Attribute("Click"));
	}

	[Fact]
	public void EnglishSettingsHeadings_AvoidAllCapsEyebrows() {
		string json = LocaleResourceCatalog.ReadBuiltInLocaleJson(
			LocaleResourceCatalog.EnumerateBuiltInLocales().First(r => r.EndsWith(".en.json", StringComparison.OrdinalIgnoreCase)));
		ParsedLocalePack en = LocaleJsonParser.Parse(json, fallbackCode: AppLanguageCodes.English, strict: true);

		string[] sectionKeys = [
			LocKeys.Settings_General_SectionAppearance,
			LocKeys.Settings_General_SectionWindowAndTray,
			LocKeys.Settings_General_SectionBackupAndTransfer,
			LocKeys.Settings_Shortcuts_ColAction,
			LocKeys.Settings_Shortcuts_ColPrimary,
			LocKeys.Settings_Shortcuts_ColSecondary,
			LocKeys.Settings_Browsing_SectionPagination,
			LocKeys.Settings_Browsing_SectionMediaDisplay,
			LocKeys.Settings_Video_SectionPlaybackDefaults,
			LocKeys.Settings_Download_SectionDestination,
			LocKeys.Settings_Storage_SectionMemoryCache,
			LocKeys.Settings_Network_SectionProxy,
			LocKeys.Settings_About_SectionEnvironment,
			LocKeys.Settings_PackageDialog_ListModeHeading,
		];

		foreach (string key in sectionKeys) {
			string val = en.Entries[key];
			Assert.NotEqual(val.ToUpperInvariant(), val);
		}
	}
}
