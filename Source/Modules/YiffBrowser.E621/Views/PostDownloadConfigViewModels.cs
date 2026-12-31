using DevExpress.Mvvm;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using System.Diagnostics;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Utilities;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal abstract class DownloadConfigViewModel : BindableBase, IDisposable {
	private readonly IE621ProfileService profileService;

	public required PostsViewModel ParentViewModel { get; init; }

	public LoadingStatus LoadingStatus_GetPosts { get; } = new();

	private CancellationTokenSource? cts;

	public required string[] Tags { get; init; }

	public required string AppSettingsDownloadFolder {
		get => GetProperty(() => AppSettingsDownloadFolder);
		set {
			if (SetProperty(() => AppSettingsDownloadFolder, value)) {
				RaiseDestinationFolder();
			}
		}
	}

	public bool UseCustomPath {
		get => GetProperty(() => UseCustomPath);
		set {
			SetProperty(() => UseCustomPath, value);
			RaiseDestinationFolder();
		}
	}

	public string CustomPath {
		get => GetProperty(() => CustomPath);
		set {
			SetProperty(() => CustomPath, value);
			RaiseDestinationFolder();

			profileService.Model.LastCustomDownloadPath = value;
			profileService.SaveSettings();
		}
	}

	public string DestinationFolder => UseCustomPath ? CustomPath : AppSettingsDownloadFolder;

	public bool HasDestinationFolder => DestinationFolder.IsNotBlank();

	public void RaiseDestinationFolder() {
		RaisePropertyChanged(() => DestinationFolder);
		RaisePropertyChanged(() => HasDestinationFolder);
		confirmCommand?.RaiseCanExecuteChanged();
	}

	public DownloadConfigViewModel(IE621ProfileService? profileService = null) {
		this.profileService = profileService ?? IoC.GetService<IE621ProfileService>();
		UseCustomPath = false;
		CustomPath = this.profileService.Model.LastCustomDownloadPath.SafeString();
	}

	private AsyncCommand? confirmCommand;
	public IDelegateCommand ConfirmCommand => confirmCommand ??= new(Confirm, CanConfirm);
	protected async Task Confirm() {
		try {
			CancelLoading();
			cts = new CancellationTokenSource();
			CancellationToken token = cts.Token;

			LoadingStatus_GetPosts.Initialize(LocalizationService.Instance.GetString(LocKeys.E621_Posts_DownloadOverlay_LoadingPosts));

			IEnumerable<E621Post> posts = await GetPostsAsync(token);
			token.ThrowIfCancellationRequested();
			AppSettingsModel settings = AppSettingsService.Instance.Model;
			string site = E621API.GetHost(ParentViewModel.ModuleType);
			IEnumerable<E621PostDownloadable> postsDownloadable = posts
				.Select(x => new E621PostDownloadable(
					x,
					site,
					DownloadGroupingHelper.ResolveSubDirectory(settings, Tags, x)))
				.Where(x => x.CanDownload);

			ParentViewModel.DownloadService.StartDownloads(postsDownloadable, DestinationFolder);

			ParentViewModel.DismissDownload();

			LoadingStatus_GetPosts.Done();
		} catch (OperationCanceledException) {
			LoadingStatus_GetPosts.Done();
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			LoadingStatus_GetPosts.ErrorClose(ex);
		}
	}

	protected virtual bool CanConfirm() => DestinationFolder.IsNotBlank();

	public IDelegateCommand CancelLoadingCommand => field ??= new DelegateCommand(CancelLoading, CanCancelLoading);
	private void CancelLoading() {
		if (CanCancelLoading()) {
			cts?.Cancel();
			cts?.Dispose();
			cts = null;
		}
	}
	private bool CanCancelLoading() => true;

	public virtual void Dispose() => CancelLoading();

	public virtual void Initialize() { }

	public abstract Task<IEnumerable<E621Post>> GetPostsAsync(CancellationToken token);
}

internal class DownloadSelectedViewModel(IE621ProfileService? profileService = null) : DownloadConfigViewModel(profileService) {
	public required IReadOnlyList<E621Post> Posts { get; init; }

	public override Task<IEnumerable<E621Post>> GetPostsAsync(CancellationToken token) => Task.FromResult<IEnumerable<E621Post>>(Posts);

	protected override bool CanConfirm() => base.CanConfirm() && Posts.IsNotEmpty();
}

internal class DownloadCurrentPageViewModel(IE621ProfileService? profileService = null) : DownloadConfigViewModel(profileService) {
	public required IReadOnlyList<E621Post> Posts { get; init; }

	public override Task<IEnumerable<E621Post>> GetPostsAsync(CancellationToken token) => Task.FromResult<IEnumerable<E621Post>>(Posts);

	protected override bool CanConfirm() => base.CanConfirm() && Posts.IsNotEmpty();
}

internal class CustomDownloadViewModel(E621API api, int pageLimit, IE621ProfileService? profileService = null) : DownloadConfigViewModel(profileService) {
	public required int CurrentPage { get; init; }

	public int? PoolId { get; init; }

	public int? SetId { get; init; }

	public int[]? OrderedPostIds { get; init; }

	public int FromPage {
		get => GetProperty(() => FromPage);
		set => SetProperty(() => FromPage, value);
	}

	public int ToPage {
		get => GetProperty(() => ToPage);
		set => SetProperty(() => ToPage, value);
	}

	/// <summary>Known page count, or 0 while unknown.</summary>
	public int MaxPage {
		get => GetProperty(() => MaxPage);
		set {
			SetProperty(() => MaxPage, value);
			RaisePropertyChanged(() => PageRangeMax);
			RaisePropertyChanged(() => MaxPageText);
		}
	}

	public bool IsMaxPageKnown {
		get => GetProperty(() => IsMaxPageKnown);
		set {
			SetProperty(() => IsMaxPageKnown, value);
			RaisePropertyChanged(() => PageRangeMax);
			RaisePropertyChanged(() => MaxPageText);
		}
	}

	public int PageRangeMax => MaxPage > 0 ? MaxPage : (IsMaxPageKnown ? 1 : PostsViewModel.SiteMaxPage);

	public string MaxPageText => MaxPage > 0 ? MaxPage.ToString() : (IsMaxPageKnown ? "0" : "?");

	public LoadingStatus LoadingStatus { get; } = new();

	private readonly CancellationTokenSource cts = new();
	private AsyncCommand? refreshMaxPageCommand;

	public override void Initialize() {
		base.Initialize();

		FromPage = 1;
		ToPage = 1;

		if ((!IsMaxPageKnown && MaxPage <= 0) || UsesOrderedIds) {
			_ = RefreshMaxPage();
		}
	}

	private bool UsesOrderedIds => PoolId is > 0 || SetId is > 0 || OrderedPostIds is { Length: > 0 };

	public IDelegateCommand RefreshMaxPageCommand => refreshMaxPageCommand ??= new(RefreshMaxPage);
	private async Task RefreshMaxPage() {
		try {
			CancellationToken token = cts.Token;
			LoadingStatus.Initialize();

			if (UsesOrderedIds) {
				int[] ids = await ResolveOrderedIdsAsync(token);
				MaxPage = Math.Max(1, (int)Math.Ceiling(ids.Length / (double)pageLimit));
				IsMaxPageKnown = true;
			} else {
				E621Paginator? r = await api.GetPaginatorAsync(Tags, pageLimit, token);
				if (r != null && !token.IsCancellationRequested) {
					MaxPage = r.MaxPage;
					IsMaxPageKnown = r.IsKnown;
				} else {
					MaxPage = 0;
					IsMaxPageKnown = false;
				}
			}

			LoadingStatus.Done();
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			Debug.WriteLine(ex);
			LoadingStatus.ErrorClose(ex);
		}
	}

	private async Task<int[]> ResolveOrderedIdsAsync(CancellationToken token) {
		if (OrderedPostIds is { Length: > 0 }) {
			return OrderedPostIds;
		}

		if (PoolId is int poolId and > 0) {
			E621Pool? pool = await api.GetPoolAsync(poolId.ToString(), token);
			return pool?.PostIDs?.ToArray() ?? [];
		}

		if (SetId is int setId and > 0) {
			E621PostSet? set = await api.GetPostSetAsync(setId, token);
			return set?.PostIds?.ToArray() ?? [];
		}

		return [];
	}

	private DelegateCommand? selectCurrentPageCommand;
	public IDelegateCommand SelectCurrentPageCommand => selectCurrentPageCommand ??= new(SelectCurrentPage);
	private void SelectCurrentPage() {
		FromPage = CurrentPage;
		ToPage = CurrentPage;
	}

	private DelegateCommand? selectAllPageCommand;
	public IDelegateCommand SelectAllPageCommand => selectAllPageCommand ??= new(SelectAllPage);
	private void SelectAllPage() {
		FromPage = 1;
		ToPage = MaxPage > 0 ? MaxPage : Math.Max(1, CurrentPage);
	}

	public override async Task<IEnumerable<E621Post>> GetPostsAsync(CancellationToken token) {
		List<E621Post> posts = [];

		int from = Math.Max(1, FromPage);
		int to = Math.Min(Math.Max(from, ToPage), PageRangeMax);

		int index = 0;
		int count = to - from + 1;

		if (UsesOrderedIds) {
			int[] ids = await ResolveOrderedIdsAsync(token);
			for (int i = from; i <= to; i++) {
				LoadingStatus_GetPosts.DownloadInfo = LocalizationService.Instance.Format(LocKeys.E621_Posts_DownloadOverlay_LoadingPostsPage, i, ++index, count);
				int[] pageIds = ids.Skip((i - 1) * pageLimit).Take(pageLimit).ToArray();
				if (pageIds.Length == 0) {
					continue;
				}

				posts.AddRange(await api.GetPostsByIdsAsync(pageIds, token));
			}

			return posts;
		}

		for (int i = from; i <= to; i++) {
			LoadingStatus_GetPosts.DownloadInfo = LocalizationService.Instance.Format(LocKeys.E621_Posts_DownloadOverlay_LoadingPostsPage, i, ++index, count);
			E621Post[] r = await api.GetPostsByTagsAsync(new E621PostParameters() {
				Tags = Tags,
				PageLimit = pageLimit,
				Page = i,
			}, token);
			posts.AddRange(r);
			if (r.Length < pageLimit) {
				// Short page: there is nothing further, whatever the requested range says.
				break;
			}
		}

		return posts;
	}

	protected override bool CanConfirm() => base.CanConfirm() && FromPage <= ToPage;

	public override void Dispose() {
		base.Dispose();

		cts.Cancel();
		cts.Dispose();
	}
}

internal sealed class E621PostDownloadable(E621Post post, string site, string? subDirectory = null) : IDownloadable, INameTemplateItem {
	public string DownloadUrl => post.File!.URL!;
	public string TargetFileName => NameTemplateHandler.GenerateFilename(
		this,
		AppSettingsService.Instance.Model.FileNameTemplate);
	public string? PreviewUrl => post.Preview?.URL;
	public string? SubDirectory => subDirectory;
	public bool CanDownload => post.File != null && post.File.URL.IsNotBlank();

	public string? IndexSite => site;
	public string? IndexItemId => post.ID.ToString();
	public string? IndexMd5 => post.File?.Md5;
	public YiffBrowser.BaseFramework.Models.DownloadedPostSnapshot? IndexMetadata => DownloadedPostSnapshotMapper.ToSnapshot(post);
	public MediaCacheKey? CacheKey => E621MediaCacheKeys.For(post, E621MediaCacheKeys.File, post.File?.URL);
	public long ExpectedFileSize => post.File?.Size ?? 0;
	public string? SidecarTextContent => AppSettingsService.Instance?.Model?.ExportTagSidecar == true
		? BuildTagSidecarText(post)
		: null;

	public string Site => site;
	public string Id => post.ID.ToString();
	public string Md5 => post.File?.Md5 ?? string.Empty;
	public IEnumerable<string> Authors => DownloadGroupingHelper.GetAuthorsForFileName(post);
	public string Extension => post.File?.Ext ?? string.Empty;
	public string Rating => FormatRatingMacro(post.Rating);
	public int Score => post.Score?.Total ?? 0;
	public string Pool => post.Pools is { Count: > 0 } pools && pools[0] > 0 ? $"pool_{pools[0]}" : string.Empty;
	public int Width => post.File?.Width ?? 0;
	public int Height => post.File?.Height ?? 0;
	public DateTime? CreatedAt => post.CreatedAt;

	internal static string FormatRatingMacro(E621Rating rating) => rating switch {
		E621Rating.Safe => "safe",
		E621Rating.Questionable => "questionable",
		E621Rating.Explicit => "explicit",
		_ => "safe",
	};

	internal static string BuildTagSidecarText(E621Post? post) {
		if (post == null) {
			return string.Empty;
		}

		List<string> lines = [];
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

		static void AppendCategory(List<string> target, HashSet<string> dedup, string? prefix, IEnumerable<string>? tags) {
			if (tags == null) {
				return;
			}

			foreach (string raw in tags) {
				string tag = raw?.Trim() ?? string.Empty;
				if (tag.Length == 0) {
					continue;
				}

				string formatted = string.IsNullOrEmpty(prefix) ? tag : $"{prefix}:{tag}";
				if (dedup.Add(formatted)) {
					target.Add(formatted);
				}
			}
		}

		Tags? tagsObj = post.Tags;
		if (tagsObj != null) {
			AppendCategory(lines, seen, "artist", tagsObj.Artist);
			AppendCategory(lines, seen, "artist", tagsObj.Director);
			AppendCategory(lines, seen, "contributor", tagsObj.Contributor);
			AppendCategory(lines, seen, "copyright", tagsObj.Copyright);
			AppendCategory(lines, seen, "copyright", tagsObj.Franchise);
			AppendCategory(lines, seen, "character", tagsObj.Character);
			AppendCategory(lines, seen, "species", tagsObj.Species);
			AppendCategory(lines, seen, "lore", tagsObj.Lore);
			AppendCategory(lines, seen, null, tagsObj.General);
			AppendCategory(lines, seen, "meta", tagsObj.Meta);
		}

		string ratingTag = $"rating:{FormatRatingMacro(post.Rating)}";
		if (seen.Add(ratingTag)) {
			lines.Add(ratingTag);
		}

		return string.Join(Environment.NewLine, lines);
	}
}
