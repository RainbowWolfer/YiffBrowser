using Xunit;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.Tests;

public sealed class GitHubReleaseUpdateTests {
	[Fact]
	public void TryParseVersion_TreatsLocalBuildSuffixAsBuildMetadata_AndOrdersSemVerProperly() {
		Assert.True(GitHubReleaseService.TryParseVersion("0.0.4-build.20261229.1328-Debug", out GitHubReleaseService.ParsedReleaseVersion localBuild));
		Assert.True(GitHubReleaseService.TryParseVersion("v0.0.4", out GitHubReleaseService.ParsedReleaseVersion sameTag));
		Assert.True(GitHubReleaseService.TryParseVersion("0.0.4.0", out GitHubReleaseService.ParsedReleaseVersion fourPart));
		Assert.False(localBuild.IsPrerelease);
		Assert.Equal(0, localBuild.CompareTo(sameTag));
		Assert.Equal(0, localBuild.CompareTo(fourPart));

		Assert.True(GitHubReleaseService.TryParseVersion("v0.1.0-beta.1", out GitHubReleaseService.ParsedReleaseVersion beta1));
		Assert.True(GitHubReleaseService.TryParseVersion("v0.1.0-beta.2", out GitHubReleaseService.ParsedReleaseVersion beta2));
		Assert.True(GitHubReleaseService.TryParseVersion("v0.1.0", out GitHubReleaseService.ParsedReleaseVersion stable010));

		Assert.True(beta1.IsPrerelease);
		Assert.True(beta2.CompareTo(beta1) > 0);
		Assert.True(stable010.CompareTo(beta2) > 0);
		Assert.True(beta1.CompareTo(localBuild) > 0);
	}

	[Fact]
	public void ParseReleasesJson_DetectsNewerStableRelease_SkipsDraftsAndPrereleases_AndSummarizesNotes() {
		const string json = """
		[
			{
				"tag_name": "v9.9.9",
				"draft": true,
				"prerelease": false,
				"html_url": "https://github.com/RainbowWolfer/YiffBrowser/releases/tag/v9.9.9",
				"body": "Draft should never be picked"
			},
			{
				"tag_name": "v0.2.0-alpha.1",
				"draft": false,
				"prerelease": true,
				"html_url": "https://github.com/RainbowWolfer/YiffBrowser/releases/tag/v0.2.0-alpha.1",
				"body": "Alpha pre-release"
			},
			{
				"tag_name": "v0.1.0",
				"draft": false,
				"prerelease": false,
				"published_at": "2026-12-28T10:00:00Z",
				"html_url": "https://github.com/RainbowWolfer/YiffBrowser/releases/tag/v0.1.0",
				"body": "<!-- comment -->\n## What's New\n- **Fast** adjacent post prefetching\n- Added [Reverse Image Search](https://github.com/RainbowWolfer/YiffBrowser)"
			}
		]
		""";

		UpdateCheckResult result = GitHubReleaseService.ParseReleasesJson(json, "0.0.4-build.20261229.1328-Debug");

		Assert.Equal(UpdateCheckOutcome.UpdateAvailable, result.Outcome);
		Assert.Equal("0.0.4", result.CurrentVersion);
		Assert.Equal("v0.1.0", result.LatestTag);
		Assert.Equal("0.1.0", result.LatestVersion);
		Assert.False(result.IsPrerelease);
		Assert.Equal("https://github.com/RainbowWolfer/YiffBrowser/releases/tag/v0.1.0", result.ReleaseUrl);
		Assert.NotNull(result.PublishedDateText);
		Assert.NotNull(result.SummaryNotes);
		Assert.Contains("What's New", result.SummaryNotes);
		Assert.Contains("Fast adjacent post prefetching", result.SummaryNotes);
		Assert.Contains("Added Reverse Image Search", result.SummaryNotes);
		Assert.DoesNotContain("<!--", result.SummaryNotes);
	}

	[Fact]
	public void ParseReleasesJson_ReportsUpToDate_WhenEqualOrAheadOrNoReleasesPublished() {
		const string sameVersionJson = """
		[
			{
				"tag_name": "v0.0.4",
				"draft": false,
				"prerelease": false,
				"html_url": "https://github.com/RainbowWolfer/YiffBrowser/releases/tag/v0.0.4"
			}
		]
		""";

		UpdateCheckResult same = GitHubReleaseService.ParseReleasesJson(sameVersionJson, "0.0.4-build.20261229.1328-Debug");
		Assert.Equal(UpdateCheckOutcome.UpToDate, same.Outcome);
		Assert.Equal("0.0.4", same.CurrentVersion);
		Assert.Null(same.SummaryNotes);

		UpdateCheckResult ahead = GitHubReleaseService.ParseReleasesJson(sameVersionJson, "0.0.5");
		Assert.Equal(UpdateCheckOutcome.UpToDate, ahead.Outcome);
		Assert.Equal("0.0.5", ahead.CurrentVersion);

		UpdateCheckResult emptyRepo = GitHubReleaseService.ParseReleasesJson("[]", "0.0.4");
		Assert.Equal(UpdateCheckOutcome.UpToDate, emptyRepo.Outcome);
		Assert.Equal("0.0.4", emptyRepo.CurrentVersion);
		Assert.Equal(AppConfig.ProjectReleasesURL, emptyRepo.ReleaseUrl);
	}

	[Fact]
	public void ParseReleasesJson_SanitizesUntrustedReleaseUrls_AndHandlesMalformedJson() {
		const string untrustedUrlJson = """
		[
			{
				"tag_name": "v0.1.0",
				"draft": false,
				"prerelease": false,
				"html_url": "https://evil.example.com/phishing"
			}
		]
		""";

		UpdateCheckResult sanitized = GitHubReleaseService.ParseReleasesJson(untrustedUrlJson, "0.0.4");
		Assert.Equal(UpdateCheckOutcome.UpdateAvailable, sanitized.Outcome);
		Assert.Equal(AppConfig.ProjectReleasesURL, sanitized.ReleaseUrl);

		UpdateCheckResult malformed = GitHubReleaseService.ParseReleasesJson("{not-json", "0.0.4");
		Assert.Equal(UpdateCheckOutcome.Failed, malformed.Outcome);
		Assert.Equal(UpdateCheckErrorKind.NetworkError, malformed.ErrorKind);
	}
}
