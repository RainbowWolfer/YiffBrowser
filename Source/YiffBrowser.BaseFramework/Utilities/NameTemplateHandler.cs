using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Utilities;

public static partial class NameTemplateHandler {

	// 忽略大小写的标签（针对文件本身的属性）
	private static readonly string[] CaseInsensitiveTags =
	[
		"id", "site", "md5", "authors",
		"rating", "score", "pool", "width", "height", "created_date"
	];

	// 严格区分大小写的标签（针对日期和时间）
	private static readonly string[] CaseSensitiveTags =
	[
		"yyyy", "yy", "MM", "dd", "HH", "hh", "mm", "ss", "fff", "tt", "t"
	];

	/// <summary>Available macros for the settings UI (angle-bracket form).</summary>
	public static IReadOnlyList<string> AvailableMacros { get; } =
	[
		"_", " - ",
		"<id>", "<site>", "<md5>", "<authors>",
		"<rating>", "<score>", "<pool>",
		"<width>", "<height>", "<created_date>",
		"<yyyy>", "<yy>", "<MM>", "<dd>",
		"<HH>", "<hh>", "<mm>", "<ss>", "<fff>", "<tt>", "<t>"
	];

	/// <summary>Common filename templates for the settings presets dropdown.</summary>
	public static IReadOnlyList<string> AvailablePresets { get; } =
	[
		"<id>",
		"<id> - <authors>",
		"<authors> - <id>",
		"<site> - <id> - <authors>",
		"<site>_<id>_<authors>",
		"<site>_<id>_<rating>_<authors>",
		"<id> - <authors> [<width>x<height>]",
		"<created_date> - <id> - <authors>",
		"<site>_<id>",
		"<id>_<md5>",
		"<yyyy>-<MM>-<dd> <id>"
	];

	/// <summary>
	/// 检查用户输入的模板是否合法
	/// </summary>
	public static bool ValidateTemplate(string template, out string errorMessage) {
		LocalizationService loc = LocalizationService.Instance;
		if (string.IsNullOrWhiteSpace(template)) {
			errorMessage = loc.GetString(LocKeys.NameTemplate_Empty);
			return false;
		}

		// 1. 严格的括号嵌套和匹配检查 (Depth Check)
		int depth = 0;
		for (int i = 0; i < template.Length; i++) {
			char c = template[i];
			if (c == '<') {
				depth++;
			} else if (c == '>') {
				depth--;
			}

			if (depth < 0) {
				errorMessage = loc.FormatNamed(LocKeys.NameTemplate_UnexpectedClosing, ("pos", i));
				return false;
			}
			if (depth > 1) {
				errorMessage = loc.FormatNamed(LocKeys.NameTemplate_NestedOpening, ("pos", i));
				return false;
			}
		}
		if (depth != 0) {
			errorMessage = loc.GetString(LocKeys.NameTemplate_MissingClosing);
			return false;
		}

		// 2. 检查是否包含未知的 Flag
		MatchCollection matches = PlaceholderRegex().Matches(template);
		foreach (Match match in matches) {
			string innerTag = match.Groups[1].Value;

			bool isValidEntityTag = CaseInsensitiveTags.Contains(innerTag, StringComparer.OrdinalIgnoreCase);
			bool isValidDateTag = CaseSensitiveTags.Contains(innerTag, StringComparer.Ordinal);

			if (!isValidEntityTag && !isValidDateTag) {
				errorMessage = loc.FormatNamed(LocKeys.NameTemplate_UnsupportedFlag, ("flag", $"<{innerTag}>"));
				return false;
			}
		}

		// 3. 必须包含防覆盖的主键
		string lowerTemplate = template.ToLower();
		if (!lowerTemplate.Contains("<id>") && !lowerTemplate.Contains("<md5>")) {
			errorMessage = loc.GetString(LocKeys.NameTemplate_MissingPrimaryId);
			return false;
		}

		// 4. Sample 试运行
		MockPost sampleData = new();
		string rawResult = GenerateRawFilename(sampleData, template);

		char[] invalidChars = Path.GetInvalidFileNameChars();
		int invalidIndex = rawResult.IndexOfAny(invalidChars);
		if (invalidIndex >= 0) {
			errorMessage = loc.FormatNamed(LocKeys.NameTemplate_InvalidChar, ("ch", rawResult[invalidIndex]));
			return false;
		}

		errorMessage = string.Empty;
		return true;
	}

	/// <summary>
	/// 提供给外层的正式生成方法
	/// </summary>
	public static string GenerateFilename(INameTemplateItem post, string template) {
		if (string.IsNullOrWhiteSpace(template)) {
			template = "<id>";
		}

		string result = GenerateRawFilename(post, template);
		result = SanitizeFilename(result);

		string safeExtension = post.Extension.TrimStart('.');
		return $"{result}.{safeExtension}";
	}

	/// <summary>Generates a sample filename for settings preview using mock post data.</summary>
	public static string GeneratePreviewFilename(string template) => GenerateFilename(new MockPost(), template);

	/// <summary>
	/// 核心替换逻辑
	/// </summary>
	private static string GenerateRawFilename(INameTemplateItem post, string template) {
		string result = template;

		string safeAuthors = SanitizeFilename(string.Join(", ", post.Authors));
		string safeMd5 = SanitizeFilename(post.Md5);
		string safeRating = SanitizeFilename(post.Rating);
		string safePool = SanitizeFilename(post.Pool);
		CultureInfo culture = CultureInfo.InvariantCulture;
		DateTime createdDate = post.CreatedAt ?? DateTime.Now;

		// 第一部分：实体属性（忽略大小写，支持 <ID> 或 <id>）
		result = result.Replace("<site>", post.Site, StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<id>", post.Id, StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<md5>", safeMd5, StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<authors>", safeAuthors, StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<rating>", safeRating, StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<score>", post.Score.ToString(culture), StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<pool>", safePool, StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<width>", Math.Max(0, post.Width).ToString(culture), StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<height>", Math.Max(0, post.Height).ToString(culture), StringComparison.OrdinalIgnoreCase);
		result = result.Replace("<created_date>", createdDate.ToString("yyyy-MM-dd", culture), StringComparison.OrdinalIgnoreCase);

		// 第二部分：日期时间（严格区分大小写，StringComparison.Ordinal）
		DateTime now = DateTime.Now;

		result = result.Replace("<yyyy>", now.ToString("yyyy", culture), StringComparison.Ordinal);
		result = result.Replace("<yy>", now.ToString("yy", culture), StringComparison.Ordinal);
		result = result.Replace("<MM>", now.ToString("MM", culture), StringComparison.Ordinal);
		result = result.Replace("<dd>", now.ToString("dd", culture), StringComparison.Ordinal);
		result = result.Replace("<HH>", now.ToString("HH", culture), StringComparison.Ordinal);
		result = result.Replace("<hh>", now.ToString("hh", culture), StringComparison.Ordinal);
		result = result.Replace("<mm>", now.ToString("mm", culture), StringComparison.Ordinal);
		result = result.Replace("<ss>", now.ToString("ss", culture), StringComparison.Ordinal);
		result = result.Replace("<fff>", now.ToString("fff", culture), StringComparison.Ordinal);

		// 新增：AM/PM 标识符
		result = result.Replace("<tt>", now.ToString("tt", culture), StringComparison.Ordinal); // 输出 AM 或 PM
		result = result.Replace("<t>", now.ToString("t", culture), StringComparison.Ordinal);   // 输出 A 或 P

		return result;
	}

	/// <summary>Replaces characters illegal in Windows file/folder names with '_'.</summary>
	public static string SanitizePathSegment(string segment) {
		if (string.IsNullOrEmpty(segment)) {
			return string.Empty;
		}

		char[] invalidChars = Path.GetInvalidFileNameChars();
		string safe = segment;

		foreach (char invalidChar in invalidChars) {
			safe = safe.Replace(invalidChar.ToString(), "_");
		}

		return safe.Trim();
	}

	private static string SanitizeFilename(string filename) => SanitizePathSegment(filename);

	private class MockPost : INameTemplateItem {
		public string Site => "e621";
		public string Id => "73312";
		public string Md5 => "8f3a2c9e1b4d7a60c5e8f1a2b3c4d5e6";
		public IEnumerable<string> Authors => ["zonkpunch", "ruaidri"];
		public string Extension => "png";
		public string Rating => "safe";
		public int Score => 245;
		public string Pool => "pool_1204";
		public int Width => 2400;
		public int Height => 1600;
		public DateTime? CreatedAt => new DateTime(2025, 6, 21, 12, 0, 0, DateTimeKind.Utc);
	}

	[GeneratedRegex(@"<([^>]*)>")]
	private static partial Regex PlaceholderRegex();
}
