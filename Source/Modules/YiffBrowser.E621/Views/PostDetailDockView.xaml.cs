using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;

namespace YiffBrowser.E621.Views;

public partial class PostDetailDockView : UserControl, INotifyPropertyChanged {
	public event PropertyChangedEventHandler? PropertyChanged;
	private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

	public ModuleType? ModuleType {
		get => (ModuleType?)GetValue(ModuleTypeProperty);
		set => SetValue(ModuleTypeProperty, value);
	}

	public static readonly DependencyProperty ModuleTypeProperty = DependencyProperty.Register(
		nameof(ModuleType),
		typeof(ModuleType?),
		typeof(PostDetailDockView),
		new PropertyMetadata(null, OnModuleTypeChanged)
	);

	private static void OnModuleTypeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostDetailDockView view) {
			if (view.IsLoaded) {
				view.SubscribeUserService();
			}
			view.RaiseCommentUi();
			view.LoadCommentsIfVisible();
		}
	}

	public int SelectedTabIndex {
		get => (int)GetValue(SelectedTabIndexProperty);
		set => SetValue(SelectedTabIndexProperty, value);
	}

	public static readonly DependencyProperty SelectedTabIndexProperty = DependencyProperty.Register(
		nameof(SelectedTabIndex),
		typeof(int),
		typeof(PostDetailDockView),
		new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault)
	);

	public int CommentsTabRequest {
		get => (int)GetValue(CommentsTabRequestProperty);
		set => SetValue(CommentsTabRequestProperty, value);
	}

	public static readonly DependencyProperty CommentsTabRequestProperty = DependencyProperty.Register(
		nameof(CommentsTabRequest),
		typeof(int),
		typeof(PostDetailDockView),
		new PropertyMetadata(0, OnCommentsTabRequestChanged)
	);

	private static void OnCommentsTabRequestChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostDetailDockView view && (int)e.NewValue > 0 && !Equals(e.OldValue, e.NewValue)) {
			view.RequestCommentsTab();
		}
	}

	private bool selectCommentsPending;

	private void RequestCommentsTab() {
		selectCommentsPending = true;
		if (DataContext is PostDetailViewModel detail) {
			detail.EnsureRightDockVisible();
		}
		TrySelectCommentsTab();
		Dispatcher.BeginInvoke(TrySelectCommentsTab, DispatcherPriority.Loaded);
		Dispatcher.BeginInvoke(TrySelectCommentsTab, DispatcherPriority.Input);
		Dispatcher.BeginInvoke(TrySelectCommentsTab, DispatcherPriority.ContextIdle);
	}

	private void TrySelectCommentsTab() {
		if (!selectCommentsPending || CommentsTab == null) {
			return;
		}

		CommentsTab.IsSelected = true;

		// Collapsed detail (or first layout) can reset TabControl back to Description.
		// Keep retrying until the dock is actually visible and the comments tab sticks.
		if (!IsVisible || ActualHeight < 1 || !CommentsTab.IsSelected) {
			return;
		}

		selectCommentsPending = false;
		LoadCommentsIfVisible();
	}

	public E621Post Post {
		get => (E621Post)GetValue(PostProperty);
		set => SetValue(PostProperty, value);
	}

	public static readonly DependencyProperty PostProperty = DependencyProperty.Register(
		nameof(Post),
		typeof(E621Post),
		typeof(PostDetailDockView),
		new PropertyMetadata(null, OnPostChanged)
	);

	private static void OnPostChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) {
		if (d is PostDetailDockView view) {
			view.Raise(nameof(Description));
			view.Raise(nameof(SourceTitle));
			view.Raise(nameof(SourceURLs));
			view.Raise(nameof(HasRelations));
			view.Raise(nameof(HasPools));
			view.commentsLoadedForPostId = 0;
			view.ClearComments();
			view.UpdateRelations();
			view.UpdatePalette();
			view.LoadCommentsIfVisible();
		}
	}

	public string Description => Post?.Description.NotBlankCheck() ?? "No Description";
	public string[] SourceURLs => Post?.Sources?.ToArray() ?? [];

	public string SourceTitle {
		get {
			if (SourceURLs.IsEmpty()) {
				return "No Source";
			} else if (SourceURLs.Length == 1) {
				return "Source";
			} else {
				return "Sources";
			}
		}
	}

	public ObservableCollection<E621CommentViewModel> Comments { get; } = [];
	public ObservableCollection<RelationNeighborItem> ParentItems { get; } = [];
	public ObservableCollection<RelationNeighborItem> ChildItems { get; } = [];
	public ObservableCollection<PoolChipItem> PoolItems { get; } = [];
	public ObservableCollection<PaletteSwatch> PaletteSwatches { get; } = [];

	public bool HasPalette => PaletteSwatches.Count > 0;

	public string? PaletteCopiedHint {
		get => paletteCopiedHint;
		private set {
			if (paletteCopiedHint != value) {
				paletteCopiedHint = value;
				Raise(nameof(PaletteCopiedHint));
			}
		}
	}
	private string? paletteCopiedHint;
	private CancellationTokenSource? palette_cts;
	private DispatcherTimer? paletteHintTimer;

	public bool HasComments => Comments.Count > 0;
	public bool IsCommentsEmpty => !LoadingStatus.ShowLoading && Comments.Count == 0 && string.IsNullOrEmpty(LoadingStatus.ErrorMessage);
	public int DisplayCommentCount => Math.Max(Post?.CommentCount ?? 0, Comments.Count);
	public bool IsLoggedIn => ModuleType is ModuleType moduleType && E621UserService.GetUserService(moduleType).LoggedInUser != null;
	public bool HasMoreComments { get; private set; }
	public bool CanPostComment => IsLoggedIn && DraftComment.IsNotBlank() && !isPostingComment;

	private string draftComment = string.Empty;
	public string DraftComment {
		get => draftComment;
		set {
			if (draftComment == value) {
				return;
			}

			draftComment = value;
			Raise(nameof(DraftComment));
			Raise(nameof(CanPostComment));
		}
	}

	private string? commentPostError;
	public string? CommentPostError {
		get => commentPostError;
		set {
			commentPostError = value;
			Raise(nameof(CommentPostError));
		}
	}

	public bool HasRelations => ParentItems.Count > 0 || ChildItems.Count > 0;
	public bool HasPools => PoolItems.Count > 0;

	public LoadingStatus LoadingStatus { get; } = new();
	public LoadingStatus RelationsLoadingStatus { get; } = new();

	private CancellationTokenSource? comment_cts;
	private CancellationTokenSource? relations_cts;
	private E621UserService? subscribedUserService;
	private int commentsPage;
	private bool isPostingComment;
	private const int CommentPageSize = 75;
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(PostDetailDockView));

	private void SubscribeUserService() {
		E621UserService? target = ModuleType is ModuleType moduleType ? E621UserService.GetUserService(moduleType) : null;
		if (ReferenceEquals(subscribedUserService, target)) {
			return;
		}
		UnsubscribeUserService();
		subscribedUserService = target;
		if (subscribedUserService != null) {
			subscribedUserService.LoginChanged += OnUserLoginChanged;
		}
	}

	private void UnsubscribeUserService() {
		if (subscribedUserService != null) {
			subscribedUserService.LoginChanged -= OnUserLoginChanged;
			subscribedUserService = null;
		}
	}

	private void OnUserLoginChanged(E621User? user, E621Post? avatar) => RaiseCommentUi();

	private static void CancelAndDisposeCts(ref CancellationTokenSource? cts) {
		if (cts is { } oldCts) {
			cts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
	}

	private void DockTabs_SelectionChanged(object sender, SelectionChangedEventArgs e) {
		if (selectCommentsPending && CommentsTab is { IsSelected: false }) {
			Dispatcher.BeginInvoke(TrySelectCommentsTab, DispatcherPriority.Input);
		}
		LoadCommentsIfVisible();
	}

	private int commentsLoadedForPostId;

	private void LoadCommentsIfVisible() {
		if (CommentsTab is { IsSelected: true }) {
			LoadComments();
		}
	}

	private void ClearComments() {
		CancelAndDisposeCts(ref comment_cts);
		foreach (E621CommentViewModel item in Comments) {
			item.Dispose();
		}
		Comments.Clear();
		commentsPage = 0;
		HasMoreComments = false;
		CommentPostError = null;
		DraftComment = string.Empty;
		LoadingStatus.Done();
		RaiseCommentUi();
	}

	private void RaiseCommentUi() {
		Raise(nameof(HasComments));
		Raise(nameof(IsCommentsEmpty));
		Raise(nameof(DisplayCommentCount));
		Raise(nameof(IsLoggedIn));
		Raise(nameof(HasMoreComments));
		Raise(nameof(CanPostComment));
	}

	private async void LoadComments() {
		if (ModuleType is null || Post is null) {
			return;
		}

		if (commentsLoadedForPostId == Post.ID) {
			RaiseCommentUi();
			return;
		}

		await LoadCommentsPageAsync(replace: true);
	}

	private async void LoadMoreComments_Click(object sender, RoutedEventArgs e) {
		if (HasMoreComments && !isLoadingComments) {
			await LoadCommentsPageAsync(replace: false);
		}
	}

	private bool isLoadingComments;

	private async Task LoadCommentsPageAsync(bool replace) {
		E621Post? targetPost = Post;
		if (ModuleType is not ModuleType moduleType || targetPost is null) {
			return;
		}

		CancelAndDisposeCts(ref comment_cts);
		CancellationTokenSource newCts = new();
		comment_cts = newCts;
		CancellationToken token = newCts.Token;

		int requestedPage = replace ? 1 : commentsPage + 1;
		isLoadingComments = true;
		try {
			LoadingStatus.Initialize();
			RaiseCommentUi();

			if (replace) {
				foreach (E621CommentViewModel item in Comments) {
					item.Dispose();
				}
				Comments.Clear();
				commentsPage = 0;
				HasMoreComments = false;
			}

			E621Comment[] comments = await E621API.GetAPI(moduleType)
				.GetCommentsAsync(targetPost.ID, requestedPage, CommentPageSize, token);

			token.ThrowIfCancellationRequested();
			if (!ReferenceEquals(Post, targetPost) || ModuleType != moduleType) {
				return;
			}

			// Comments posted meanwhile shift page offsets, so the next page can repeat entries.
			HashSet<int> known = [.. Comments.Select(c => c.Comment.Id)];
			foreach (E621Comment item in comments) {
				if (known.Add(item.Id)) {
					Comments.Add(new E621CommentViewModel(item, moduleType));
				}
			}

			commentsPage = requestedPage;
			HasMoreComments = comments.Length >= CommentPageSize;
			if (targetPost.CommentCount < Comments.Count) {
				targetPost.CommentCount = Comments.Count;
			}

			if (!token.IsCancellationRequested) {
				commentsLoadedForPostId = targetPost.ID;
				LoadingStatus.Done();
				RaiseCommentUi();
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!token.IsCancellationRequested && ReferenceEquals(Post, targetPost)) {
				LoadingStatus.ErrorClose(ex.Message);
				Log.Error(ex, "Failed to load comments");
				RaiseCommentUi();
			}
		} finally {
			if (ReferenceEquals(comment_cts, newCts)) {
				isLoadingComments = false;
			}
		}
	}

	private async void PostComment_Click(object sender, RoutedEventArgs e) {
		E621Post? targetPost = Post;
		if (!CanPostComment || ModuleType is not ModuleType moduleType || targetPost is null) {
			return;
		}

		string body = DraftComment.Trim();
		isPostingComment = true;
		CommentPostError = null;
		Raise(nameof(CanPostComment));
		try {
			E621Comment? created = await E621API.GetAPI(moduleType)
				.PostCommentAsync(targetPost.ID, body);
			if (created == null) {
				if (ReferenceEquals(Post, targetPost)) {
					CommentPostError = "Failed to post comment.";
				}
				return;
			}

			targetPost.CommentCount = Math.Max(targetPost.CommentCount + 1, ReferenceEquals(Post, targetPost) ? Comments.Count + 1 : targetPost.CommentCount + 1);
			if (ReferenceEquals(Post, targetPost)) {
				Comments.Insert(0, new E621CommentViewModel(created, moduleType));
				DraftComment = string.Empty;
				RaiseCommentUi();
			}
		} catch (Exception ex) {
			if (ReferenceEquals(Post, targetPost)) {
				CommentPostError = ex.Message;
			}
			Log.Error(ex, "Failed to post comment");
		} finally {
			isPostingComment = false;
			Raise(nameof(CanPostComment));
		}
	}

	private async void UpdateRelations() {
		ParentItems.Clear();
		ChildItems.Clear();
		PoolItems.Clear();
		Raise(nameof(HasRelations));
		Raise(nameof(HasPools));

		// Snapshot before any await: Post is a DP and can become null while we load
		// (switch post / close detail), which used to NRE on the continuation.
		E621Post? post = Post;
		if (ModuleType is null || post is null) {
			return;
		}

		foreach (int poolId in post.Pools ?? []) {
			PoolItems.Add(new PoolChipItem(poolId));
		}
		Raise(nameof(HasPools));

		CancelAndDisposeCts(ref relations_cts);
		CancellationTokenSource cts = new();
		relations_cts = cts;
		CancellationToken token = cts.Token;

		try {
			RelationsLoadingStatus.Initialize();
			E621API api = E621API.GetAPI(ModuleType.Value);

			int? parentId = post.Relationships?.ParentId is int pid and > 0 ? pid : null;
			List<int> childIds = (post.Relationships?.Children ?? [])
				.Where(id => id is int and > 0)
				.Select(id => id!.Value)
				.ToList();

			List<int> ids = [];
			if (parentId is int p) {
				ids.Add(p);
			}
			ids.AddRange(childIds);

			if (ids.Count == 0) {
				RelationsLoadingStatus.Done();
				Raise(nameof(HasRelations));
				return;
			}

			E621Post[] posts = await api.GetPostsByIdsAsync(ids, token);
			token.ThrowIfCancellationRequested();

			// User already moved on to another post — drop this result.
			if (!ReferenceEquals(Post, post)) {
				return;
			}

			Dictionary<int, E621Post> map = posts
				.GroupBy(p => p.ID)
				.ToDictionary(g => g.Key, g => g.First());

			if (parentId is int resolvedParent && map.TryGetValue(resolvedParent, out E621Post? parentPost)) {
				ParentItems.Add(new RelationNeighborItem(parentPost, "Parent"));
			}
			foreach (int cid in childIds) {
				if (map.TryGetValue(cid, out E621Post? childPost)) {
					ChildItems.Add(new RelationNeighborItem(childPost, "Child"));
				}
			}

			RelationsLoadingStatus.Done();
			Raise(nameof(HasRelations));
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!token.IsCancellationRequested) {
				RelationsLoadingStatus.Error(ex.Message);
				Debug.WriteLine(ex);
			}
		}
	}

	private E621MainViewModel? GetMainViewModel() {
		if (DataContext is PostDetailViewModel detail) {
			return detail.ParentViewModel?.TabItem.ParentViewModel;
		}

		DependencyObject? current = this;
		while (current != null) {
			if (current is FrameworkElement { DataContext: PostDetailViewModel vm }) {
				return vm.ParentViewModel?.TabItem.ParentViewModel;
			}
			current = VisualTreeHelper.GetParent(current);
		}
		return null;
	}

	private void OpenRelationsGraph_Click(object sender, RoutedEventArgs e) {
		if (Post == null) {
			return;
		}
		GetMainViewModel()?.OpenRelationsTab(Post.ID);
	}

	private void RelationNeighbor_Click(object sender, MouseButtonEventArgs e) {
		if (sender is FrameworkElement { DataContext: RelationNeighborItem item } && item.Post.ID > 0) {
			GetMainViewModel()?.OpenRelationsTab(item.Post.ID);
		}
	}

	private void PoolChip_Click(object sender, RoutedEventArgs e) {
		if (sender is FrameworkElement { DataContext: PoolChipItem chip }) {
			GetMainViewModel()?.OpenPoolTab(chip.PoolId);
		}
	}

	private async void UpdatePalette() {
		PaletteSwatches.Clear();
		PaletteCopiedHint = null;
		Raise(nameof(HasPalette));

		E621Post? post = Post;
		string? url = post?.Preview?.URL.NotBlankCheck() ?? post?.Sample?.URL.NotBlankCheck();
		CancelAndDisposeCts(ref palette_cts);
		if (post is null || url.IsBlank()) {
			return;
		}

		CancellationTokenSource cts = new();
		palette_cts = cts;
		CancellationToken token = cts.Token;

		try {
			List<PaletteSwatch> swatches = await ColorPaletteHelper.ExtractFromUrlAsync(url!, maxColors: 5, token);
			if (token.IsCancellationRequested || !ReferenceEquals(Post, post)) {
				return;
			}

			foreach (PaletteSwatch swatch in swatches) {
				PaletteSwatches.Add(swatch);
			}
			Raise(nameof(HasPalette));
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			Debug.WriteLine(ex);
		}
	}

	private void PaletteSwatch_Click(object sender, RoutedEventArgs e) {
		if (sender is FrameworkElement { DataContext: PaletteSwatch swatch }) {
			swatch.Hex.CopyToClipboard();
			ShowPaletteCopiedHint($"Copied {swatch.Hex}");
			GetMainViewModel()?.ShowToast($"Copied color {swatch.Hex}");
		}
	}

	private void CopyAllPalette_Click(object sender, RoutedEventArgs e) {
		if (PaletteSwatches.Count == 0) {
			return;
		}
		string all = string.Join(", ", PaletteSwatches.Select(s => s.Hex));
		all.CopyToClipboard();
		ShowPaletteCopiedHint("Copied all");
		GetMainViewModel()?.ShowToast($"Copied {PaletteSwatches.Count} colors");
	}

	private void ShowPaletteCopiedHint(string text) {
		PaletteCopiedHint = text;
		paletteHintTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
		paletteHintTimer.Tick -= OnPaletteHintTimerTick;
		paletteHintTimer.Tick += OnPaletteHintTimerTick;
		paletteHintTimer.Stop();
		paletteHintTimer.Start();
	}

	private void OnPaletteHintTimerTick(object? sender, EventArgs e) {
		paletteHintTimer?.Stop();
		PaletteCopiedHint = null;
	}

	public PostDetailDockView() {
		InitializeComponent();
		Loaded += (_, _) => {
			SubscribeUserService();
			RaiseCommentUi();
			TrySelectCommentsTab();
		};
		Unloaded += (_, _) => {
			UnsubscribeUserService();
			ClearComments();
			CancelAndDisposeCts(ref relations_cts);
			CancelAndDisposeCts(ref palette_cts);
			paletteHintTimer?.Stop();
		};
		IsVisibleChanged += (_, e) => {
			if (e.NewValue is true) {
				TrySelectCommentsTab();
			}
		};
		SizeChanged += (_, _) => {
			if (selectCommentsPending && ActualHeight >= 1) {
				TrySelectCommentsTab();
			}
		};
	}
}

public sealed class RelationNeighborItem(E621Post post, string role) {
	public E621Post Post { get; } = post;
	public string Role { get; } = role;
	public string Title => $"#{Post.ID}";
	public string? PreviewUrl => Post.Preview?.URL;
}

public sealed class PoolChipItem {
	public int PoolId { get; }
	public string Label => $"Pool #{PoolId}";

	public PoolChipItem(int poolId) => PoolId = poolId;
}
