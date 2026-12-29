using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.DText;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.E621.Views;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

public enum PasteQuickOpenKind {
	Unrecognized,
	RetiredSite,
	Post,
	Pool,
	Set,
	TagSearch,
}

public sealed record PasteQuickOpenTarget(
	PasteQuickOpenKind Kind,
	ModuleType ModuleType,
	int TargetId = 0,
	IReadOnlyList<string>? Tags = null
) {
	public bool IsRecognized => Kind is PasteQuickOpenKind.Post
		or PasteQuickOpenKind.Pool
		or PasteQuickOpenKind.Set
		or PasteQuickOpenKind.TagSearch;
}

public static partial class PasteQuickOpenHelper {
	private const int MaxClipboardScanLength = 4096;
	private const int MaxShorthandLength = 256;

	[GeneratedRegex(@"https?://[^\s<>""'\]]+", RegexOptions.IgnoreCase)]
	private static partial Regex HttpUrlCandidateRegex();

	[GeneratedRegex(@"^(?<prefix>/(?:posts|post/show|pools|post_sets)/\d+)\.json(?<rest>(?:[?#].*)?)$", RegexOptions.IgnoreCase)]
	private static partial Regex ApiJsonEntityPathRegex();

	[GeneratedRegex(@"/data/(?:sample/|preview/)?(?:[0-9a-f]{2}/[0-9a-f]{2}/)?(?<md5>[0-9a-f]{32})(?:[_.-][a-z0-9]+)*\.[a-z0-9]{2,5}(?:$|[?#])", RegexOptions.IgnoreCase)]
	private static partial Regex CdnMediaMd5PathRegex();

	[GeneratedRegex(@"^pool(?:\s*#|\s*:\s*|\s+)(?<id>\d{1,10})$", RegexOptions.IgnoreCase)]
	private static partial Regex PoolShorthandRegex();

	[GeneratedRegex(@"^(?:post_)?set(?:\s*#|\s*:\s*|\s+)(?<id>\d{1,10})$", RegexOptions.IgnoreCase)]
	private static partial Regex SetShorthandRegex();

	[GeneratedRegex(@"^(?:#|post\s*#|post\s*:\s*|post\s+|id\s*:\s*)(?<id>\d{1,10})$", RegexOptions.IgnoreCase)]
	private static partial Regex PostShorthandRegex();

	[GeneratedRegex(@"^(?<id>\d{1,10})$")]
	private static partial Regex BarePostIdRegex();

	[GeneratedRegex(@"^(?:md5\s*:\s*)?(?<md5>[0-9a-f]{32})$", RegexOptions.IgnoreCase)]
	private static partial Regex Md5ShorthandRegex();

	public static PasteQuickOpenTarget Parse(string? rawText, ModuleType defaultModule) {
		if (string.IsNullOrWhiteSpace(rawText)) {
			return new PasteQuickOpenTarget(PasteQuickOpenKind.Unrecognized, defaultModule);
		}

		string sample = rawText.Length > MaxClipboardScanLength ? rawText[..MaxClipboardScanLength] : rawText;
		bool sawRetiredSite = false;

		foreach (Match match in HttpUrlCandidateRegex().Matches(sample)) {
			string candidate = TrimTrailingPunctuation(match.Value);
			if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri)) {
				continue;
			}

			if (!TryResolveHostModule(uri.Host, out ModuleType hostModule)) {
				continue;
			}

			if (hostModule.IsRetired()) {
				sawRetiredSite = true;
				continue;
			}

			if (TryClassifySitePathAndQuery(uri.PathAndQuery, hostModule, out PasteQuickOpenTarget? urlTarget) && urlTarget != null) {
				return urlTarget;
			}
		}

		if (sawRetiredSite) {
			return new PasteQuickOpenTarget(PasteQuickOpenKind.RetiredSite, ModuleType.E6AI);
		}

		string trimmed = sample.Trim();
		if (trimmed.Length == 0 || trimmed.Length > MaxShorthandLength || trimmed.Contains('\n') || trimmed.Contains('\r')) {
			return new PasteQuickOpenTarget(PasteQuickOpenKind.Unrecognized, defaultModule);
		}

		if (trimmed.StartsWith('/')) {
			if (TryClassifySitePathAndQuery(trimmed, defaultModule, out PasteQuickOpenTarget? relTarget) && relTarget != null) {
				return relTarget;
			}
			return new PasteQuickOpenTarget(PasteQuickOpenKind.Unrecognized, defaultModule);
		}

		Match poolMatch = PoolShorthandRegex().Match(trimmed);
		if (poolMatch.Success && int.TryParse(poolMatch.Groups["id"].Value, out int poolId) && poolId > 0) {
			return new PasteQuickOpenTarget(PasteQuickOpenKind.Pool, defaultModule, TargetId: poolId);
		}

		Match setMatch = SetShorthandRegex().Match(trimmed);
		if (setMatch.Success && int.TryParse(setMatch.Groups["id"].Value, out int setId) && setId > 0) {
			return new PasteQuickOpenTarget(PasteQuickOpenKind.Set, defaultModule, TargetId: setId);
		}

		Match postMatch = PostShorthandRegex().Match(trimmed);
		if (postMatch.Success && int.TryParse(postMatch.Groups["id"].Value, out int postId) && postId > 0) {
			return new PasteQuickOpenTarget(PasteQuickOpenKind.Post, defaultModule, TargetId: postId);
		}

		Match bareIdMatch = BarePostIdRegex().Match(trimmed);
		if (bareIdMatch.Success && int.TryParse(bareIdMatch.Groups["id"].Value, out int bareId) && bareId > 0) {
			return new PasteQuickOpenTarget(PasteQuickOpenKind.Post, defaultModule, TargetId: bareId);
		}

		Match md5Match = Md5ShorthandRegex().Match(trimmed);
		if (md5Match.Success) {
			string md5 = md5Match.Groups["md5"].Value.ToLowerInvariant();
			return new PasteQuickOpenTarget(PasteQuickOpenKind.TagSearch, defaultModule, Tags: [$"md5:{md5}"]);
		}

		return new PasteQuickOpenTarget(PasteQuickOpenKind.Unrecognized, defaultModule);
	}

	internal static bool ExecuteFromClipboard(E621MainViewModel currentVm) {
		ArgumentNullException.ThrowIfNull(currentVm);
		string? text = TryReadClipboardText();
		return ExecuteText(currentVm, text);
	}

	internal static bool ExecuteText(E621MainViewModel currentVm, string? clipboardText) {
		ArgumentNullException.ThrowIfNull(currentVm);

		LocalizationService loc = LocalizationService.Instance;
		if (string.IsNullOrWhiteSpace(clipboardText)) {
			currentVm.ShowToast(loc.GetString(LocKeys.E621_Tabs_PasteEmptyToast));
			return false;
		}

		ModuleType currentModule = currentVm.ViewParameter?.ModuleType ?? ModuleType.E621;
		PasteQuickOpenTarget target = Parse(clipboardText, currentModule);

		if (target.Kind == PasteQuickOpenKind.RetiredSite) {
			currentVm.ShowToast(loc.GetString(LocKeys.E621_Tabs_PasteRetiredSiteToast));
			return false;
		}

		if (!target.IsRecognized) {
			currentVm.ShowToast(loc.GetString(LocKeys.E621_Tabs_PasteUnrecognizedToast));
			return false;
		}

		if (currentVm.SearchPopupService?.Object is { IsOpen: true } searchPopup) {
			searchPopup.Hide();
		}
		if (currentVm.IsEditTabTagsPopupOpen) {
			currentVm.CloseEditTabTagsPopup();
		}

		E621MainViewModel targetVm = currentVm;
		if (currentVm.ViewParameter != null
			&& target.ModuleType != currentVm.ViewParameter.ModuleType
			&& !target.ModuleType.IsRetired()) {
			currentVm.ViewParameter.ModuleNavigationActions?.ShowModule?.Invoke(target.ModuleType);
			if (E621MainWindow.TryGetOpenMainViewModel(target.ModuleType) is { } switchedVm) {
				targetVm = switchedVm;
			}
		}

		targetVm.EnsureTabsRestoredForNavigation();

		ModuleType openedModule = targetVm.ViewParameter?.ModuleType ?? target.ModuleType;
		string siteName = openedModule.GetDisplayName();

		switch (target.Kind) {
			case PasteQuickOpenKind.Post when target.TargetId > 0:
				targetVm.OpenPostByIdTab(target.TargetId, activate: true);
				targetVm.ShowToast(loc.Format(LocKeys.E621_Tabs_PasteOpenedPostToast, siteName, target.TargetId));
				return true;
			case PasteQuickOpenKind.Pool when target.TargetId > 0:
				targetVm.OpenPoolTab(target.TargetId, activate: true);
				targetVm.ShowToast(loc.Format(LocKeys.E621_Tabs_PasteOpenedPoolToast, siteName, target.TargetId));
				return true;
			case PasteQuickOpenKind.Set when target.TargetId > 0:
				targetVm.OpenSetTab(target.TargetId, activate: true);
				targetVm.ShowToast(loc.Format(LocKeys.E621_Tabs_PasteOpenedSetToast, siteName, target.TargetId));
				return true;
			case PasteQuickOpenKind.TagSearch when target.Tags is { Count: > 0 }:
				targetVm.OpenSearchTab(target.Tags, activate: true);
				targetVm.ShowToast(loc.Format(LocKeys.E621_Tabs_PasteOpenedSearchToast, siteName, string.Join(' ', target.Tags)));
				return true;
			default:
				return false;
		}
	}

	private static string? TryReadClipboardText() {
		for (int attempt = 0; attempt < 2; attempt++) {
			try {
				return Clipboard.ContainsText() ? Clipboard.GetText() : null;
			} catch (ExternalException) when (attempt == 0) {
				Thread.Sleep(15);
			} catch {
				return null;
			}
		}
		return null;
	}

	private static bool TryResolveHostModule(string host, out ModuleType moduleType) {
		string normalized = host.Trim().TrimEnd('.').ToLowerInvariant();
		if (normalized.StartsWith("www.", StringComparison.Ordinal)) {
			normalized = normalized[4..];
		}

		if (normalized is "e621.net" or "static1.e621.net") {
			moduleType = ModuleType.E621;
			return true;
		}
		if (normalized is "e926.net" or "static1.e926.net") {
			moduleType = ModuleType.E926;
			return true;
		}
		if (normalized is "floofgens.net" or "static1.floofgens.net" or "cdn.floofgens.net") {
			moduleType = ModuleType.Floofgens;
			return true;
		}
		if (normalized is "blep.art" or "cdn.blep.art" or "static1.blep.art") {
			moduleType = ModuleType.BlepArt;
			return true;
		}
		if (normalized is "e6ai.net" or "static1.e6ai.net") {
			moduleType = ModuleType.E6AI;
			return true;
		}

		moduleType = default;
		return false;
	}

	private static bool TryClassifySitePathAndQuery(string pathAndQuery, ModuleType moduleType, out PasteQuickOpenTarget? target) {
		target = null;
		if (string.IsNullOrWhiteSpace(pathAndQuery)) {
			return false;
		}

		string normalizedPathAndQuery = pathAndQuery;
		Match apiJsonMatch = ApiJsonEntityPathRegex().Match(normalizedPathAndQuery);
		if (apiJsonMatch.Success) {
			normalizedPathAndQuery = $"{apiJsonMatch.Groups["prefix"].Value}{apiJsonMatch.Groups["rest"].Value}";
		}

		DTextLinkTarget classified = DTextUrlClassifier.ClassifyUrl(normalizedPathAndQuery);
		switch (classified.Kind) {
			case DTextLinkKind.Post when classified.TargetId > 0:
				target = new PasteQuickOpenTarget(PasteQuickOpenKind.Post, moduleType, TargetId: classified.TargetId);
				return true;
			case DTextLinkKind.Pool when classified.TargetId > 0:
				target = new PasteQuickOpenTarget(PasteQuickOpenKind.Pool, moduleType, TargetId: classified.TargetId);
				return true;
			case DTextLinkKind.Set when classified.TargetId > 0:
				target = new PasteQuickOpenTarget(PasteQuickOpenKind.Set, moduleType, TargetId: classified.TargetId);
				return true;
			case DTextLinkKind.Wiki or DTextLinkKind.TagSearch when classified.Tags is { Count: > 0 }:
				target = new PasteQuickOpenTarget(PasteQuickOpenKind.TagSearch, moduleType, Tags: classified.Tags);
				return true;
		}

		// Root query tag search: https://e621.net/?tags=wolf+solo or /posts.json?tags=wolf
		if (TryExtractRootOrJsonTagsQuery(normalizedPathAndQuery, out string[]? rootTags) && rootTags is { Length: > 0 }) {
			target = new PasteQuickOpenTarget(PasteQuickOpenKind.TagSearch, moduleType, Tags: rootTags);
			return true;
		}

		// Direct CDN media URL containing 32-char MD5 hash
		Match cdnMatch = CdnMediaMd5PathRegex().Match(normalizedPathAndQuery);
		if (cdnMatch.Success) {
			string md5 = cdnMatch.Groups["md5"].Value.ToLowerInvariant();
			target = new PasteQuickOpenTarget(PasteQuickOpenKind.TagSearch, moduleType, Tags: [$"md5:{md5}"]);
			return true;
		}

		return false;
	}

	private static bool TryExtractRootOrJsonTagsQuery(string pathAndQuery, out string[]? tags) {
		tags = null;
		string working = pathAndQuery;
		int hashIdx = working.IndexOf('#');
		if (hashIdx >= 0) {
			working = working[..hashIdx];
		}

		int queryIdx = working.IndexOf('?');
		if (queryIdx < 0) {
			return false;
		}

		string path = working[..queryIdx];
		if (!string.Equals(path, "/", StringComparison.Ordinal)
			&& !string.Equals(path, "/posts.json", StringComparison.OrdinalIgnoreCase)) {
			return false;
		}

		string query = working[(queryIdx + 1)..];
		foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries)) {
			int eqIdx = pair.IndexOf('=');
			string key = eqIdx >= 0 ? pair[..eqIdx] : pair;
			if (!string.Equals(key, "tags", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}

			string rawValue = eqIdx >= 0 ? pair[(eqIdx + 1)..] : string.Empty;
			string decoded = Uri.UnescapeDataString(rawValue.Replace('+', ' '));
			string[] split = decoded.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			if (split.Length > 0) {
				tags = split;
				return true;
			}
		}

		return false;
	}

	private static string TrimTrailingPunctuation(string candidate) {
		int end = candidate.Length;
		while (end > 0) {
			char ch = candidate[end - 1];
			if (ch is '.' or ',' or ';' or ':' or '!' or '?' or '}' or '>') {
				end--;
				continue;
			}
			if (ch == ')') {
				int openCount = 0;
				int closeCount = 0;
				for (int i = 0; i < end; i++) {
					if (candidate[i] == '(') {
						openCount++;
					} else if (candidate[i] == ')') {
						closeCount++;
					}
				}
				if (closeCount > openCount) {
					end--;
					continue;
				}
			}
			break;
		}
		return end == candidate.Length ? candidate : candidate[..end];
	}
}
