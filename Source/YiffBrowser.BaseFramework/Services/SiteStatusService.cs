using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;

namespace YiffBrowser.BaseFramework.Services;

public enum HttpFailureKind {
	None = 0,
	Maintenance,
	CloudflareChallenge,
	ServerOutage,
	RateLimited,
	Unauthorized,
	Timeout,
	NetworkError,
	HttpError,
}

public enum SiteHealthState {
	Healthy = 0,
	Maintenance,
	ServerOutage,
	CloudflareChallenge,
}

public sealed record class SiteHealthSnapshot(
	string Host,
	SiteHealthState State,
	string? Message,
	int? RetryAfterSeconds,
	HttpStatusCode? LastStatusCode,
	DateTime UpdatedAt
) {
	public bool IsHealthy => State == SiteHealthState.Healthy;
	public bool IsMaintenance => State == SiteHealthState.Maintenance;
	public bool HasIssue => State != SiteHealthState.Healthy;

	public static SiteHealthSnapshot CreateHealthy(string host) =>
		new(host, SiteHealthState.Healthy, null, null, HttpStatusCode.OK, DateTime.Now);
}

/// <summary>
/// Tracks live per-host availability observed from API traffic (e.g. e621.net maintenance mode,
/// 502/504/52x origin outages, or Cloudflare challenge blocks) and clears automatically as soon
/// as a request to that host succeeds.
/// </summary>
public sealed class SiteStatusService {
	public static SiteStatusService Instance { get; } = new();

	private readonly ConcurrentDictionary<string, SiteHealthSnapshot> snapshots = new(StringComparer.OrdinalIgnoreCase);

	public event EventHandler<SiteHealthSnapshot>? StatusChanged;

	public static string NormalizeHost(string? host) =>
		string.IsNullOrWhiteSpace(host) ? string.Empty : host.Trim().ToLowerInvariant();

	public SiteHealthSnapshot GetStatus(string? host) {
		string key = NormalizeHost(host);
		if (key.Length == 0) {
			return SiteHealthSnapshot.CreateHealthy(string.Empty);
		}

		return snapshots.TryGetValue(key, out SiteHealthSnapshot? snapshot)
			? snapshot
			: SiteHealthSnapshot.CreateHealthy(key);
	}

	public void ReportSuccess(string? host, HttpStatusCode statusCode = HttpStatusCode.OK) {
		string key = NormalizeHost(host);
		if (key.Length == 0) {
			return;
		}

		if (snapshots.TryGetValue(key, out SiteHealthSnapshot? previous) && previous.IsHealthy) {
			return;
		}

		SiteHealthSnapshot next = new(key, SiteHealthState.Healthy, null, null, statusCode, DateTime.Now);
		snapshots[key] = next;
		RaiseStatusChanged(next);
	}

	public void ReportFailure(
		string? host,
		HttpFailureKind failureKind,
		HttpStatusCode statusCode,
		string? message,
		int? retryAfterSeconds = null
	) {
		string key = NormalizeHost(host);
		if (key.Length == 0) {
			return;
		}

		// A normal HTTP 404 / 422 / 401 from the origin proves the server itself is online and not in maintenance.
		if (failureKind is HttpFailureKind.HttpError or HttpFailureKind.Unauthorized
			&& (int)statusCode is >= 400 and < 500
			&& statusCode != HttpStatusCode.Forbidden
			&& statusCode != HttpStatusCode.TooManyRequests) {
			ReportSuccess(key, statusCode);
			return;
		}

		SiteHealthState? mappedState = failureKind switch {
			HttpFailureKind.Maintenance => SiteHealthState.Maintenance,
			HttpFailureKind.ServerOutage => SiteHealthState.ServerOutage,
			HttpFailureKind.CloudflareChallenge => SiteHealthState.CloudflareChallenge,
			_ => null,
		};

		if (mappedState is not SiteHealthState targetState) {
			return;
		}

		snapshots.TryGetValue(key, out SiteHealthSnapshot? previous);
		SiteHealthSnapshot next = new(
			Host: key,
			State: targetState,
			Message: message,
			RetryAfterSeconds: retryAfterSeconds,
			LastStatusCode: statusCode,
			UpdatedAt: DateTime.Now);

		snapshots[key] = next;

		bool changed = previous == null
			|| previous.State != next.State
			|| !string.Equals(previous.Message, next.Message, StringComparison.Ordinal)
			|| previous.RetryAfterSeconds != next.RetryAfterSeconds;

		if (changed) {
			RaiseStatusChanged(next);
		}
	}

	private void RaiseStatusChanged(SiteHealthSnapshot next) {
		EventHandler<SiteHealthSnapshot>? handlers = StatusChanged;
		if (handlers == null) {
			return;
		}

		foreach (Delegate entry in handlers.GetInvocationList()) {
			if (entry is not EventHandler<SiteHealthSnapshot> handler) {
				continue;
			}

			try {
				handler(this, next);
			} catch (Exception ex) {
				Debug.WriteLine($"SiteStatusService.StatusChanged subscriber failed: {ex}");
			}
		}
	}

	internal void ResetForTests() => snapshots.Clear();
}
