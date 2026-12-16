using System.Net;
using Xunit;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Tests;

public class SiteMaintenanceTests {
	private const string LiveE621MaintenanceJson =
		"""{"success":false,"code":"maintenance","message":"The site is temporarily unavailable. Please try again in a minute."}""";

	private const string LiveE621MaintenanceHtml = """
		<!doctype html>
		<html lang="en">
		  <head>
		    <title>e621 - Maintenance</title>
		  </head>
		  <body>
		    <div class="mt-wrapper">
		      <div class="mt-container">
		        <h4>Down for Maintenance</h4>
		        <p>We are experiencing technical issues with our servers.</p>
		      </div>
		    </div>
		  </body>
		</html>
		""";

	[Fact]
	public void ClassifyHttpFailure_recognizes_live_e621_json_maintenance_payload() {
		NetCode.HttpFailureClassification result = NetCode.ClassifyHttpFailure(
			HttpStatusCode.ServiceUnavailable,
			LiveE621MaintenanceJson,
			retryAfterHeaderSeconds: 60);

		Assert.Equal(HttpFailureKind.Maintenance, result.Kind);
		Assert.Equal("The site is temporarily unavailable. Please try again in a minute.", result.ServerMessage);
		Assert.Equal(60, result.RetryAfterSeconds);
		Assert.Contains("Down for maintenance", result.HelperText);
	}

	[Fact]
	public void ClassifyHttpFailure_recognizes_html_maintenance_page_and_defaults_retry_to_60s() {
		Assert.True(NetCode.IsHtmlMaintenancePage(LiveE621MaintenanceHtml));

		NetCode.HttpFailureClassification result = NetCode.ClassifyHttpFailure(
			HttpStatusCode.ServiceUnavailable,
			LiveE621MaintenanceHtml,
			retryAfterHeaderSeconds: null);

		Assert.Equal(HttpFailureKind.Maintenance, result.Kind);
		Assert.Equal(60, result.RetryAfterSeconds);
		Assert.NotNull(result.ServerMessage);
	}

	[Fact]
	public void IsHtmlMaintenancePage_never_false_positives_on_json_mentioning_maintenance() {
		const string postOrWikiJson = """{"posts":[{"id":1,"description":"<title>e621 - Maintenance</title> Down for Maintenance mt-container"}]}""";
		Assert.False(NetCode.IsHtmlMaintenancePage(postOrWikiJson));
	}

	[Fact]
	public void ClassifyHttpFailure_distinguishes_rate_limit_cloudflare_and_origin_outage() {
		NetCode.HttpFailureClassification rateLimited = NetCode.ClassifyHttpFailure(
			HttpStatusCode.ServiceUnavailable,
			"""{"success":false,"message":"Throttled"}""",
			retryAfterHeaderSeconds: 5);
		Assert.Equal(HttpFailureKind.RateLimited, rateLimited.Kind);

		NetCode.HttpFailureClassification cfChallenge = NetCode.ClassifyHttpFailure(
			HttpStatusCode.Forbidden,
			"<!DOCTYPE html><html><head><title>Just a moment...</title></head><body></body></html>");
		Assert.Equal(HttpFailureKind.CloudflareChallenge, cfChallenge.Kind);

		NetCode.HttpFailureClassification badGateway = NetCode.ClassifyHttpFailure(
			HttpStatusCode.BadGateway,
			"<html>502 Bad Gateway</html>");
		Assert.Equal(HttpFailureKind.ServerOutage, badGateway.Kind);

		NetCode.HttpFailureClassification cf522 = NetCode.ClassifyHttpFailure(
			(HttpStatusCode)522,
			"Connection timed out");
		Assert.Equal(HttpFailureKind.ServerOutage, cf522.Kind);
	}

	[Fact]
	public void HttpResult_EnsureSuccess_preserves_maintenance_metadata_on_ApiRequestException() {
		HttpResult<string> result = new(
			Result: HttpResultType.Error,
			StatusCode: HttpStatusCode.ServiceUnavailable,
			Content: LiveE621MaintenanceJson,
			Time: 120,
			StartTime: DateTime.Now,
			Helper: "Down for maintenance — The site is temporarily unavailable. Please try again in a minute.",
			FailureKind: HttpFailureKind.Maintenance,
			ServerMessage: "The site is temporarily unavailable. Please try again in a minute.",
			RetryAfterSeconds: 60);

		Assert.True(result.IsMaintenance);

		ApiRequestException ex = Assert.Throws<ApiRequestException>(() => result.EnsureSuccess());
		Assert.True(ex.IsMaintenance);
		Assert.True(ex.IsServerSideOutage);
		Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
		Assert.Equal("The site is temporarily unavailable. Please try again in a minute.", ex.ServerMessage);
		Assert.Equal(60, ex.RetryAfterSeconds);
	}

	[Fact]
	public void LoadingStatus_ErrorClose_extracts_maintenance_state_and_resets_on_Initialize_or_Done() {
		LoadingStatus status = new();
		status.Initialize();
		Assert.False(status.IsMaintenance);
		Assert.False(status.IsServerOutage);
		Assert.True(status.IsGenericError);

		ApiRequestException maintenanceEx = new(
			"Down for maintenance",
			HttpStatusCode.ServiceUnavailable,
			HttpFailureKind.Maintenance,
			"The site is temporarily unavailable. Please try again in a minute.",
			60);

		status.ErrorClose(maintenanceEx);
		Assert.False(status.ShowLoading);
		Assert.True(status.IsMaintenance);
		Assert.True(status.IsServerOutage);
		Assert.False(status.IsGenericError);
		Assert.Equal(60, status.RetryAfterSeconds);
		Assert.Equal("The site is temporarily unavailable. Please try again in a minute.", status.ServerMessage);

		status.Done();
		Assert.False(status.IsMaintenance);
		Assert.False(status.IsServerOutage);
		Assert.True(status.IsGenericError);
		Assert.Equal(string.Empty, status.ErrorMessage);
	}

	[Fact]
	public void SiteStatusService_tracks_maintenance_per_host_and_clears_on_recovery() {
		SiteStatusService service = new();
		List<SiteHealthSnapshot> events = [];
		service.StatusChanged += (_, snap) => events.Add(snap);

		Assert.True(service.GetStatus("e621.net").IsHealthy);

		service.ReportFailure(
			"E621.NET",
			HttpFailureKind.Maintenance,
			HttpStatusCode.ServiceUnavailable,
			"The site is temporarily unavailable.",
			retryAfterSeconds: 60);

		SiteHealthSnapshot duringMaintenance = service.GetStatus("e621.net");
		Assert.True(duringMaintenance.IsMaintenance);
		Assert.True(duringMaintenance.HasIssue);
		Assert.Equal(60, duringMaintenance.RetryAfterSeconds);
		Assert.Single(events);

		// Sibling hosts remain unaffected.
		Assert.True(service.GetStatus("floofgens.net").IsHealthy);

		// Identical repeated maintenance failure should not spam StatusChanged.
		service.ReportFailure(
			"e621.net",
			HttpFailureKind.Maintenance,
			HttpStatusCode.ServiceUnavailable,
			"The site is temporarily unavailable.",
			retryAfterSeconds: 60);
		Assert.Single(events);

		// Any normal response (including 200 OK or a 404 from the live API) clears maintenance state.
		service.ReportSuccess("e621.net", HttpStatusCode.OK);
		Assert.True(service.GetStatus("e621.net").IsHealthy);
		Assert.Equal(2, events.Count);
		Assert.Equal(SiteHealthState.Healthy, events[^1].State);
	}

	[Fact]
	public void FormatLoginFailure_reassures_user_during_maintenance() {
		HttpResult<string> maintenanceResult = new(
			Result: HttpResultType.Error,
			StatusCode: HttpStatusCode.ServiceUnavailable,
			Content: LiveE621MaintenanceJson,
			Time: 90,
			StartTime: DateTime.Now,
			Helper: "Down for maintenance",
			FailureKind: HttpFailureKind.Maintenance,
			ServerMessage: "The site is temporarily unavailable.",
			RetryAfterSeconds: 60);

		string msg = E621UserService.FormatLoginFailure(maintenanceResult);
		Assert.Contains("maintenance", msg, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("network", msg, StringComparison.OrdinalIgnoreCase);
	}
}
