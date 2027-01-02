using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.FurAffinity.Models;
using YiffBrowser.FurAffinity.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.FurAffinity.Views;

public partial class FaImageLightboxOverlay : UserControl {
	private FaLightboxRequest? currentRequest;
	private byte[]? currentBytes;
	private BitmapImage? currentBitmap;
	private CancellationTokenSource? loadCts;

	public event EventHandler? CloseRequested;
	public event EventHandler<FaLightboxRequest>? SaveRequested;
	public event EventHandler<FaLightboxRequest>? OpenPostRequested;

	public FaImageLightboxOverlay() => InitializeComponent();

	public async Task OpenAsync(
		FaLightboxRequest request,
		IFaDownloadIndexService indexService,
		IFaWorkerHost? workerHost) {
		currentRequest = request;
		currentBytes = null;
		currentBitmap = null;
		Viewer.Clear();
		ErrorTextBlock.Visibility = Visibility.Collapsed;
		SetLoading(true);

		TitleTextBlock.Text = string.IsNullOrWhiteSpace(request.Title) ? $"#{request.SubmissionId}" : request.Title;
		MetaTextBlock.Text = string.IsNullOrWhiteSpace(request.Artist)
			? $"#{request.SubmissionId}"
			: $"@{request.Artist} · #{request.SubmissionId}";
		SetStatus(LocalizationService.Instance.GetString(LocKeys.FurAffinity_Lightbox_Loading));

		loadCts?.Cancel();
		loadCts?.Dispose();
		loadCts = new CancellationTokenSource();
		CancellationToken token = loadCts.Token;

		Focus();

		try {
			string? localPath = indexService.TryResolveExistingFilePath(request.SubmissionId);
			if (!string.IsNullOrWhiteSpace(localPath) && File.Exists(localPath)) {
				byte[] diskBytes = await File.ReadAllBytesAsync(localPath, token);
				ApplyImageBytes(diskBytes, Path.GetFileName(localPath));
				return;
			}

			byte[]? fetched = null;
			string? mediaUrl = request.MediaUrl;

			if (!string.IsNullOrWhiteSpace(mediaUrl) && workerHost != null) {
				fetched = await workerHost.FetchImageBytesAsync(mediaUrl, token);
			}

			if (fetched == null && workerHost != null && !string.IsNullOrWhiteSpace(request.PageUrl)) {
				(FaMediaParseResult? parsed, byte[]? captured) = await workerHost.LoadSubmissionForPreviewAsync(request.PageUrl, token);
				if (captured is { Length: > 0 }) {
					fetched = captured;
					mediaUrl = parsed?.Url ?? request.PageUrl;
				} else if (parsed != null && !string.IsNullOrWhiteSpace(parsed.Url)) {
					mediaUrl = parsed.Url;
					fetched = await workerHost.FetchImageBytesAsync(mediaUrl, token);
				} else if (parsed != null && !string.IsNullOrWhiteSpace(parsed.PreviewUrl)) {
					mediaUrl = parsed.PreviewUrl;
					fetched = await workerHost.FetchImageBytesAsync(mediaUrl, token);
				}
			}

			if (fetched == null && workerHost != null && !string.IsNullOrWhiteSpace(request.PreviewUrl)) {
				mediaUrl = request.PreviewUrl;
				fetched = await workerHost.FetchImageBytesAsync(request.PreviewUrl, token);
			}

			if (token.IsCancellationRequested) {
				return;
			}

			if (fetched is { Length: > 0 }) {
				ApplyImageBytes(fetched, mediaUrl ?? request.PreviewUrl ?? "WebView2");
			} else {
				ShowError(LocalizationService.Instance.GetString(LocKeys.FurAffinity_Lightbox_LoadFailed));
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			ShowError(ex.Message);
		} finally {
			SetLoading(false);
		}
	}

	private void ApplyImageBytes(byte[] bytes, string sourceLabel) {
		using MemoryStream ms = new(bytes);
		BitmapImage bitmap = new();
		bitmap.BeginInit();
		bitmap.CacheOption = BitmapCacheOption.OnLoad;
		bitmap.StreamSource = ms;
		bitmap.EndInit();
		bitmap.Freeze();

		currentBytes = bytes;
		currentBitmap = bitmap;
		Viewer.SetBitmapImage(bitmap);
		SetLoading(false);
		ErrorTextBlock.Visibility = Visibility.Collapsed;
		SetStatus($"{bitmap.PixelWidth}×{bitmap.PixelHeight} · {bytes.Length / 1024.0:F0} KB · {sourceLabel}");
	}

	private void ShowError(string message) {
		SetLoading(false);
		ErrorTextBlock.Text = message;
		ErrorTextBlock.Visibility = Visibility.Visible;
		SetStatus(message);
	}

	public void Reset() {
		loadCts?.Cancel();
		SetLoading(false);
		currentRequest = null;
		currentBytes = null;
		currentBitmap = null;
		Viewer.Clear();
	}

	private void SetLoading(bool isLoading) {
		LoadingIndicator.IsIndeterminate = isLoading;
		LoadingIndicator.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
	}

	private void SetStatus(string text) {
		StatusTextBlock.Text = text;
		StatusTextBlock.ToolTip = text;
	}

	private void CopyImage_Click(object sender, RoutedEventArgs e) {
		bool ok = currentBytes is { Length: > 0 }
			? FaClipboardHelper.TryCopyImageBytes(currentBytes)
			: FaClipboardHelper.TryCopyBitmap(currentBitmap);
		if (ok) {
			SetStatus(LocalizationService.Instance.GetString(LocKeys.FurAffinity_Lightbox_Copied));
		}
	}

	private void SaveToQueue_Click(object sender, RoutedEventArgs e) {
		if (currentRequest != null) {
			SaveRequested?.Invoke(this, currentRequest);
		}
	}

	private void OpenPost_Click(object sender, RoutedEventArgs e) {
		if (currentRequest != null) {
			OpenPostRequested?.Invoke(this, currentRequest);
			CloseRequested?.Invoke(this, EventArgs.Empty);
		}
	}

	private void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

	private void Overlay_KeyDown(object sender, KeyEventArgs e) {
		if (e.Key == Key.Escape) {
			CloseRequested?.Invoke(this, EventArgs.Empty);
			e.Handled = true;
		} else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control) {
			CopyImage_Click(sender, e);
			e.Handled = true;
		} else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.None) {
			SaveToQueue_Click(sender, e);
			e.Handled = true;
		}
	}
}
