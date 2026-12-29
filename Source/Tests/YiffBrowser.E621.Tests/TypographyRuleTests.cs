using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Xml.Linq;
using Xunit;
using YiffBrowser.E621.Controls;

namespace YiffBrowser.E621.Tests;

public class TypographyRuleTests {

	[Fact]
	public void AllXamlAndCSharpSources_MustUseStrictlyEvenIntegerFontSizes() {
		string repoRoot = FindRepoRoot();
		string sourceRoot = Path.Combine(repoRoot, "Source");
		List<string> violations = [];

		Regex xamlAttrRegex = new(@"\b(?:[\w.]+\.)?FontSize\s*=\s*""([0-9]+(?:\.[0-9]+)?)""", RegexOptions.Compiled);
		Regex xamlSetterRegex = new(@"<Setter\b[^>]*\bProperty\s*=\s*""[^""]*FontSize""[^>]*>", RegexOptions.Compiled | RegexOptions.Singleline);
		Regex xamlSetterValueRegex = new(@"\bValue\s*=\s*""([0-9]+(?:\.[0-9]+)?)""", RegexOptions.Compiled);
		Regex xamlDoubleResRegex = new(@"x:Key\s*=\s*""[^""]*FontSize[^""]*""[^>]*>\s*([0-9]+(?:\.[0-9]+)?)\s*<", RegexOptions.Compiled);
		Regex csFontSizeLiteralRegex = new(@"\bFontSize\s*=\s*([0-9]+(?:\.[0-9]+)?)[dDfFmM]?\b|\bSetFontSize\s*\([^,]+,\s*([0-9]+(?:\.[0-9]+)?)[dDfFmM]?\s*\)", RegexOptions.Compiled);

		foreach (string xamlFile in Directory.EnumerateFiles(sourceRoot, "*.xaml", SearchOption.AllDirectories)) {
			if (IsExcludedBuildPath(xamlFile)) {
				continue;
			}

			string relPath = Path.GetRelativePath(repoRoot, xamlFile);
			string content = File.ReadAllText(xamlFile);

			foreach (Match match in xamlAttrRegex.Matches(content)) {
				CheckEvenFontSize(relPath, content, match.Index, match.Groups[1].Value, violations);
			}

			foreach (Match setterMatch in xamlSetterRegex.Matches(content)) {
				Match valueMatch = xamlSetterValueRegex.Match(setterMatch.Value);
				if (valueMatch.Success) {
					CheckEvenFontSize(relPath, content, setterMatch.Index, valueMatch.Groups[1].Value, violations);
				}
			}

			foreach (Match resMatch in xamlDoubleResRegex.Matches(content)) {
				CheckEvenFontSize(relPath, content, resMatch.Index, resMatch.Groups[1].Value, violations);
			}
		}

		foreach (string csFile in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)) {
			if (IsExcludedBuildPath(csFile) || csFile.Contains($"{Path.DirectorySeparatorChar}Tests{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}

			string relPath = Path.GetRelativePath(repoRoot, csFile);
			string content = File.ReadAllText(csFile);

			foreach (Match match in csFontSizeLiteralRegex.Matches(content)) {
				string raw = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
				CheckEvenFontSize(relPath, content, match.Index, raw, violations);
			}
		}

		Assert.True(
			violations.Count == 0,
			$"Found {violations.Count} non-even FontSize declaration(s) (all FontSize values must be positive even integers such as 10, 12, 14, 16, 18, 20, 24):\n"
			+ string.Join("\n", violations));
	}

	[Theory]
	[InlineData(8.5, 10.0, 10.0)]
	[InlineData(9.5, 10.0, 10.0)]
	[InlineData(10.5, 10.0, 10.0)]
	[InlineData(11.0, 10.0, 12.0)]
	[InlineData(11.5, 10.0, 12.0)]
	[InlineData(12.32, 12.0, 12.0)]
	[InlineData(13.5, 12.0, 14.0)]
	[InlineData(14.5, 12.0, 14.0)]
	[InlineData(15.0, 12.0, 16.0)]
	[InlineData(19.0, 12.0, 20.0)]
	public void SnapToEvenFontSize_AlwaysProducesEvenIntegerAtOrAboveMinimum(double input, double minEven, double expected) {
		double actual = DTextView.SnapToEvenFontSize(input, minEven);
		Assert.Equal(expected, actual);
		Assert.Equal(0.0, actual % 2.0);
	}

	[Fact]
	public void DTextView_RenderedElements_AllUseEvenIntegerFontSizes() {
		WpfTestApplicationHost.Run(() => {
			const string templateXaml = """
				<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
				                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
				                 xmlns:bf="clr-namespace:YiffBrowser.BaseFramework.Controls;assembly=YiffBrowser.BaseFramework"
				                 xmlns:c="clr-namespace:YiffBrowser.E621.Controls;assembly=YiffBrowser.E621"
				                 TargetType="{x:Type c:DTextView}">
					<Grid>
						<StackPanel x:Name="PART_BlocksHost"/>
						<bf:TextBoxExtend x:Name="PART_RawTextBox" Visibility="Collapsed"/>
						<TextBlock x:Name="PART_EmptyText" Visibility="Collapsed"/>
					</Grid>
				</ControlTemplate>
				""";

			DTextView view = new() {
				FontSize = 14,
				Template = (ControlTemplate)XamlReader.Parse(templateXaml),
				DText = """
					h1. Main Heading
					h2. Sub Heading
					h3. Section Heading
					h6. Small Heading

					[quote="artist"]Quoted text with `inline_code()`, [sup]sup[/sup], [sub]sub[/sub], and [tn]translation note[/tn].[/quote]

					[code]
					int limit = 75;
					[/code]
					""",
			};

			view.ApplyTemplate();
			view.Measure(new Size(500, 800));
			view.Arrange(new Rect(0, 0, 500, 800));
			view.UpdateLayout();

			StackPanel? blocksHost = view.Template.FindName("PART_BlocksHost", view) as StackPanel;
			Assert.NotNull(blocksHost);
			Assert.NotEmpty(blocksHost.Children);

			List<double> checkedSizes = [];
			CollectElementFontSizes(blocksHost, checkedSizes);
			Assert.NotEmpty(checkedSizes);
			foreach (double size in checkedSizes) {
				Assert.True(size > 0 && Math.Abs(size % 2.0) < 1e-6, $"Expected even FontSize in DTextView output, got {size}");
			}
		});
	}

	private static void CollectElementFontSizes(DependencyObject node, List<double> sizes) {
		if (node.ReadLocalValue(TextElement.FontSizeProperty) is double localSize) {
			sizes.Add(localSize);
		}

		if (node is FlowDocumentScrollViewer fdsv && fdsv.Document != null) {
			CollectElementFontSizes(fdsv.Document, sizes);
		}

		foreach (object? child in LogicalTreeHelper.GetChildren(node)) {
			if (child is DependencyObject dep) {
				CollectElementFontSizes(dep, sizes);
			}
		}
	}

	[Fact]
	public void AllMonospaceFontFamilies_MustIncludeMicrosoftYaHeiUiFallback() {
		string repoRoot = FindRepoRoot();
		string sourceRoot = Path.Combine(repoRoot, "Source");
		List<string> violations = [];

		Regex xamlFontFamilyAttrRegex = new(@"\bFontFamily\s*=\s*""([^""]*(?:Cascadia\s+Mono|Consolas)[^""]*)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
		Regex xamlFontFamilySetterRegex = new(@"<Setter\b[^>]*\bProperty\s*=\s*""[^""]*FontFamily""[^>]*\bValue\s*=\s*""([^""]*(?:Cascadia\s+Mono|Consolas)[^""]*)""", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
		Regex csFontFamilyRegex = new(@"new\s+FontFamily\s*\(\s*""([^""]*(?:Cascadia\s+Mono|Consolas)[^""]*)""\s*\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

		foreach (string xamlFile in Directory.EnumerateFiles(sourceRoot, "*.xaml", SearchOption.AllDirectories)) {
			if (IsExcludedBuildPath(xamlFile)) {
				continue;
			}

			string relPath = Path.GetRelativePath(repoRoot, xamlFile);
			string content = File.ReadAllText(xamlFile);

			foreach (Match match in xamlFontFamilyAttrRegex.Matches(content)) {
				string family = match.Groups[1].Value;
				if (!family.Contains("Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)) {
					violations.Add($"  {relPath}:{GetLineNumber(content, match.Index)} -> FontFamily=\"{family}\"");
				}
			}

			foreach (Match match in xamlFontFamilySetterRegex.Matches(content)) {
				string family = match.Groups[1].Value;
				if (!family.Contains("Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)) {
					violations.Add($"  {relPath}:{GetLineNumber(content, match.Index)} -> Value=\"{family}\"");
				}
			}
		}

		foreach (string csFile in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)) {
			if (IsExcludedBuildPath(csFile) || csFile.Contains($"{Path.DirectorySeparatorChar}Tests{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}

			string relPath = Path.GetRelativePath(repoRoot, csFile);
			string content = File.ReadAllText(csFile);

			foreach (Match match in csFontFamilyRegex.Matches(content)) {
				string family = match.Groups[1].Value;
				if (!family.Contains("Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase)) {
					violations.Add($"  {relPath}:{GetLineNumber(content, match.Index)} -> new FontFamily(\"{family}\")");
				}
			}
		}

		Assert.True(
			violations.Count == 0,
			$"Found {violations.Count} monospace FontFamily declaration(s) missing 'Microsoft YaHei UI' CJK fallback:\n"
			+ string.Join("\n", violations));
	}

	[Fact]
	public void AllPlainWpfTextBoxesWithHandyControlPlaceholder_MustUseTextBoxExtendStyle() {
		string repoRoot = FindRepoRoot();
		string sourceRoot = Path.Combine(repoRoot, "Source");
		XNamespace wpfNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
		XNamespace hcNs = "https://handyorg.github.io/handycontrol";
		XName placeholderAttr = hcNs + "InfoElement.Placeholder";
		List<string> violations = [];

		foreach (string xamlFile in Directory.EnumerateFiles(sourceRoot, "*.xaml", SearchOption.AllDirectories)) {
			if (IsExcludedBuildPath(xamlFile)) {
				continue;
			}

			string relPath = Path.GetRelativePath(repoRoot, xamlFile);
			XDocument doc = XDocument.Load(xamlFile, LoadOptions.SetLineInfo);
			foreach (XElement element in doc.Descendants(wpfNs + "TextBox")) {
				if (element.Attribute(placeholderAttr) == null) {
					continue;
				}

				XAttribute? styleAttr = element.Attribute("Style");
				if (styleAttr != null && styleAttr.Value.Contains("Extend", StringComparison.Ordinal)) {
					continue;
				}

				XElement? styleProp = element.Element(wpfNs + "TextBox.Style");
				bool hasExtendStyleElement = styleProp != null && styleProp.Descendants(wpfNs + "Style")
					.Any(s => (string?)s.Attribute("BasedOn") is string basedOn && basedOn.Contains("TextBoxExtend", StringComparison.Ordinal));
				if (hasExtendStyleElement) {
					continue;
				}

				int line = (element as System.Xml.IXmlLineInfo)?.LineNumber ?? 0;
				violations.Add($"  {relPath}:{line} -> <TextBox Name=\"{(string?)element.Attribute("Name") ?? (string?)element.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name")}\">");
			}
		}

		Assert.True(
			violations.Count == 0,
			$"Found {violations.Count} plain WPF <TextBox> element(s) using hc:InfoElement.Placeholder without Style=\"{{StaticResource TextBoxExtend}}\":\n"
			+ string.Join("\n", violations));
	}

	[Fact]
	public void AllXamlSources_MustOnlyReferenceValidRwIconNameEnumLiterals() {
		string repoRoot = FindRepoRoot();
		string sourceRoot = Path.Combine(repoRoot, "Source");
		List<string> violations = [];

		Regex iconAttrRegex = new(@"\b(?:[\w]+:)?(?:IconExtension\.Icon|IconName|Icon)\s*=\s*""([^""{}]+)""", RegexOptions.Compiled);
		Regex iconSetterRegex = new(@"<Setter\b[^>]*\bProperty\s*=\s*""(?:[\w]+:)?(?:IconExtension\.Icon|IconName|Icon)""[^>]*\bValue\s*=\s*""([^""{}]+)""", RegexOptions.Compiled | RegexOptions.Singleline);

		foreach (string xamlFile in Directory.EnumerateFiles(sourceRoot, "*.xaml", SearchOption.AllDirectories)) {
			if (IsExcludedBuildPath(xamlFile)) {
				continue;
			}

			string relPath = Path.GetRelativePath(repoRoot, xamlFile);
			string content = File.ReadAllText(xamlFile);

			foreach (Match match in iconAttrRegex.Matches(content)) {
				ValidateIconLiteral(relPath, content, match.Index, match.Groups[1].Value, violations);
			}

			foreach (Match match in iconSetterRegex.Matches(content)) {
				ValidateIconLiteral(relPath, content, match.Index, match.Groups[1].Value, violations);
			}
		}

		Assert.True(
			violations.Count == 0,
			$"Found {violations.Count} invalid RW.Icons.IconNameEnum literal(s) in XAML:\n" + string.Join("\n", violations));
	}

	private static void ValidateIconLiteral(string relPath, string content, int charIndex, string rawValue, List<string> violations) {
		string trimmed = rawValue.Trim();
		if (trimmed.Length == 0
			|| trimmed.Contains('/')
			|| trimmed.Contains('\\')
			|| trimmed.Contains('.')) {
			// Window.Icon image URI / pack URI.
			return;
		}

		if (!Enum.TryParse<RW.Icons.IconNameEnum>(trimmed, ignoreCase: false, out _)) {
			int line = GetLineNumber(content, charIndex);
			violations.Add($"  {relPath}:{line} -> '{trimmed}' is not a valid RW.Icons.IconNameEnum member");
		}
	}

	private static int GetLineNumber(string content, int charIndex) {
		int line = 1;
		for (int i = 0; i < charIndex && i < content.Length; i++) {
			if (content[i] == '\n') {
				line++;
			}
		}
		return line;
	}

	private static void CheckEvenFontSize(string relPath, string content, int charIndex, string rawValue, List<string> violations) {
		if (!double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) {
			return;
		}
		if (value <= 0 || Math.Abs(value % 2.0) > 1e-6) {
			int line = 1;
			for (int i = 0; i < charIndex && i < content.Length; i++) {
				if (content[i] == '\n') {
					line++;
				}
			}
			violations.Add($"  {relPath}:{line} -> FontSize={rawValue}");
		}
	}

	private static bool IsExcludedBuildPath(string path) =>
		path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
		|| path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

	private static string FindRepoRoot() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate YiffBrowser.slnx from test base directory.");
	}
}
