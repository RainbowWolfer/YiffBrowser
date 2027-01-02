using System.IO;
using System.Text.RegularExpressions;
using YiffBrowser.FurAffinity.Models;

namespace YiffBrowser.FurAffinity.Services;

public static partial class FaPathBuilder {
	public const string DefaultGalleryFolder = "Gallery";
	public const string DefaultScrapsFolder = "Scraps";
	public const string UnknownArtistFolder = "Unknown";
	private const int MaxSegmentLength = 64;
	private const int MaxFileBaseLength = 120;

	[GeneratedRegex(@"^/(?<section>gallery|scraps)/(?<artist>[^/]+)/folder/(?<folderId>\d+)/(?<slug>[^/]+)(?:/(?<page>\d+))?/?$", RegexOptions.IgnoreCase)]
	private static partial Regex FolderPathRegex();

	[GeneratedRegex(@"^/(?<section>gallery|scraps)/(?<artist>[^/]+)(?:/(?<page>\d+))?/?$", RegexOptions.IgnoreCase)]
	private static partial Regex GalleryOrScrapsPathRegex();

	[GeneratedRegex(@"/view/(?<id>\d+)", RegexOptions.IgnoreCase)]
	private static partial Regex ViewIdRegex();

	[GeneratedRegex(@"^(?<id>\d{4,12})[_.\-\s]+", RegexOptions.Compiled)]
	private static partial Regex FileNameIdPrefixRegex();

	public static FaParsedSectionInfo ParseSectionFromUrl(string? url) {
		if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) {
			return new FaParsedSectionInfo(FaSectionKind.Unknown, string.Empty, DefaultGalleryFolder, null, 1);
		}

		string path = uri.AbsolutePath;
		Match folderMatch = FolderPathRegex().Match(path);
		if (folderMatch.Success) {
			string artist = SanitizeSegment(Uri.UnescapeDataString(folderMatch.Groups["artist"].Value), UnknownArtistFolder);
			string folderId = folderMatch.Groups["folderId"].Value;
			string slug = SanitizeSegment(Uri.UnescapeDataString(folderMatch.Groups["slug"].Value), $"Folder_{folderId}");
			int page = int.TryParse(folderMatch.Groups["page"].Value, out int parsedPage) && parsedPage > 0 ? parsedPage : 1;
			return new FaParsedSectionInfo(FaSectionKind.Folder, artist, slug, folderId, page);
		}

		Match galleryMatch = GalleryOrScrapsPathRegex().Match(path);
		if (galleryMatch.Success) {
			bool isScraps = string.Equals(galleryMatch.Groups["section"].Value, "scraps", StringComparison.OrdinalIgnoreCase);
			string artist = SanitizeSegment(Uri.UnescapeDataString(galleryMatch.Groups["artist"].Value), UnknownArtistFolder);
			int page = int.TryParse(galleryMatch.Groups["page"].Value, out int parsedPage) && parsedPage > 0 ? parsedPage : 1;
			return new FaParsedSectionInfo(
				isScraps ? FaSectionKind.Scraps : FaSectionKind.Gallery,
				artist,
				isScraps ? DefaultScrapsFolder : DefaultGalleryFolder,
				null,
				page);
		}

		return new FaParsedSectionInfo(FaSectionKind.Unknown, string.Empty, DefaultGalleryFolder, null, 1);
	}

	public static string? BuildScrapsUrl(string artist) {
		if (string.IsNullOrWhiteSpace(artist)) {
			return null;
		}
		return $"https://www.furaffinity.net/scraps/{Uri.EscapeDataString(artist.Trim())}/";
	}

	public static string ExtractSubmissionIdFromUrl(string? url) {
		if (string.IsNullOrWhiteSpace(url)) {
			return string.Empty;
		}
		Match match = ViewIdRegex().Match(url);
		return match.Success ? match.Groups["id"].Value : string.Empty;
	}

	public static string? TryExtractSubmissionIdFromFileName(string? fileName) {
		if (string.IsNullOrWhiteSpace(fileName)) {
			return null;
		}
		string stem = Path.GetFileNameWithoutExtension(fileName);
		Match match = FileNameIdPrefixRegex().Match(stem);
		if (match.Success) {
			return match.Groups["id"].Value;
		}
		if (stem.Length >= 4 && stem.Length <= 12 && stem.All(char.IsDigit)) {
			return stem;
		}
		return null;
	}

	public static string BuildRelativePath(
		FaSettingsModel settings,
		string? submissionId,
		string? artist,
		string? sectionFolderName,
		string? originalFilename,
		string? extension) {
		string cleanArtist = SanitizeSegment(artist, UnknownArtistFolder);
		string cleanSection = SanitizeSegment(sectionFolderName, DefaultGalleryFolder);
		string fileName = BuildFileName(settings.FileNameFormat, submissionId, originalFilename, extension);

		return settings.ArchiveLayout switch {
			FaArchiveLayout.ArtistAndSection => Path.Combine(cleanArtist, cleanSection, fileName),
			FaArchiveLayout.ArtistOnly => Path.Combine(cleanArtist, fileName),
			_ => fileName,
		};
	}

	public static string BuildFullPath(string downloadRoot, string relativePath) {
		string normalizedRoot = Path.GetFullPath(downloadRoot);
		string fullPath = Path.GetFullPath(Path.Combine(normalizedRoot, relativePath));
		string rootWithSep = normalizedRoot.EndsWith(Path.DirectorySeparatorChar)
			? normalizedRoot
			: normalizedRoot + Path.DirectorySeparatorChar;
		if (!fullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase)) {
			throw new InvalidOperationException("Resolved download path escapes the configured FurAffinity download folder.");
		}
		return fullPath;
	}

	public static string BuildFileName(
		FaFileNameFormat format,
		string? submissionId,
		string? originalFilename,
		string? extension) {
		string cleanId = SanitizeSegment(submissionId, "unknown");
		string cleanExt = SanitizeExtension(extension);
		string rawOrig = string.IsNullOrWhiteSpace(originalFilename) ? string.Empty : originalFilename.Trim();
		string cleanOrig = SanitizeFileStem(rawOrig, string.Empty);

		string stem = format switch {
			FaFileNameFormat.OriginalOnly when cleanOrig.Length > 0 => cleanOrig,
			FaFileNameFormat.IdOnly => cleanId,
			_ when cleanOrig.Length > 0 => $"{cleanId}_{cleanOrig}",
			_ => cleanId,
		};

		if (stem.Length > MaxFileBaseLength) {
			stem = stem[..MaxFileBaseLength].TrimEnd('.', ' ', '_');
			if (stem.Length == 0) {
				stem = cleanId;
			}
		}

		return $"{stem}.{cleanExt}";
	}

	public static string SanitizeSegment(string? raw, string fallback) {
		if (string.IsNullOrWhiteSpace(raw)) {
			return fallback;
		}

		string cleaned = ReplaceInvalidChars(raw.Trim());
		cleaned = cleaned.Replace("..", "_").Trim('.', ' ');
		if (cleaned.Length > MaxSegmentLength) {
			cleaned = cleaned[..MaxSegmentLength].TrimEnd('.', ' ');
		}
		if (cleaned.Length == 0 || IsWindowsReservedName(cleaned)) {
			return cleaned.Length == 0 ? fallback : $"{cleaned}_";
		}
		return cleaned;
	}

	private static string SanitizeFileStem(string raw, string fallback) {
		if (string.IsNullOrWhiteSpace(raw)) {
			return fallback;
		}
		string cleaned = ReplaceInvalidChars(raw.Trim()).Replace("..", "_").Trim('.', ' ');
		if (cleaned.Length == 0 || IsWindowsReservedName(cleaned)) {
			return cleaned.Length == 0 ? fallback : $"{cleaned}_";
		}
		return cleaned;
	}

	private static string SanitizeExtension(string? ext) {
		if (string.IsNullOrWhiteSpace(ext)) {
			return "jpg";
		}
		string trimmed = ext.Trim().TrimStart('.').ToLowerInvariant();
		string cleaned = ReplaceInvalidChars(trimmed);
		return cleaned.Length == 0 ? "jpg" : cleaned;
	}

	private static string ReplaceInvalidChars(string input) {
		char[] invalid = Path.GetInvalidFileNameChars();
		char[] buffer = input.ToCharArray();
		for (int i = 0; i < buffer.Length; i++) {
			char c = buffer[i];
			if (c is '/' or '\\' || Array.IndexOf(invalid, c) >= 0) {
				buffer[i] = '_';
			}
		}
		return new string(buffer);
	}

	private static bool IsWindowsReservedName(string name) {
		string upper = name.ToUpperInvariant();
		return upper is "CON" or "PRN" or "AUX" or "NUL"
			or "COM1" or "COM2" or "COM3" or "COM4" or "COM5" or "COM6" or "COM7" or "COM8" or "COM9"
			or "LPT1" or "LPT2" or "LPT3" or "LPT4" or "LPT5" or "LPT6" or "LPT7" or "LPT8" or "LPT9";
	}
}
