using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Views.Subs;

public partial class ImageDisplayer : UserControl, IPostDisplayer, INotifyPropertyChanged {

	public E621Post? Post {
		get => (E621Post)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(ImageDisplayer),
		new PropertyMetadata(null, OnPostChanged)
	);

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ImageDisplayer)d).Update();

	/// <summary>Site the post belongs to; notes are only fetched once it is known.</summary>
	public ModuleType? ModuleType {
		get => (ModuleType?)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType?),
		typeof(ImageDisplayer),
		new PropertyMetadata(null, OnModuleTypeChanged)
	);

	private static void OnModuleTypeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		ImageDisplayer displayer = (ImageDisplayer)d;
		if (displayer.Post is { } post && post.GetFileType().IsImage()) {
			displayer.ClearNotes();
			_ = displayer.LoadNotesAsync(post);
		}
	}

	public bool IsFileReady {
		get => (bool)GetValue(IsFileReadyProperty);
		private set => SetValue(IsFileReadyPropertyKey, value);
	}

	public static readonly DependencyPropertyKey IsFileReadyPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(IsFileReady),
		typeof(bool),
		typeof(ImageDisplayer),
		new PropertyMetadata(false)
	);

	public static readonly DependencyProperty IsFileReadyProperty = IsFileReadyPropertyKey.DependencyProperty;

	public LoadingStatus LoadingStatus {
		get => (LoadingStatus)GetValue(LoadingStatusProperty);
		private set => SetValue(LoadingStatusPropertyKey, value);
	}

	private static readonly DependencyPropertyKey LoadingStatusPropertyKey = DependencyProperty.RegisterReadOnly(
		nameof(LoadingStatus),
		typeof(LoadingStatus),
		typeof(ImageDisplayer),
		new PropertyMetadata(new LoadingStatus())
	);

	public static readonly DependencyProperty LoadingStatusProperty = LoadingStatusPropertyKey.DependencyProperty;

	public ObservableCollection<ImageNoteOverlay> Notes { get; } = [];

	private CancellationTokenSource? notesCts;
	private E621Note[] noteSource = [];
	private int noteOriginalWidth;
	private int noteOriginalHeight;
	private Rect lastNoteImageRect = Rect.Empty;

	public ImageDisplayer() {
		InitializeComponent();
		Loaded += (_, _) => RestoreAfterLoad();
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				RestoreAfterLoad();
			}
		};
	}

	private void RestoreAfterLoad() {
		if (Post is null) {
			return;
		}

		if (ImageViewer.BitmapImage == null && ImageViewer.GifImage == null) {
			Update();
		}
	}

	private void Update() => Update(Post);

	private long fileSize = 0;

	private BitmapCacheItem? preview;
	private BitmapCacheItem? sample;
	private BitmapCacheItem? file;

	private static bool LoadSample =>
		AppSettingsService.Instance.Model.PreviewQuality == PreviewQuality.Sample;

	public void Update(E621Post? post) {
		Unbind();
		ClearNotes();

		if (post is null || !post.GetFileType().IsImage()) {
			preview = sample = file = null;
			ImageViewer.Clear();
			return;
		}

		_ = LoadNotesAsync(post);
		LoadingStatus.Initialize();

		IsFileReady = false;
		fileSize = post.File?.Size ?? 0;

		preview = GetCache(post, E621MediaCacheKeys.Preview, post.Preview?.URL);
		sample = LoadSample ? GetCache(post, E621MediaCacheKeys.Sample, post.Sample?.URL) : null;
		file = GetCache(post, E621MediaCacheKeys.File, post.File?.URL);

		Bind();

		// Show preview/sample already cached from the post card while the full file loads.
		if (!ShowBestAvailable()) {
			ImageViewer.Clear();
		}

		// HasDecodedImage only means the BitmapImage object exists; it may still be downloading.
		if (file?.HasCompleted == true) {
			LoadingStatus.Done();
			IsFileReady = true;
			return;
		}

		if (preview != null && !preview.HasCompleted) {
			preview.Initialize(MediaDownloadPriority.Critical);
			return;
		}

		ContinueAfterPreview();
	}

	private static BitmapCacheItem? GetCache(E621Post post, string variant, string? url) {
		if (url.IsBlank()) {
			return null;
		}
		BitmapCacheItem item = BitmapCacheService.Get(url, E621MediaCacheKeys.For(post, variant, url));
		return item.IsNull ? null : item;
	}

	private static bool HasDecodedImage(BitmapCacheItem? item) => item != null && (item.Image != null || item.GifImage != null);

	private void Unbind() {
		preview?.Updated -= Preview_Updated;
		sample?.Updated -= Sample_Updated;
		file?.Updated -= File_Updated;
	}

	private void Bind() {
		preview?.Updated += Preview_Updated;
		sample?.Updated += Sample_Updated;
		file?.Updated += File_Updated;
	}

	private bool ShowBestAvailable() {
		if (HasDecodedImage(file)) {
			SetImageContent(file!);
			return true;
		}
		if (LoadSample && HasDecodedImage(sample)) {
			SetImageContent(sample!);
			return true;
		}
		if (HasDecodedImage(preview)) {
			SetImageContent(preview!);
			return true;
		}
		return false;
	}

	private void ContinueAfterPreview() {
		if (sample != null && !sample.HasCompleted) {
			sample.Initialize(MediaDownloadPriority.Critical);
			return;
		}

		file?.Initialize(MediaDownloadPriority.Critical);
	}

	private void Preview_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!CheckAccess()) {
			Dispatcher.Invoke(Preview_Updated, DispatcherPriority.Normal, sender, args);
			return;
		}
		if (!args.HasCompleted) {
			return;
		}

		if (!HasDecodedImage(sample) && !HasDecodedImage(file)) {
			SetImageContent(sender);
		}

		ContinueAfterPreview();
	}

	private void Sample_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!CheckAccess()) {
			Dispatcher.Invoke(Sample_Updated, DispatcherPriority.Normal, sender, args);
			return;
		}
		if (!args.HasCompleted) {
			return;
		}

		if (!HasDecodedImage(file)) {
			SetImageContent(sender);
		}

		file?.Initialize(MediaDownloadPriority.Critical);

		if (file?.HasCompleted == true) {
			SetImageContent(file);
			LoadingStatus.Done();
			IsFileReady = true;
		}
	}

	private void File_Updated(BitmapCacheItem sender, CacheLoadingModel args) {
		if (!CheckAccess()) {
			Dispatcher.Invoke(File_Updated, DispatcherPriority.Normal, sender, args);
			return;
		}
		if (args.HasCompleted) {
			LoadingStatus.Done();
			if (HasDecodedImage(sender)) {
				SetImageContent(sender);
				IsFileReady = true;
			}
		} else if (args.HasError) {
			LoadingStatus.Error($"Loading Error : {args.Exception?.Message}");
		} else {
			double progress = args.Progress / 100d;
			long downloaded = (long)(fileSize * (args.Progress / 100d));
			string downloadInfo = $"{downloaded.FileSizeToKB()} / {fileSize.FileSizeToKB()}";

			LoadingStatus.SetProgress(progress, downloadInfo);
		}
	}

	private void SetImageContent(BitmapCacheItem item) {
		void Apply() {
			if (item.IsGif && item.GifImage != null) {
				ImageViewer.SetGifImage(item.GifImage);
			} else if (item.Image != null) {
				ImageViewer.SetBitmapImage(item.Image);
			}
		}

		if (CheckAccess()) {
			Apply();
		} else {
			Dispatcher.Invoke(Apply);
		}
	}

	private DelegateCommand? reloadCommand;
	public IDelegateCommand ReloadCommand => reloadCommand ??= new(Reload);
	private void Reload() {
		file?.Clear();
		Update();
	}

	private DelegateCommand? fitToWindowCommand;
	public IDelegateCommand FitToWindowCommand => fitToWindowCommand ??= new(ImageViewer.Initialize);

	private DelegateCommand? actualSizeCommand;
	public IDelegateCommand ActualSizeCommand => actualSizeCommand ??= new(ImageViewer.Actual);

	private DelegateCommand? copyImageCommand;
	public IDelegateCommand CopyImageCommand => copyImageCommand ??= new(CopyImage, CanCopyImage);
	private void CopyImage() {
		if (ImageViewer.BitmapImage is { } bitmap) {
			Clipboard.SetImage(bitmap);
		}
	}
	// Gifs are played through GifImage and have no single BitmapSource to hand over.
	private bool CanCopyImage() => ImageViewer.BitmapImage != null;

	private void ImageViewer_MouseDoubleClick(object sender, MouseButtonEventArgs e) {
		ImageViewer.ToggleFitOrActual();
		e.Handled = true;
	}

	private void ImageViewer_MouseUp(object sender, MouseButtonEventArgs e) {
		if (e.ChangedButton == MouseButton.Middle) {
			ImageViewer.Initialize();
			e.Handled = true;
		}
	}

	private void ClearNotes() {
		notesCts?.Cancel();
		noteSource = [];
		noteOriginalWidth = 0;
		noteOriginalHeight = 0;
		lastNoteImageRect = Rect.Empty;
		Notes.Clear();
		SetNotesLayoutHook(false);
		RaiseNotesUi();
	}

	private bool notesLayoutHooked;

	/// <summary>LayoutUpdated fires for every layout pass in the window, so only listen while notes exist.</summary>
	private void SetNotesLayoutHook(bool on) {
		if (on == notesLayoutHooked) {
			return;
		}

		notesLayoutHooked = on;
		if (on) {
			ImageViewer.LayoutUpdated += ImageViewer_LayoutUpdated;
		} else {
			ImageViewer.LayoutUpdated -= ImageViewer_LayoutUpdated;
		}
	}

	private void ImageViewer_LayoutUpdated(object? sender, EventArgs e) => RelayoutNotes();

	private async Task LoadNotesAsync(E621Post post) {
		if (!post.HasNotes || ModuleType is not ModuleType moduleType) {
			return;
		}

		notesCts?.Cancel();
		CancellationTokenSource cts = new();
		notesCts = cts;

		noteOriginalWidth = post.File?.Width ?? 0;
		noteOriginalHeight = post.File?.Height ?? 0;

		try {
			E621Note[] notes = await E621API.GetAPI(moduleType).GetNotesAsync(post.ID, cts.Token);
			if (cts.IsCancellationRequested || !ReferenceEquals(Post, post)) {
				return;
			}

			noteSource = [.. notes.Where(n => n.IsActive && n.Width > 0 && n.Height > 0)];
			SetNotesLayoutHook(noteSource.Length > 0);
			RaiseNotesUi();
			RelayoutNotes();
		} catch (OperationCanceledException) {
		} catch (Exception) {
			if (!cts.IsCancellationRequested) {
				noteSource = [];
				Notes.Clear();
				SetNotesLayoutHook(false);
				RaiseNotesUi();
			}
		}
	}

	private void RelayoutNotes() {
		if (!ShowNotes || noteSource.Length == 0 || noteOriginalWidth < 1 || noteOriginalHeight < 1) {
			if (Notes.Count > 0) {
				Notes.Clear();
			}

			lastNoteImageRect = Rect.Empty;
			return;
		}

		Rect image = ImageViewer.GetDisplayedImageRect();
		if (image.IsEmpty || image.Width < 1 || image.Height < 1) {
			return;
		}

		if (image == lastNoteImageRect && Notes.Count == noteSource.Length) {
			return;
		}

		lastNoteImageRect = image;

		double sx = image.Width / noteOriginalWidth;
		double sy = image.Height / noteOriginalHeight;

		while (Notes.Count > noteSource.Length) {
			Notes.RemoveAt(Notes.Count - 1);
		}

		for (int i = 0; i < noteSource.Length; i++) {
			E621Note note = noteSource[i];
			double left = image.X + (note.X * sx);
			double top = image.Y + (note.Y * sy);
			double width = Math.Max(8, note.Width * sx);
			double height = Math.Max(8, note.Height * sy);
			string body = NoteText.ToPlainText(note.Body);

			if (i < Notes.Count) {
				Notes[i].Update(left, top, width, height, body);
			} else {
				Notes.Add(new ImageNoteOverlay(left, top, width, height, body));
			}
		}
	}

	public bool HasNotes => noteSource.Length > 0;

	public int NoteCount => noteSource.Length;

	public bool ShowNotes {
		get => AppSettingsService.Instance.Model.ShowImageNotes;
		set {
			if (AppSettingsService.Instance.Model.ShowImageNotes == value) {
				return;
			}

			AppSettingsService.Instance.Model.ShowImageNotes = value;
			AppSettingsService.Instance.SaveSettings();
			lastNoteImageRect = Rect.Empty;
			RelayoutNotes();
			RaiseNotesUi();
		}
	}

	private void RaiseNotesUi() {
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNotes)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NoteCount)));
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowNotes)));
	}

	public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>e621 note bodies are a small HTML subset; tooltips need plain text.</summary>
internal static partial class NoteText {
	[GeneratedRegex(@"<\s*br\s*/?\s*>|</\s*p\s*>", RegexOptions.IgnoreCase)]
	private static partial Regex LineBreak();

	[GeneratedRegex(@"<[^>]*>")]
	private static partial Regex Tag();

	public static string ToPlainText(string? body) {
		if (string.IsNullOrWhiteSpace(body)) {
			return string.Empty;
		}

		string text = LineBreak().Replace(body, "\n");
		text = Tag().Replace(text, string.Empty);
		return WebUtility.HtmlDecode(text).Trim();
	}
}

public sealed class ImageNoteOverlay : BindableBase {
	public ImageNoteOverlay(double left, double top, double width, double height, string body) {
		Update(left, top, width, height, body);
	}

	public double Left {
		get => GetProperty(() => Left);
		private set => SetProperty(() => Left, value);
	}

	public double Top {
		get => GetProperty(() => Top);
		private set => SetProperty(() => Top, value);
	}

	public double Width {
		get => GetProperty(() => Width);
		private set => SetProperty(() => Width, value);
	}

	public double Height {
		get => GetProperty(() => Height);
		private set => SetProperty(() => Height, value);
	}

	public string Body {
		get => GetProperty(() => Body);
		private set => SetProperty(() => Body, value);
	}

	public void Update(double left, double top, double width, double height, string body) {
		Left = left;
		Top = top;
		Width = width;
		Height = height;
		Body = body;
	}
}
