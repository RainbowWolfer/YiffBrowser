using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Xunit;

namespace YiffBrowser.E621.Tests;

public class ThemeStyleIntegrityTests {
	private static readonly HashSet<string> StandardForegroundControls = new(StringComparer.Ordinal) {
		"ListBox",
		"ListBoxItem",
		"ListView",
		"ListViewItem",
		"TreeView",
		"TreeViewItem",
		"ComboBox",
		"ComboBoxItem",
		"TabControl",
		"TabItem",
		"DataGrid",
		"DataGridRow",
		"DataGridColumnHeader",
		"DataGridRowHeader",
		"Button",
		"ToggleButton",
		"RadioButton",
		"CheckBox",
		"GroupBox",
		"Expander",
		"MenuItem",
		"ContextMenu",
		"TextBox",
		"PasswordBox",
		"ToolTip",
		"Label",
	};

	private static readonly HashSet<string> VisualOnlyStyleKeys = new(StringComparer.Ordinal) {
		"ColorSwatchButton",
		"TreeView.Small.ExpandToggle",
		"SliderRepeatButtonHorizontal.Playback",
	};

	[Fact]
	public void CustomControlStylesWithoutBasedOn_MustExplicitlyDefineForeground() {
		string repoRoot = FindRepoRoot();
		string sourceRoot = Path.Combine(repoRoot, "Source");
		XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
		List<string> violations = [];

		foreach (string xamlFile in Directory.EnumerateFiles(sourceRoot, "*.xaml", SearchOption.AllDirectories)) {
			if (IsExcludedPath(xamlFile)) {
				continue;
			}

			string relPath = Path.GetRelativePath(repoRoot, xamlFile);
			XDocument doc = XDocument.Load(xamlFile, LoadOptions.SetLineInfo);

			foreach (XElement style in doc.Descendants().Where(static e => e.Name.LocalName == "Style")) {
				if (style.Attribute("BasedOn") != null) {
					continue;
				}

				string? targetTypeAttr = style.Attribute("TargetType")?.Value;
				if (string.IsNullOrWhiteSpace(targetTypeAttr)) {
					continue;
				}

				string normalizedTargetType = NormalizeTypeName(targetTypeAttr);
				if (!IsStandardForegroundControl(normalizedTargetType)) {
					continue;
				}

				string? styleKey = style.Attribute(xNs + "Key")?.Value;
				if (styleKey != null && VisualOnlyStyleKeys.Contains(styleKey)) {
					continue;
				}

				bool hasForegroundSetter = style.Elements()
					.Where(static e => e.Name.LocalName == "Setter")
					.Any(static s => {
						string? prop = s.Attribute("Property")?.Value;
						return string.Equals(prop, "Foreground", StringComparison.Ordinal)
							|| string.Equals(prop, "TextElement.Foreground", StringComparison.Ordinal);
					});

				if (!hasForegroundSetter) {
					IXmlLineInfo lineInfo = style;
					int line = lineInfo.HasLineInfo() ? lineInfo.LineNumber : 0;
					string label = styleKey ?? $"<inline {normalizedTargetType}>";
					violations.Add($"{relPath}:{line} — Style '{label}' (TargetType='{targetTypeAttr}') lacks BasedOn and Foreground/TextElement.Foreground setter");
				}
			}
		}

		Assert.True(
			violations.Count == 0,
			$"Found {violations.Count} custom control style(s) that risk falling back to Windows Aero2 black Foreground in Dark Theme:\n"
			+ string.Join("\n", violations));
	}

	[Fact]
	public void StandalonePopups_MustEstablishThemeForeground() {
		string repoRoot = FindRepoRoot();
		string sourceRoot = Path.Combine(repoRoot, "Source");
		XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";
		List<string> violations = [];

		foreach (string xamlFile in Directory.EnumerateFiles(sourceRoot, "*.xaml", SearchOption.AllDirectories)) {
			if (IsExcludedPath(xamlFile) || string.Equals(Path.GetFileName(xamlFile), "CustomMenu.xaml", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}

			string relPath = Path.GetRelativePath(repoRoot, xamlFile);
			XDocument doc = XDocument.Load(xamlFile, LoadOptions.SetLineInfo);

			foreach (XElement popup in doc.Descendants().Where(static e => e.Name.LocalName == "Popup")) {
				string? popupName = popup.Attribute(xNs + "Name")?.Value ?? popup.Attribute("Name")?.Value;
				XElement? rootChild = popup.Elements().FirstOrDefault(static e => !e.Name.LocalName.StartsWith("Popup.", StringComparison.Ordinal));
				if (rootChild == null) {
					continue;
				}

				if (!HasThemeForeground(rootChild) && !(rootChild.Elements().FirstOrDefault() is XElement inner && HasThemeForeground(inner))) {
					IXmlLineInfo lineInfo = popup;
					int line = lineInfo.HasLineInfo() ? lineInfo.LineNumber : 0;
					string label = popupName ?? "<unnamed Popup>";
					violations.Add($"{relPath}:{line} — Popup '{label}' root does not use ButtonPopupBorder or set TextElement.Foreground");
				}
			}
		}

		Assert.True(
			violations.Count == 0,
			$"Found {violations.Count} standalone Popup(s) missing theme foreground inheritance:\n"
			+ string.Join("\n", violations));
	}

	private static bool HasThemeForeground(XElement element) {
		string? styleAttr = element.Attribute("Style")?.Value;
		if (styleAttr != null && styleAttr.Contains("ButtonPopupBorder", StringComparison.Ordinal)) {
			return true;
		}

		return element.Attribute("TextElement.Foreground") != null;
	}

	private static bool IsStandardForegroundControl(string normalizedType) {
		return StandardForegroundControls.Contains(normalizedType)
			|| StandardForegroundControls.Any(ctrl => normalizedType.EndsWith(ctrl, StringComparison.Ordinal) && normalizedType != "PostCardControl");
	}

	private static string NormalizeTypeName(string raw) {
		string value = raw.Trim();
		Match xTypeMatch = Regex.Match(value, @"^\{x:Type\s+([^}\s]+)\}$");
		if (xTypeMatch.Success) {
			value = xTypeMatch.Groups[1].Value;
		}

		int colonIndex = value.IndexOf(':');
		return colonIndex >= 0 ? value[(colonIndex + 1)..] : value;
	}

	private static bool IsExcludedPath(string filePath) {
		string sep = Path.DirectorySeparatorChar.ToString();
		return filePath.Contains($"{sep}bin{sep}", StringComparison.OrdinalIgnoreCase)
			|| filePath.Contains($"{sep}obj{sep}", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(Path.GetFileName(filePath), "NativeControls.xaml", StringComparison.OrdinalIgnoreCase);
	}

	private static string FindRepoRoot() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null) {
			if (File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
				return dir.FullName;
			}

			dir = dir.Parent;
		}

		throw new DirectoryNotFoundException("Could not locate repository root containing YiffBrowser.slnx.");
	}
}
