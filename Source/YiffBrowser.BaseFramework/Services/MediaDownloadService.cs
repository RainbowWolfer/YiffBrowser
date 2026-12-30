using System.Buffers;
using System.IO;
using System.Net;
using System.Net.Http;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Models;

namespace YiffBrowser.BaseFramework.Services;

public readonly record struct MediaDownloadProgress(
	CacheLoadingStage Stage,
	long BytesReceived,
	long TotalBytes,
	int Percent
);

/// <summary>
/// Shared download path for post media (previews, samples, files, gifs).
/// <para>
/// WPF's own <c>BitmapImage(uri)</c> downloader goes through the legacy WebRequest stack, which
/// we cannot configure: no user agent, no cancellation, no proxy settings of ours and a
/// connection limit we do not control. Everything media related is fetched here instead so the
/// concurrency stays bounded and progress is real.
/// </para>
/// </summary>
public static class MediaDownloadService {

	/// <summary>e621 serves media from a CDN, so this is about being a good client, not a limit.</summary>
	private const int MaxConcurrentDownloads = 6;

	private static readonly Lock @lock = new();
	private static HttpClient? client;

	/// <summary>Call after proxy settings changed so the next download picks them up.</summary>
	public static void ResetClient() {
		lock (@lock) {
			// Requests in flight keep their own reference to the handler.
			client = null;
		}
	}

	private static HttpClient GetClient() {
		lock (@lock) {
			return client ??= CreateClient();
		}
	}

	private static HttpClient CreateClient() {
		SocketsHttpHandler handler = new() {
			AutomaticDecompression = DecompressionMethods.All,
			MaxConnectionsPerServer = MaxConcurrentDownloads,
			PooledConnectionLifetime = TimeSpan.FromMinutes(5),
			PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
			ConnectTimeout = TimeSpan.FromSeconds(15),
			UseCookies = false,
		};
		ProxySettingsHelper.Configure(handler, AppSettingsService.Instance.Model);

		return new HttpClient(handler) {
			Timeout = TimeSpan.FromMinutes(5),
		};
	}

	public static Task<byte[]> DownloadAsync(Uri uri, Action<int>? progress = null, CancellationToken token = default) => DownloadAsync(uri, MediaDownloadPriority.Background, progress, token);

	/// <param name="progress">Reports 0-100, only when the content length is known.</param>
	public static Task<byte[]> DownloadAsync(
		Uri uri,
		MediaDownloadPriority priority,
		Action<int>? progress = null,
		CancellationToken token = default,
		TrafficCategory? category = null
	) => DownloadDetailedAsync(
		uri,
		priority,
		progress == null ? null : p => {
			if (p.Stage == CacheLoadingStage.Downloading && p.TotalBytes > 0) {
				progress(p.Percent);
			}
		},
		token,
		category);

	public static async Task<byte[]> DownloadDetailedAsync(
		Uri uri,
		MediaDownloadPriority priority,
		Action<MediaDownloadProgress>? progress = null,
		CancellationToken token = default,
		TrafficCategory? category = null
	) {
		Task<IDisposable> slotTask = PriorityGate.AcquireAsync(uri, priority, token);
		if (!slotTask.IsCompleted) {
			progress?.Invoke(new MediaDownloadProgress(CacheLoadingStage.Queued, 0, 0, 0));
		}
		using IDisposable slot = await slotTask.ConfigureAwait(false);
		progress?.Invoke(new MediaDownloadProgress(CacheLoadingStage.Connecting, 0, 0, 0));
		return await ReadAllBytesAsync(uri, progress, token, category).ConfigureAwait(false);
	}

	public static Task DownloadToFileAsync(Uri uri, string destination, Action<int>? progress = null, CancellationToken token = default) => DownloadToFileAsync(uri, destination, MediaDownloadPriority.Background, progress, token);

	/// <summary>Same gate and client as <see cref="DownloadAsync"/>, but writes straight to disk.</summary>
	public static Task DownloadToFileAsync(
		Uri uri,
		string destination,
		MediaDownloadPriority priority,
		Action<int>? progress = null,
		CancellationToken token = default,
		TrafficCategory? category = null
	) {
		Action<MediaDownloadProgress>? adapter = progress == null
			? null
			: p => {
				if (p.Stage == CacheLoadingStage.Downloading && p.TotalBytes > 0) {
					progress(p.Percent);
				}
			};
		return DownloadToFileDetailedAsync(uri, destination, priority, adapter, token, category);
	}

	/// <summary>Streams straight to disk while reporting queue, connect, and byte-level download progress.</summary>
	public static async Task DownloadToFileDetailedAsync(
		Uri uri,
		string destination,
		MediaDownloadPriority priority,
		Action<MediaDownloadProgress>? progress = null,
		CancellationToken token = default,
		TrafficCategory? category = null
	) {
		Task<IDisposable> slotTask = PriorityGate.AcquireAsync(uri, priority, token);
		if (!slotTask.IsCompleted) {
			progress?.Invoke(new MediaDownloadProgress(CacheLoadingStage.Queued, 0, 0, 0));
		}
		using IDisposable slot = await slotTask.ConfigureAwait(false);
		progress?.Invoke(new MediaDownloadProgress(CacheLoadingStage.Connecting, 0, 0, 0));
		await WriteToFileAsync(uri, destination, progress, token, category).ConfigureAwait(false);
	}

	public static void RaisePriority(Uri uri, MediaDownloadPriority priority) => PriorityGate.RaisePriority(uri, priority);

	private static async Task<byte[]> ReadAllBytesAsync(Uri uri, Action<MediaDownloadProgress>? progress, CancellationToken token, TrafficCategory? category) {
		TrafficCategory resolvedCategory = category ?? NetworkTrafficService.ResolveMediaCategory(null, uri);
		string site = NetworkTrafficService.ResolveSite(uri);
		NetworkTrafficService.Instance.RecordRequest(resolvedCategory, uri);
		using IDisposable transferLease = NetworkTrafficService.Instance.TrackActiveTransfer();

		using HttpRequestMessage request = new(HttpMethod.Get, uri);
		request.Headers.UserAgent.ParseAdd(NetCode.UserAgent);

		using HttpResponseMessage response = await GetClient()
			.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
			.ConfigureAwait(false);

		response.EnsureSuccessStatusCode();

		long length = response.Content.Headers.ContentLength ?? 0;
		progress?.Invoke(new MediaDownloadProgress(CacheLoadingStage.Downloading, 0, length, 0));

		using Stream stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
		int initialCapacity = length is > 0 and <= 16 * 1024 * 1024 ? (int)length : 0;
		using MemoryStream buffer = initialCapacity > 0 ? new(initialCapacity) : new MemoryStream();

		byte[] chunk = ArrayPool<byte>.Shared.Rent(81920);
		try {
			long total = 0;
			int read;
			while ((read = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0) {
				NetworkTrafficService.Instance.RecordDownloadBytes(resolvedCategory, site, read);
				await buffer.WriteAsync(chunk.AsMemory(0, read), token).ConfigureAwait(false);
				total += read;

				if (progress != null) {
					int pct = length > 0 ? Math.Clamp((int)(total * 100 / length), 0, 100) : 0;
					progress(new MediaDownloadProgress(CacheLoadingStage.Downloading, total, length, pct));
				}
			}
		} finally {
			ArrayPool<byte>.Shared.Return(chunk);
		}

		if (buffer.TryGetBuffer(out ArraySegment<byte> seg) && seg.Offset == 0 && seg.Array != null && seg.Count == seg.Array.Length) {
			return seg.Array;
		}
		return buffer.ToArray();
	}

	private static async Task WriteToFileAsync(Uri uri, string destination, Action<MediaDownloadProgress>? progress, CancellationToken token, TrafficCategory? category) {
		TrafficCategory resolvedCategory = category ?? NetworkTrafficService.ResolveMediaCategory(null, uri);
		string site = NetworkTrafficService.ResolveSite(uri);
		NetworkTrafficService.Instance.RecordRequest(resolvedCategory, uri);
		using IDisposable transferLease = NetworkTrafficService.Instance.TrackActiveTransfer();

		using HttpRequestMessage request = new(HttpMethod.Get, uri);
		request.Headers.UserAgent.ParseAdd(NetCode.UserAgent);

		using HttpResponseMessage response = await GetClient()
			.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
			.ConfigureAwait(false);

		response.EnsureSuccessStatusCode();

		long length = response.Content.Headers.ContentLength ?? 0;
		progress?.Invoke(new MediaDownloadProgress(CacheLoadingStage.Downloading, 0, length, 0));

		using Stream stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
		await using FileStream file = new(destination, FileMode.Create, FileAccess.Write, FileShare.None);

		byte[] chunk = ArrayPool<byte>.Shared.Rent(81920);
		try {
			long total = 0;
			int read;
			while ((read = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0) {
				NetworkTrafficService.Instance.RecordDownloadBytes(resolvedCategory, site, read);
				await file.WriteAsync(chunk.AsMemory(0, read), token).ConfigureAwait(false);
				total += read;

				if (progress != null) {
					int pct = length > 0 ? Math.Clamp((int)(total * 100 / length), 0, 100) : 0;
					progress(new MediaDownloadProgress(CacheLoadingStage.Downloading, total, length, pct));
				}
			}
		} finally {
			ArrayPool<byte>.Shared.Return(chunk);
		}
	}

	private static class PriorityGate {
		private static readonly object Sync = new();
		private static readonly List<Waiter> Waiters = [];
		private static int running;
		private static long nextSequence;

		public static Task<IDisposable> AcquireAsync(Uri uri, MediaDownloadPriority priority, CancellationToken token) {
			if (token.IsCancellationRequested) {
				return Task.FromCanceled<IDisposable>(token);
			}

			Waiter waiter = new(uri, priority, Interlocked.Increment(ref nextSequence), token);

			lock (Sync) {
				if (running < MaxConcurrentDownloads && Waiters.Count == 0) {
					running++;
					return Task.FromResult<IDisposable>(new Slot());
				}

				Waiters.Add(waiter);
			}

			if (token.CanBeCanceled) {
				CancellationTokenRegistration registration = token.Register(static state => {
					Waiter w = (Waiter)state!;
					lock (Sync) {
						if (Waiters.Remove(w)) {
							w.Dequeued = true;
							w.Tcs.TrySetCanceled(w.Token);
						}
					}
				}, waiter);

				bool disposeNow;
				lock (Sync) {
					disposeNow = waiter.Dequeued;
					if (!disposeNow) {
						waiter.Registration = registration;
					}
				}
				if (disposeNow) {
					registration.Dispose();
				}
			}

			return waiter.Tcs.Task;
		}

		public static void RaisePriority(Uri uri, MediaDownloadPriority priority) {
			lock (Sync) {
				foreach (Waiter waiter in Waiters) {
					if (waiter.Uri == uri && priority < waiter.Priority) {
						waiter.Priority = priority;
					}
				}
			}
		}

		public static void Release() {
			while (true) {
				Waiter? next;
				lock (Sync) {
					running--;
					if (Waiters.Count == 0) {
						return;
					}

					int best = 0;
					for (int i = 1; i < Waiters.Count; i++) {
						if (Waiters[i].CompareTo(Waiters[best]) < 0) {
							best = i;
						}
					}

					next = Waiters[best];
					Waiters.RemoveAt(best);
					next.Dequeued = true;
					running++;
				}

				next.Registration.Dispose();
				if (next.Tcs.TrySetResult(new Slot())) {
					return;
				}
			}
		}

		private sealed class Waiter(Uri uri, MediaDownloadPriority priority, long sequence, CancellationToken token) : IComparable<Waiter> {
			public Uri Uri { get; } = uri;
			public MediaDownloadPriority Priority { get; set; } = priority;
			public long Sequence { get; } = sequence;
			public CancellationToken Token { get; } = token;
			public TaskCompletionSource<IDisposable> Tcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public CancellationTokenRegistration Registration;
			public bool Dequeued;

			public int CompareTo(Waiter? other) {
				if (other is null) {
					return -1;
				}

				int byPriority = Priority.CompareTo(other.Priority);
				return byPriority != 0 ? byPriority : Sequence.CompareTo(other.Sequence);
			}
		}

		private sealed class Slot : IDisposable {
			private int disposed;

			public void Dispose() {
				if (Interlocked.Exchange(ref disposed, 1) == 0) {
					Release();
				}
			}
		}
	}
}
