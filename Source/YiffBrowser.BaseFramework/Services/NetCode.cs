using RW.Base.WPF.Extensions;
using RW.Base.WPF.Interfaces;
using RW.Common.Helpers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Logging;

namespace YiffBrowser.BaseFramework.Services;

public static class NetCode {
	/// <summary>
	/// e621 hard limit is 2 req/s; docs recommend staying at ~1 req/s sustained.
	/// </summary>
	private static readonly TimeSpan MinRequestInterval = TimeSpan.FromMilliseconds(1000);
	private static readonly TimeSpan RateLimitBackoffBase = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(30);
	private const int MaxAttempts = 3;

	private static readonly ConcurrentDictionary<string, HostThrottle> hostThrottles = new(StringComparer.OrdinalIgnoreCase);
	private static readonly AsyncLocal<int> highPriorityDepth = new();
	private static string? cachedUserAgent;

	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(NetCode));

	public static IDisposable UseHighPriority(string host) {
		HostThrottle throttle = GetThrottle(host);
		highPriorityDepth.Value++;
		Interlocked.Increment(ref throttle.PendingHighPriority);
		return new HighPriorityScope(throttle);
	}

	private sealed class HighPriorityScope(HostThrottle throttle) : IDisposable {
		private int disposed;

		public void Dispose() {
			if (Interlocked.Exchange(ref disposed, 1) != 0) {
				return;
			}

			int depth = highPriorityDepth.Value - 1;
			highPriorityDepth.Value = depth < 0 ? 0 : depth;
			Interlocked.Decrement(ref throttle.PendingHighPriority);
		}
	}

	private sealed class HostThrottle {
		public SemaphoreSlim Gate { get; } = new(1, 1);
		public int PendingHighPriority;
		public long LastRequestTicks;
	}

	private static HostThrottle GetThrottle(string? host) {
		string key = string.IsNullOrWhiteSpace(host) ? "_" : host.Trim().ToLowerInvariant();
		return hostThrottles.GetOrAdd(key, static _ => new HostThrottle());
	}

	private static string HostOf(string url) =>
		Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri.Host : string.Empty;

	private static HttpClientWrapper currentClientWrapper;
	private static readonly Lock @lock = new();

	static NetCode() => currentClientWrapper = new HttpClientWrapper(CreateClient());

	public static void CreateNewClient() {
		HttpClientWrapper previous;
		lock (@lock) {
			previous = currentClientWrapper;
			currentClientWrapper = new HttpClientWrapper(CreateClient());
		}
		previous.MarkAsDeprecated();
	}

	public static HttpClientWrapper GetClient() {
		lock (@lock) {
			return currentClientWrapper;
		}
	}

	private static (HttpClientWrapper Client, IDisposable Lease) AcquireClient(HttpMethod method, string url) {
		while (true) {
			HttpClientWrapper wrapper;
			lock (@lock) {
				wrapper = currentClientWrapper;
				if (wrapper.TryAcquire(out IDisposable? lease)) {
					return (wrapper, lease!);
				}
				currentClientWrapper = new HttpClientWrapper(CreateClient());
			}
		}
	}

	private static HttpClient CreateClient() {
		AppSettingsModel model = AppSettingsService.Instance.Model;

		SocketsHttpHandler handler = new() {
			PooledConnectionLifetime = TimeSpan.FromMinutes(2),
			PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
			MaxConnectionsPerServer = 4, // 最高并发
			AutomaticDecompression = DecompressionMethods.All,
			ConnectTimeout = TimeSpan.FromSeconds(15),
			EnableMultipleHttp2Connections = true,
			UseCookies = false,
			KeepAlivePingDelay = TimeSpan.FromSeconds(30),
			KeepAlivePingTimeout = TimeSpan.FromSeconds(5),
			KeepAlivePingPolicy = HttpKeepAlivePingPolicy.Always,
			PreAuthenticate = true,
		};
		ProxySettingsHelper.Configure(handler, model);

		return new HttpClient(handler) {
			Timeout = TimeSpan.FromSeconds(60),
		};
	}

	public static string UserAgent {
		get {
			if (cachedUserAgent != null) {
				return cachedUserAgent;
			}

			try {
				IAppManager appManager = IoC.GetService<IAppManager>();
				cachedUserAgent = $"{AppConfig.AppName}/{appManager.AppVersion.ShortVersion} (by {appManager.Author})";
			} catch {
				cachedUserAgent = $"{AppConfig.AppName} (by RainbowWolfer)";
			}

			return cachedUserAgent;
		}
	}

	public static Task<HttpResult<string>> ReadURLAsync(string url, string? username, string? api, CancellationToken? token = null) => SendRequestAsync(HttpMethod.Get, url, null, username, api, token);

	public static Task<HttpResult<string>> PutRequestAsync(string url, KeyValuePair<string, string> pair, string? username, string? api, CancellationToken? token = null) => SendRequestAsync(HttpMethod.Put, url, () => new FormUrlEncodedContent([pair]), username, api, token);

	public static Task<HttpResult<string>> PostRequestAsync(string url, List<KeyValuePair<string, string>> pairs, string? username, string? api, CancellationToken? token = null) => SendRequestAsync(HttpMethod.Post, url, () => new FormUrlEncodedContent(pairs), username, api, token);

	public static Task<HttpResult<string>> DeleteRequestAsync(string url, string? username, string? api, CancellationToken? token = null) => SendRequestAsync(HttpMethod.Delete, url, null, username, api, token);

	private static Task<HttpResult<string>> SendRequestAsync(
		HttpMethod method,
		string url,
		Func<HttpContent?>? contentFactory,
		string? username,
		string? api,
		CancellationToken? token = null
	) => SendRequestAsync(method, url, contentFactory, username, api, token ?? CancellationToken.None);

	private static async Task<HttpResult<string>> SendRequestAsync(
		HttpMethod method,
		string url,
		Func<HttpContent?>? contentFactory,
		string? username,
		string? api,
		CancellationToken token
	) {
		Debug.WriteLine($"{method}: {url}");

		DateTime startTime = DateTime.Now;
		Stopwatch sw = Stopwatch.StartNew();

		HttpResultType resultType = HttpResultType.Error;
		HttpStatusCode code = HttpStatusCode.BadRequest;
		string? responseContent = null;
		string helper = "";

		try {
			for (int attempt = 1; attempt <= MaxAttempts; attempt++) {
				token.ThrowIfCancellationRequested();
				await ThrottleAsync(HostOf(url), token).ConfigureAwait(false);

				HttpContent? content = contentFactory?.Invoke();
				using HttpRequestMessage request = new(method, url) { Content = content };
				ApplyRequestHeaders(request, username, api);

				HttpResponseMessage? response = null;
				try {
					(HttpClientWrapper client, IDisposable lease) = AcquireClient(method, url);
					using (lease) {
						NetworkTrafficService.Instance.RecordRequest(TrafficCategory.Api, request.RequestUri);
						if (content?.Headers.ContentLength is long uploadBytes and > 0) {
							NetworkTrafficService.Instance.RecordUploadBytes(request.RequestUri, uploadBytes);
						}
						using IDisposable transferLease = NetworkTrafficService.Instance.TrackActiveTransfer();
						response = await client.HttpClient.SendAsync(request, token).ConfigureAwait(false);
						responseContent = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
						long apiBytes = response.Content.Headers.ContentLength
							?? (responseContent != null ? Encoding.UTF8.GetByteCount(responseContent) : 0);
						if (apiBytes > 0) {
							NetworkTrafficService.Instance.RecordDownloadBytes(TrafficCategory.Api, request.RequestUri, apiBytes);
						}
						code = response.StatusCode;

						if (response.IsSuccessStatusCode) {
							resultType = HttpResultType.Success;
							helper = "";
							break;
						}

						// A 503 POST may already have been applied (votes toggle), so only 429 is safe to replay.
						bool rateLimited = code == HttpStatusCode.TooManyRequests
							|| (code == HttpStatusCode.ServiceUnavailable && method != HttpMethod.Post);
						helper = FormatHttpFailure(code, responseContent);

						if (rateLimited && attempt < MaxAttempts) {
							TimeSpan backoff = GetRetryDelay(response, attempt);
							Log.Warn(
								"Rate limited {Status} on {Method} {Url}, retry {Attempt}/{Max} after {Seconds}s",
								(int)code,
								method,
								url,
								attempt,
								MaxAttempts,
								backoff.TotalSeconds);
							Debug.WriteLine($"Rate limited ({(int)code}), retry {attempt}/{MaxAttempts} after {backoff.TotalSeconds:0.#}s");
							await Task.Delay(backoff, token).ConfigureAwait(false);
							continue;
						}

						resultType = HttpResultType.Error;
						break;
					}
				} finally {
					response?.Dispose();
				}
			}
		} catch (OperationCanceledException) when (token.IsCancellationRequested) {
			resultType = HttpResultType.Canceled;
		} catch (OperationCanceledException) {
			resultType = HttpResultType.Error;
			code = HttpStatusCode.RequestTimeout;
			helper = "Request timed out";
			responseContent = helper;
		} catch (Exception e) when (e is HttpRequestException or UriFormatException or System.IO.IOException or InvalidOperationException) {
			resultType = HttpResultType.Error;
			helper = FormatExceptionFailure(e);
			responseContent = helper;
		} finally {
			sw.Stop();
		}

		if (resultType == HttpResultType.Error) {
			Log.Warn(
				"Request failed {Method} {Url} status={Status} helper={Helper}",
				method,
				url,
				(int)code,
				helper);
		}

		return new HttpResult<string>(
			Result: resultType,
			StatusCode: code,
			Content: responseContent,
			Time: sw.ElapsedMilliseconds,
			StartTime: startTime,
			Helper: helper
		);
	}

	private static async Task ThrottleAsync(string host, CancellationToken token) {
		HostThrottle throttle = GetThrottle(host);
		while (true) {
			TimeSpan wait;
			await throttle.Gate.WaitAsync(token).ConfigureAwait(false);
			try {
				bool highPriorityCaller = highPriorityDepth.Value > 0;
				if (!highPriorityCaller && Volatile.Read(ref throttle.PendingHighPriority) > 0) {
					wait = TimeSpan.FromMilliseconds(20);
				} else {
					long now = Stopwatch.GetTimestamp();
					if (throttle.LastRequestTicks == 0) {
						throttle.LastRequestTicks = now;
						return;
					}
					TimeSpan elapsed = Stopwatch.GetElapsedTime(throttle.LastRequestTicks, now);
					wait = MinRequestInterval - elapsed;
					if (wait <= TimeSpan.Zero) {
						throttle.LastRequestTicks = now;
						return;
					}
				}
			} finally {
				throttle.Gate.Release();
			}

			await Task.Delay(wait, token).ConfigureAwait(false);
		}
	}

	private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt) {
		if (response.Headers.RetryAfter?.Delta is TimeSpan retryAfter && retryAfter > TimeSpan.Zero) {
			return retryAfter > MaxRetryDelay ? MaxRetryDelay : retryAfter;
		}
		if (response.Headers.RetryAfter?.Date is DateTimeOffset retryDate) {
			TimeSpan delta = retryDate - DateTimeOffset.UtcNow;
			if (delta > TimeSpan.Zero) {
				return delta > MaxRetryDelay ? MaxRetryDelay : delta;
			}
		}
		// 2s, 4s, ...
		TimeSpan fallback = TimeSpan.FromTicks(RateLimitBackoffBase.Ticks * (1L << (attempt - 1)));
		return fallback > MaxRetryDelay ? MaxRetryDelay : fallback;
	}

	private static string FormatHttpFailure(HttpStatusCode code, string? body) {
		if (code == HttpStatusCode.Forbidden
			&& body != null
			&& (body.Contains("<title>Just a moment...</title>", StringComparison.OrdinalIgnoreCase)
				|| body.Contains("cf-mitigated", StringComparison.OrdinalIgnoreCase)
				|| body.Contains("cdn-cgi/challenge-platform", StringComparison.OrdinalIgnoreCase))) {
			return "HTTP 403 Forbidden (Cloudflare challenge)";
		}

		return $"Status Code: {code}";
	}

	private static string FormatExceptionFailure(Exception ex) {
		Exception? inner = ex.InnerException;
		while (inner?.InnerException != null) {
			inner = inner.InnerException;
		}

		if (inner != null
			&& !string.IsNullOrWhiteSpace(inner.Message)
			&& !string.Equals(inner.Message, ex.Message, StringComparison.Ordinal)) {
			return $"{ex.Message} ({inner.Message})";
		}

		return ex.Message;
	}

	private static void ApplyRequestHeaders(HttpRequestMessage request, string? username, string? api) {
		request.Headers.UserAgent.ParseAdd(UserAgent);

		if (username.IsNotBlank() && api.IsNotBlank()) {
			string authRaw = $"{username}:{api}";
			string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(authRaw));
			request.Headers.Authorization = new AuthenticationHeaderValue("Basic", encoded);
		}
	}

}


public class HttpClientWrapper(HttpClient httpClient) {
	public HttpClient HttpClient { get; } = httpClient;
	private readonly object gate = new();
	private int referenceCount;
	private bool isDeprecated;
	private bool isDisposed;

	public void MarkAsDeprecated() {
		bool shouldDispose;
		lock (gate) {
			isDeprecated = true;
			shouldDispose = !isDisposed && referenceCount <= 0;
			if (shouldDispose) {
				isDisposed = true;
			}
		}
		if (shouldDispose) {
			HttpClient.Dispose();
			Debug.WriteLine("HttpClient disposed after all tasks finished.");
		}
	}

	internal bool TryAcquire(out IDisposable? lease) {
		lock (gate) {
			if (isDeprecated || isDisposed) {
				lease = null;
				return false;
			}
			referenceCount++;
			lease = new ReleaseHelper(this);
			return true;
		}
	}

	public IDisposable Use(HttpMethod method, string url) {
		lock (gate) {
			referenceCount++;
		}
		return new ReleaseHelper(this);
	}

	private void Release() {
		bool shouldDispose;
		lock (gate) {
			referenceCount--;
			shouldDispose = isDeprecated && !isDisposed && referenceCount <= 0;
			if (shouldDispose) {
				isDisposed = true;
			}
		}
		if (shouldDispose) {
			HttpClient.Dispose();
			Debug.WriteLine("HttpClient disposed after all tasks finished.");
		}
	}

	private sealed class ReleaseHelper(HttpClientWrapper wrapper) : IDisposable {
		private int disposed;

		public void Dispose() {
			if (Interlocked.Exchange(ref disposed, 1) == 0) {
				wrapper.Release();
			}
		}
	}
}

public record class HttpResult<T>(
	HttpResultType Result,
	HttpStatusCode StatusCode,
	T? Content,
	long Time,
	DateTime StartTime,
	string? Helper = null
) {
	public bool IsSuccess => Result == HttpResultType.Success;

	public string DescribeFailure() {
		if (Result == HttpResultType.Canceled) {
			return "Canceled";
		}

		if (Helper.IsNotBlank()) {
			return Helper!;
		}

		if ((int)StatusCode > 0) {
			return $"HTTP {(int)StatusCode} {StatusCode}";
		}

		return "Request failed";
	}

	public void EnsureSuccess() {
		if (Result == HttpResultType.Canceled) {
			throw new OperationCanceledException();
		}

		if (Result != HttpResultType.Success) {
			throw new ApiRequestException(DescribeFailure(), StatusCode);
		}
	}
}

public class ApiRequestException(string message, HttpStatusCode statusCode) : Exception(message) {
	public HttpStatusCode StatusCode { get; } = statusCode;
}

public record class DataResult<T>(HttpResultType ResultType, T? Data);

public class HttpResultTypeNotFoundException : Exception {
	public HttpResultTypeNotFoundException() : base("") { }
}

public enum HttpResultType {
	Success,
	Error,
	Canceled,
}
