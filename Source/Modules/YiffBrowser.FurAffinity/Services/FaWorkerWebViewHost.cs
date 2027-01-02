using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.FurAffinity.Models;

namespace YiffBrowser.FurAffinity.Services;

/// <summary>
/// Wraps the always-present <c>1×1</c> hidden worker <see cref="WebView2"/> so
/// <see cref="FaDownloadQueueService"/> stays decoupled from WPF visual types.
/// Never relies on <c>HttpClient</c>; all downloads flow through Chromium's authenticated context.
/// </summary>
internal sealed class FaWorkerWebViewHost(
	WebView2 webView,
	IFaWebViewEnvironmentService environmentService,
	Dispatcher dispatcher
) : IFaWorkerHost {
	private bool isInitialized;

	public string CurrentUrl => dispatcher.CheckAccess()
		? (webView.CoreWebView2?.Source ?? string.Empty)
		: string.Empty;

	public async Task<bool> EnsureReadyAsync(CancellationToken cancellationToken) {
		if (isInitialized) {
			return true;
		}

		try {
			CoreWebView2Environment env = await environmentService.GetEnvironmentAsync().ConfigureAwait(false);
			await dispatcher.InvokeAsync(async () => {
				if (webView.CoreWebView2 == null) {
					await webView.EnsureCoreWebView2Async(env);
				}
				if (webView.CoreWebView2 != null) {
					webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
					webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
					webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
					isInitialized = true;
				}
			}).Task.Unwrap().ConfigureAwait(false);
			return isInitialized;
		} catch (Exception ex) {
			AppLogService.Instance?.For(nameof(FaWorkerWebViewHost)).Error(ex, "Failed to initialize FA worker WebView2");
			return false;
		}
	}

	public async Task<bool> NavigateAndWaitAsync(string url, CancellationToken cancellationToken) {
		bool ready = await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
		if (!ready) {
			return false;
		}

		TaskCompletionSource<bool> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
		EventHandler<CoreWebView2NavigationCompletedEventArgs>? handler = null;

		await dispatcher.InvokeAsync(() => {
			if (webView.CoreWebView2 == null) {
				tcs.TrySetResult(false);
				return;
			}

			handler = (_, args) => {
				if (webView.CoreWebView2 != null && handler != null) {
					webView.CoreWebView2.NavigationCompleted -= handler;
				}
				tcs.TrySetResult(args.IsSuccess);
			};

			webView.CoreWebView2.NavigationCompleted += handler;
			webView.CoreWebView2.Navigate(url);
		}).Task.ConfigureAwait(false);

		using (cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken))) {
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(TimeSpan.FromSeconds(30));
			using (timeout.Token.Register(() => tcs.TrySetResult(false))) {
				bool ok = await tcs.Task.ConfigureAwait(false);
				await dispatcher.InvokeAsync(() => {
					if (webView.CoreWebView2 != null && handler != null) {
						webView.CoreWebView2.NavigationCompleted -= handler;
					}
				}).Task.ConfigureAwait(false);

				if (ok) {
					await Task.Delay(350, cancellationToken).ConfigureAwait(false);
				}
				return ok;
			}
		}
	}

	public async Task<FaPageParseResult?> ParsePageAsync(CancellationToken cancellationToken) =>
		await RunScriptAsync<FaPageParseResult>("ybFaParsePage()", cancellationToken).ConfigureAwait(false);

	public async Task<FaMediaParseResult?> ParseMediaAsync(CancellationToken cancellationToken) =>
		await RunScriptAsync<FaMediaParseResult>("ybFaParseMedia()", cancellationToken).ConfigureAwait(false);

	public async Task<bool> DownloadMediaToFileAsync(string mediaUrl, string tempPartPath, CancellationToken cancellationToken) {
		bool ready = await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
		if (!ready) {
			return false;
		}

		TaskCompletionSource<bool> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
		EventHandler<CoreWebView2DownloadStartingEventArgs>? starting = null;
		EventHandler<CoreWebView2WebResourceResponseReceivedEventArgs>? received = null;

		await dispatcher.InvokeAsync(() => {
			if (webView.CoreWebView2 == null) {
				tcs.TrySetResult(false);
				return;
			}

			starting = (_, args) => {
				args.ResultFilePath = tempPartPath;
				args.Handled = true;
				CoreWebView2DownloadOperation op = args.DownloadOperation;
				void OnStateChanged(object? sender, object e) {
					if (op.State == CoreWebView2DownloadState.Completed) {
						tcs.TrySetResult(true);
					} else if (op.State == CoreWebView2DownloadState.Interrupted) {
						tcs.TrySetResult(false);
					}
				}
				op.StateChanged += OnStateChanged;
			};

			received = (_, args) => {
				_ = CaptureMediaResponseToFileAsync(args, mediaUrl, tempPartPath, tcs);
			};

			webView.CoreWebView2.DownloadStarting += starting;
			webView.CoreWebView2.WebResourceResponseReceived += received;
		}).Task.ConfigureAwait(false);

		try {
			bool clicked = await ClickDownloadAnchorAsync(cancellationToken).ConfigureAwait(false);
			if (!clicked) {
				await dispatcher.InvokeAsync(() => webView.CoreWebView2?.Navigate(PreferDownloadUrl(mediaUrl))).Task.ConfigureAwait(false);
			} else {
				_ = await Task.WhenAny(tcs.Task, Task.Delay(2500, cancellationToken)).ConfigureAwait(false);
				if (!tcs.Task.IsCompleted) {
					await dispatcher.InvokeAsync(() => webView.CoreWebView2?.Navigate(PreferDownloadUrl(mediaUrl))).Task.ConfigureAwait(false);
				}
			}

			using (cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken))) {
				using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				timeout.CancelAfter(TimeSpan.FromSeconds(30));
				using (timeout.Token.Register(() => tcs.TrySetResult(false))) {
					bool ok = await tcs.Task.ConfigureAwait(false);
					return ok && File.Exists(tempPartPath) && new FileInfo(tempPartPath).Length > 0;
				}
			}
		} finally {
			await dispatcher.InvokeAsync(() => {
				if (webView.CoreWebView2 == null) {
					return;
				}
				if (starting != null) {
					webView.CoreWebView2.DownloadStarting -= starting;
				}
				if (received != null) {
					webView.CoreWebView2.WebResourceResponseReceived -= received;
				}
			}).Task.ConfigureAwait(false);
		}
	}

	public async Task<byte[]?> FetchImageBytesAsync(string imageUrl, CancellationToken cancellationToken) {
		if (string.IsNullOrWhiteSpace(imageUrl)) {
			return null;
		}
		bool ready = await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
		if (!ready) {
			return null;
		}

		TaskCompletionSource<byte[]?> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
		EventHandler<CoreWebView2WebResourceResponseReceivedEventArgs>? received = null;

		await dispatcher.InvokeAsync(() => {
			if (webView.CoreWebView2 == null) {
				tcs.TrySetResult(null);
				return;
			}

			received = (_, args) => {
				_ = TryCaptureImageBytesAsync(args, imageUrl, tcs);
			};
			webView.CoreWebView2.WebResourceResponseReceived += received;
			webView.CoreWebView2.Navigate(imageUrl);
		}).Task.ConfigureAwait(false);

		try {
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(TimeSpan.FromSeconds(25));
			using (timeout.Token.Register(() => tcs.TrySetResult(null))) {
				return await tcs.Task.ConfigureAwait(false);
			}
		} finally {
			await dispatcher.InvokeAsync(() => {
				if (webView.CoreWebView2 != null && received != null) {
					webView.CoreWebView2.WebResourceResponseReceived -= received;
				}
			}).Task.ConfigureAwait(false);
		}
	}

	public async Task<(FaMediaParseResult? Media, byte[]? CapturedImageBytes)> LoadSubmissionForPreviewAsync(string pageUrl, CancellationToken cancellationToken) {
		if (string.IsNullOrWhiteSpace(pageUrl)) {
			return (null, null);
		}
		bool ready = await EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
		if (!ready) {
			return (null, null);
		}

		byte[]? latestCdnImageBytes = null;
		string? latestCdnImageUri = null;
		EventHandler<CoreWebView2WebResourceResponseReceivedEventArgs>? received = null;
		TaskCompletionSource<bool> navDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
		EventHandler<CoreWebView2NavigationCompletedEventArgs>? navHandler = null;

		await dispatcher.InvokeAsync(() => {
			if (webView.CoreWebView2 == null) {
				navDone.TrySetResult(false);
				return;
			}

			received = (_, args) => {
				_ = CaptureLatestSubmissionImageAsync(args, (uri, bytes) => {
					latestCdnImageUri = uri;
					latestCdnImageBytes = bytes;
				});
			};
			navHandler = (_, args) => {
				if (webView.CoreWebView2 != null && navHandler != null) {
					webView.CoreWebView2.NavigationCompleted -= navHandler;
				}
				navDone.TrySetResult(args.IsSuccess);
			};
			webView.CoreWebView2.WebResourceResponseReceived += received;
			webView.CoreWebView2.NavigationCompleted += navHandler;
			webView.CoreWebView2.Navigate(pageUrl);
		}).Task.ConfigureAwait(false);

		try {
			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(TimeSpan.FromSeconds(30));
			using (timeout.Token.Register(() => navDone.TrySetResult(false))) {
				bool ok = await navDone.Task.ConfigureAwait(false);
				if (!ok) {
					return (null, null);
				}
			}

			await Task.Delay(400, cancellationToken).ConfigureAwait(false);
			FaMediaParseResult? media = await ParseMediaAsync(cancellationToken).ConfigureAwait(false);
			if (media == null) {
				return (null, latestCdnImageBytes);
			}

			bool matchedFull = latestCdnImageBytes is { Length: > 0 }
				&& !string.IsNullOrWhiteSpace(latestCdnImageUri)
				&& !string.IsNullOrWhiteSpace(media.Url)
				&& IsTargetMediaRequest(latestCdnImageUri, media.Url);

			return (media, matchedFull ? latestCdnImageBytes : null);
		} finally {
			await dispatcher.InvokeAsync(() => {
				if (webView.CoreWebView2 == null) {
					return;
				}
				if (navHandler != null) {
					webView.CoreWebView2.NavigationCompleted -= navHandler;
				}
				if (received != null) {
					webView.CoreWebView2.WebResourceResponseReceived -= received;
				}
			}).Task.ConfigureAwait(false);
		}
	}

	private static async Task TryCaptureImageBytesAsync(
		CoreWebView2WebResourceResponseReceivedEventArgs args,
		string targetUrl,
		TaskCompletionSource<byte[]?> tcs) {
		try {
			if (tcs.Task.IsCompleted || args.Response.StatusCode != 200) {
				return;
			}
			string contentType = args.Response.Headers.Contains("Content-Type")
				? args.Response.Headers.GetHeader("Content-Type")
				: string.Empty;
			if (!contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) {
				return;
			}
			if (!string.Equals(args.Request.Uri, targetUrl, StringComparison.OrdinalIgnoreCase)
				&& !IsTargetMediaRequest(args.Request.Uri, targetUrl)) {
				return;
			}

			Stream? content = await args.Response.GetContentAsync().ConfigureAwait(false);
			if (content == null) {
				return;
			}

			await using (content)
			using (MemoryStream ms = new()) {
				await content.CopyToAsync(ms).ConfigureAwait(false);
				byte[] bytes = ms.ToArray();
				if (bytes.Length > 0) {
					tcs.TrySetResult(bytes);
				}
			}
		} catch (COMException) {
		} catch (Exception ex) {
			AppLogService.Instance?.For(nameof(FaWorkerWebViewHost)).Warn(ex, "Failed to capture image bytes from WebView2 response");
		}
	}

	private static async Task CaptureLatestSubmissionImageAsync(
		CoreWebView2WebResourceResponseReceivedEventArgs args,
		Action<string, byte[]> onCaptured) {
		try {
			if (args.Response.StatusCode != 200) {
				return;
			}
			string uri = args.Request.Uri;
			if (!TryGetCdnFileName(uri, out _)) {
				return;
			}
			string contentType = args.Response.Headers.Contains("Content-Type")
				? args.Response.Headers.GetHeader("Content-Type")
				: string.Empty;
			if (!contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) {
				return;
			}

			Stream? content = await args.Response.GetContentAsync().ConfigureAwait(false);
			if (content == null) {
				return;
			}

			await using (content)
			using (MemoryStream ms = new()) {
				await content.CopyToAsync(ms).ConfigureAwait(false);
				byte[] bytes = ms.ToArray();
				if (bytes.Length > 0) {
					onCaptured(uri, bytes);
				}
			}
		} catch {
		}
	}

	private async Task<bool> ClickDownloadAnchorAsync(CancellationToken cancellationToken) {
		cancellationToken.ThrowIfCancellationRequested();
		string wrapped = "(function(){\n" + FaEnhanceScript.Text + "\nreturn ybFaClickDownload();\n})()";
		string json = await dispatcher.InvokeAsync(async () => {
			if (webView.CoreWebView2 == null) {
				return "false";
			}
			return await webView.CoreWebView2.ExecuteScriptAsync(wrapped);
		}).Task.Unwrap().ConfigureAwait(false);
		return json == "true";
	}

	private async Task<T?> RunScriptAsync<T>(string callExpression, CancellationToken cancellationToken) where T : class {
		cancellationToken.ThrowIfCancellationRequested();
		string wrapped = "(function(){\n" + FaEnhanceScript.Text + "\nreturn " + callExpression + ";\n})()";
		string json = await dispatcher.InvokeAsync(async () => {
			if (webView.CoreWebView2 == null) {
				return "null";
			}
			return await webView.CoreWebView2.ExecuteScriptAsync(wrapped);
		}).Task.Unwrap().ConfigureAwait(false);

		if (string.IsNullOrWhiteSpace(json) || json == "null") {
			return null;
		}

		return JsonConvert.DeserializeObject<T>(json);
	}

	private static async Task CaptureMediaResponseToFileAsync(
		CoreWebView2WebResourceResponseReceivedEventArgs args,
		string targetMediaUrl,
		string tempPartPath,
		TaskCompletionSource<bool> tcs) {
		try {
			if (tcs.Task.IsCompleted || args.Response.StatusCode != 200) {
				return;
			}
			if (!IsTargetMediaRequest(args.Request.Uri, targetMediaUrl)) {
				return;
			}
			string contentType = args.Response.Headers.Contains("Content-Type")
				? args.Response.Headers.GetHeader("Content-Type")
				: string.Empty;
			if (contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase)) {
				return;
			}

			Stream? content = await args.Response.GetContentAsync().ConfigureAwait(false);
			if (content == null) {
				return;
			}

			await using (content)
			await using (FileStream fs = new(tempPartPath, FileMode.Create, FileAccess.Write, FileShare.Read)) {
				await content.CopyToAsync(fs).ConfigureAwait(false);
			}

			if (File.Exists(tempPartPath) && new FileInfo(tempPartPath).Length > 0) {
				tcs.TrySetResult(true);
			}
		} catch (COMException) {
		} catch (Exception ex) {
			AppLogService.Instance?.For(nameof(FaWorkerWebViewHost)).Warn(ex, "Failed to capture FA media response");
		}
	}

	internal static string PreferDownloadUrl(string url) {
		if (string.IsNullOrWhiteSpace(url) || url.Contains("/download/art/", StringComparison.OrdinalIgnoreCase)) {
			return url;
		}
		return url
			.Replace("://d.furaffinity.net/art/", "://d.furaffinity.net/download/art/", StringComparison.OrdinalIgnoreCase)
			.Replace("://d.facdn.net/art/", "://d.facdn.net/download/art/", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsTargetMediaRequest(string requestUri, string targetMediaUrl) {
		if (!TryGetCdnFileName(requestUri, out string reqName)) {
			return false;
		}
		if (TryGetCdnFileName(targetMediaUrl, out string targetName)
			&& string.Equals(reqName, targetName, StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		return string.Equals(NormalizeCdnPath(requestUri), NormalizeCdnPath(targetMediaUrl), StringComparison.OrdinalIgnoreCase);
	}

	private static bool TryGetCdnFileName(string url, out string fileName) {
		fileName = string.Empty;
		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) {
			return false;
		}
		if (!uri.Host.Contains("furaffinity.net", StringComparison.OrdinalIgnoreCase)
			&& !uri.Host.Contains("facdn.net", StringComparison.OrdinalIgnoreCase)) {
			return false;
		}
		if (!uri.AbsolutePath.Contains("/art/", StringComparison.OrdinalIgnoreCase)) {
			return false;
		}
		fileName = Path.GetFileName(uri.AbsolutePath);
		return !string.IsNullOrWhiteSpace(fileName);
	}

	private static string NormalizeCdnPath(string url) =>
		Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
			? uri.AbsolutePath.Replace("/download/art/", "/art/", StringComparison.OrdinalIgnoreCase)
			: url;
}
