using Newtonsoft.Json.Linq;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using YiffBrowser.BaseFramework.Helpers;

namespace YiffBrowser.BaseFramework.Services;

public enum UpdateCheckOutcome {
	UpToDate = 0,
	UpdateAvailable = 1,
	Failed = 2,
}

public enum UpdateCheckErrorKind {
	None = 0,
	RateLimited = 1,
	Timeout = 2,
	HttpError = 3,
	NetworkError = 4,
}

public sealed record UpdateCheckResult(
	UpdateCheckOutcome Outcome,
	string CurrentVersion,
	string? LatestTag = null,
	string? LatestVersion = null,
	string ReleaseUrl = AppConfig.ProjectReleasesURL,
	string? PublishedDateText = null,
	string? SummaryNotes = null,
	bool IsPrerelease = false,
	UpdateCheckErrorKind ErrorKind = UpdateCheckErrorKind.None,
	int HttpStatusCode = 0
) {
	public DateTime CheckedAtLocal { get; init; } = DateTime.Now;
}

public static partial class GitHubReleaseService {
	public const string ReleasesApiUrl = "https://api.github.com/repos/RainbowWolfer/YiffBrowser/releases?per_page=10";
	private const string AllowedReleaseUrlPrefix = "https://github.com/RainbowWolfer/YiffBrowser/";
	private const int MaxSummaryChars = 180;
	private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(12);

	public static UpdateCheckResult? LastResult { get; private set; }

	[GeneratedRegex(@"(?:^|[^0-9])v?(?<core>\d+\.\d+(?:\.\d+){0,2})(?:-(?<pre>[0-9A-Za-z.-]+))?", RegexOptions.IgnoreCase)]
	private static partial Regex SemVerRegex();

	[GeneratedRegex(@"<!--[\s\S]*?-->")]
	private static partial Regex HtmlCommentRegex();

	[GeneratedRegex(@"\[(?<label>[^\]]+)\]\([^)]+\)")]
	private static partial Regex MarkdownLinkRegex();

	public readonly record struct ParsedReleaseVersion(
		int Major,
		int Minor,
		int Patch,
		int Revision,
		string? Prerelease
	) : IComparable<ParsedReleaseVersion> {
		public bool IsPrerelease => !string.IsNullOrEmpty(Prerelease);

		public string ToDisplayVersion() => Revision > 0
			? $"{Major}.{Minor}.{Patch}.{Revision}"
			: $"{Major}.{Minor}.{Patch}";

		public int CompareTo(ParsedReleaseVersion other) {
			int cmp = Major.CompareTo(other.Major);
			if (cmp != 0) {
				return cmp;
			}
			cmp = Minor.CompareTo(other.Minor);
			if (cmp != 0) {
				return cmp;
			}
			cmp = Patch.CompareTo(other.Patch);
			if (cmp != 0) {
				return cmp;
			}
			cmp = Revision.CompareTo(other.Revision);
			if (cmp != 0) {
				return cmp;
			}

			// A stable release outranks a true pre-release of the same numeric core.
			if (!IsPrerelease && !other.IsPrerelease) {
				return 0;
			}
			if (!IsPrerelease) {
				return 1;
			}
			if (!other.IsPrerelease) {
				return -1;
			}

			return ComparePrereleaseIdentifiers(Prerelease!, other.Prerelease!);
		}

		private static int ComparePrereleaseIdentifiers(string left, string right) {
			string[] leftParts = left.Split('.', StringSplitOptions.RemoveEmptyEntries);
			string[] rightParts = right.Split('.', StringSplitOptions.RemoveEmptyEntries);
			int count = Math.Min(leftParts.Length, rightParts.Length);
			for (int i = 0; i < count; i++) {
				bool leftIsNum = int.TryParse(leftParts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int leftNum);
				bool rightIsNum = int.TryParse(rightParts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int rightNum);
				if (leftIsNum && rightIsNum) {
					int numCmp = leftNum.CompareTo(rightNum);
					if (numCmp != 0) {
						return numCmp;
					}
				} else if (leftIsNum != rightIsNum) {
					// Per SemVer 2.0, numeric identifiers have lower precedence than alphanumeric ones.
					return leftIsNum ? -1 : 1;
				} else {
					int strCmp = string.Compare(leftParts[i], rightParts[i], StringComparison.OrdinalIgnoreCase);
					if (strCmp != 0) {
						return strCmp;
					}
				}
			}
			return leftParts.Length.CompareTo(rightParts.Length);
		}
	}

	public static bool TryParseVersion(string? raw, out ParsedReleaseVersion parsed) {
		parsed = default;
		if (string.IsNullOrWhiteSpace(raw)) {
			return false;
		}

		string cleaned = raw.Trim();
		int plusIdx = cleaned.IndexOf('+');
		if (plusIdx >= 0) {
			cleaned = cleaned[..plusIdx];
		}

		Match match = SemVerRegex().Match(cleaned);
		if (!match.Success) {
			return false;
		}

		string[] parts = match.Groups["core"].Value.Split('.');
		if (parts.Length < 2
			|| !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major)
			|| !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minor)) {
			return false;
		}

		int patch = parts.Length >= 3 && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int p) ? p : 0;
		int revision = parts.Length >= 4 && int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int r) ? r : 0;

		string? pre = match.Groups["pre"].Success ? match.Groups["pre"].Value.Trim() : null;
		// Local InformationalVersion uses "-build.yyyyMMdd.HHmm-Debug/Release" as build metadata, not a pre-release lower than the base version.
		if (!string.IsNullOrEmpty(pre)
			&& (pre.StartsWith("build.", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(pre, "debug", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(pre, "release", StringComparison.OrdinalIgnoreCase))) {
			pre = null;
		}

		parsed = new ParsedReleaseVersion(major, minor, patch, revision, string.IsNullOrEmpty(pre) ? null : pre);
		return true;
	}

	public static string NormalizeDisplayVersion(string? raw) =>
		TryParseVersion(raw, out ParsedReleaseVersion parsed)
			? parsed.ToDisplayVersion()
			: (string.IsNullOrWhiteSpace(raw) ? "0.0.0" : raw.Trim().TrimStart('v', 'V'));

	public static async Task<UpdateCheckResult> CheckForUpdatesAsync(
		string? currentVersionText,
		AppSettingsModel? proxySettingsOverride = null,
		CancellationToken cancellationToken = default
	) {
		string normalizedCurrent = NormalizeDisplayVersion(currentVersionText);
		using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeoutCts.CancelAfter(RequestTimeout);

		AppSettingsModel? effectiveModel = proxySettingsOverride;
		if (effectiveModel == null) {
			try {
				effectiveModel = AppSettingsService.Instance?.Model;
			} catch {
			}
		}

		using SocketsHttpHandler handler = new() {
			AutomaticDecompression = DecompressionMethods.All,
			ConnectTimeout = TimeSpan.FromSeconds(10),
			UseCookies = false,
		};
		if (effectiveModel != null) {
			ProxySettingsHelper.Configure(handler, effectiveModel);
		}

		using HttpClient client = new(handler) {
			Timeout = RequestTimeout,
		};

		using HttpRequestMessage request = new(HttpMethod.Get, ReleasesApiUrl);
		request.Headers.UserAgent.ParseAdd(NetCode.UserAgent);
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
		request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

		UpdateCheckResult result;
		try {
			NetworkTrafficService.Instance.RecordRequest(TrafficCategory.Api, request.RequestUri);
			using IDisposable transferLease = NetworkTrafficService.Instance.TrackActiveTransfer();
			using HttpResponseMessage response = await client.SendAsync(request, timeoutCts.Token).ConfigureAwait(false);
			string body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
			long bytes = response.Content.Headers.ContentLength ?? Encoding.UTF8.GetByteCount(body);
			if (bytes > 0) {
				NetworkTrafficService.Instance.RecordDownloadBytes(TrafficCategory.Api, request.RequestUri, bytes);
			}

			if (response.IsSuccessStatusCode) {
				result = ParseReleasesJson(body, currentVersionText);
			} else if (IsRateLimitedResponse(response, body)) {
				result = new UpdateCheckResult(
					UpdateCheckOutcome.Failed,
					normalizedCurrent,
					ErrorKind: UpdateCheckErrorKind.RateLimited,
					HttpStatusCode: (int)response.StatusCode);
			} else {
				result = new UpdateCheckResult(
					UpdateCheckOutcome.Failed,
					normalizedCurrent,
					ErrorKind: UpdateCheckErrorKind.HttpError,
					HttpStatusCode: (int)response.StatusCode);
			}
		} catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
			throw;
		} catch (OperationCanceledException) {
			result = new UpdateCheckResult(
				UpdateCheckOutcome.Failed,
				normalizedCurrent,
				ErrorKind: UpdateCheckErrorKind.Timeout);
		} catch (TimeoutException) {
			result = new UpdateCheckResult(
				UpdateCheckOutcome.Failed,
				normalizedCurrent,
				ErrorKind: UpdateCheckErrorKind.Timeout);
		} catch {
			result = new UpdateCheckResult(
				UpdateCheckOutcome.Failed,
				normalizedCurrent,
				ErrorKind: UpdateCheckErrorKind.NetworkError);
		}

		LastResult = result;
		return result;
	}

	public static UpdateCheckResult ParseReleasesJson(string? json, string? currentVersionText) {
		string normalizedCurrent = NormalizeDisplayVersion(currentVersionText);
		if (!TryParseVersion(currentVersionText, out ParsedReleaseVersion currentParsed)) {
			currentParsed = new ParsedReleaseVersion(0, 0, 0, 0, null);
		}

		if (string.IsNullOrWhiteSpace(json)) {
			return new UpdateCheckResult(
				UpdateCheckOutcome.Failed,
				normalizedCurrent,
				ErrorKind: UpdateCheckErrorKind.NetworkError);
		}

		JToken root;
		try {
			root = JToken.Parse(json);
		} catch {
			return new UpdateCheckResult(
				UpdateCheckOutcome.Failed,
				normalizedCurrent,
				ErrorKind: UpdateCheckErrorKind.NetworkError);
		}

		List<JObject> releaseObjects = root switch {
			JArray arr => [.. arr.OfType<JObject>()],
			JObject obj => [obj],
			_ => [],
		};

		ReleaseCandidate? bestStable = null;
		ReleaseCandidate? bestPrerelease = null;

		foreach (JObject obj in releaseObjects) {
			if (obj.Value<bool?>("draft") == true) {
				continue;
			}

			string? tagName = obj.Value<string>("tag_name")?.Trim();
			string? releaseName = obj.Value<string>("name")?.Trim();
			string? versionSource = !string.IsNullOrWhiteSpace(tagName) ? tagName : releaseName;
			if (!TryParseVersion(versionSource, out ParsedReleaseVersion candidateVersion)
				&& !TryParseVersion(releaseName, out candidateVersion)) {
				continue;
			}

			bool isPrerelease = obj.Value<bool?>("prerelease") == true || candidateVersion.IsPrerelease;
			string safeUrl = SanitizeReleaseUrl(obj.Value<string>("html_url"));
			string? publishedDate = FormatPublishedDate(obj.Value<string>("published_at"));
			string? notes = SummarizeReleaseNotes(obj.Value<string>("body"));
			string displayTag = !string.IsNullOrWhiteSpace(tagName) ? tagName : $"v{candidateVersion.ToDisplayVersion()}";

			ReleaseCandidate candidate = new(
				displayTag,
				candidateVersion,
				safeUrl,
				publishedDate,
				notes,
				isPrerelease);

			if (!isPrerelease) {
				if (bestStable == null || candidate.Version.CompareTo(bestStable.Value.Version) > 0) {
					bestStable = candidate;
				}
			} else {
				if (bestPrerelease == null || candidate.Version.CompareTo(bestPrerelease.Value.Version) > 0) {
					bestPrerelease = candidate;
				}
			}
		}

		ReleaseCandidate? chosen = bestStable ?? bestPrerelease;
		if (chosen == null) {
			return new UpdateCheckResult(
				UpdateCheckOutcome.UpToDate,
				normalizedCurrent);
		}

		ReleaseCandidate selected = chosen.Value;
		bool hasNewer = selected.Version.CompareTo(currentParsed) > 0;
		return new UpdateCheckResult(
			hasNewer ? UpdateCheckOutcome.UpdateAvailable : UpdateCheckOutcome.UpToDate,
			normalizedCurrent,
			LatestTag: selected.Tag,
			LatestVersion: selected.Version.ToDisplayVersion(),
			ReleaseUrl: selected.ReleaseUrl,
			PublishedDateText: selected.PublishedDate,
			SummaryNotes: hasNewer ? selected.SummaryNotes : null,
			IsPrerelease: selected.IsPrerelease);
	}

	public static string? SummarizeReleaseNotes(string? rawBody) {
		if (string.IsNullOrWhiteSpace(rawBody)) {
			return null;
		}

		string cleaned = HtmlCommentRegex().Replace(rawBody, " ");
		cleaned = MarkdownLinkRegex().Replace(cleaned, "${label}");

		List<string> segments = [];
		foreach (string rawLine in cleaned.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)) {
			string line = rawLine.Trim();
			if (line.Length == 0) {
				continue;
			}
			// Skip pure horizontal rules or markdown image lines
			if (line.StartsWith("![", StringComparison.Ordinal) || line.All(c => c is '-' or '*' or '_')) {
				continue;
			}
			while (line.Length > 0 && line[0] is '#' or '-' or '*' or '>' or ' ') {
				line = line[1..].TrimStart();
			}
			line = line.Replace("**", string.Empty, StringComparison.Ordinal)
				.Replace("__", string.Empty, StringComparison.Ordinal)
				.Replace("`", string.Empty, StringComparison.Ordinal)
				.Trim();
			if (line.Length > 0) {
				segments.Add(line);
				if (segments.Count >= 3) {
					break;
				}
			}
		}

		if (segments.Count == 0) {
			return null;
		}

		string joined = string.Join(" · ", segments);
		if (joined.Length > MaxSummaryChars) {
			joined = $"{joined[..MaxSummaryChars].TrimEnd()}…";
		}
		return joined;
	}

	private static string SanitizeReleaseUrl(string? rawUrl) {
		if (!string.IsNullOrWhiteSpace(rawUrl)
			&& Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out Uri? uri)
			&& string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
			&& uri.AbsoluteUri.StartsWith(AllowedReleaseUrlPrefix, StringComparison.OrdinalIgnoreCase)) {
			return uri.AbsoluteUri;
		}
		return AppConfig.ProjectReleasesURL;
	}

	private static string? FormatPublishedDate(string? rawDate) {
		if (string.IsNullOrWhiteSpace(rawDate)) {
			return null;
		}
		if (DateTimeOffset.TryParse(rawDate, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset dto)) {
			return dto.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
		}
		return null;
	}

	private static bool IsRateLimitedResponse(HttpResponseMessage response, string? body) {
		if (response.StatusCode == HttpStatusCode.TooManyRequests) {
			return true;
		}
		if (response.StatusCode != HttpStatusCode.Forbidden) {
			return false;
		}
		if (response.Headers.TryGetValues("X-RateLimit-Remaining", out IEnumerable<string>? values)
			&& values.Any(v => string.Equals(v.Trim(), "0", StringComparison.Ordinal))) {
			return true;
		}
		return !string.IsNullOrWhiteSpace(body)
			&& body.Contains("rate limit", StringComparison.OrdinalIgnoreCase);
	}

	private readonly record struct ReleaseCandidate(
		string Tag,
		ParsedReleaseVersion Version,
		string ReleaseUrl,
		string? PublishedDate,
		string? SummaryNotes,
		bool IsPrerelease
	);
}
