using RW.Base.WPF.Events;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using RW.Common.WPF.Helpers;
using RW.Icons;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.E621.Controls;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.ViewModels;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

public partial class PostDetailDockView : UserControl, INotifyPropertyChanged {
	public bool HasRelations => ParentItems.Count > 0 || ChildItems.Count > 0;
	public bool HasPools => PoolItems.Count > 0;
	public bool IsRelationsCompletelyEmpty => !RelationsLoadingStatus.ShowLoading && !HasRelations && !HasPools;
	public bool ShowNoParentChildrenInline => !RelationsLoadingStatus.ShowLoading && !HasRelations && HasPools;

	private void RaiseRelationsUi() {
		Raise(nameof(HasRelations));
		Raise(nameof(HasPools));
		Raise(nameof(IsRelationsCompletelyEmpty));
		Raise(nameof(ShowNoParentChildrenInline));
		Raise(nameof(CanReloadActiveDockTab));
	}

	private async void UpdateRelations() {
		ParentItems.Clear();
		ChildItems.Clear();
		PoolItems.Clear();
		RaiseRelationsUi();

		// Snapshot before any await: Post is a DP and can become null while we load
		// (switch post / close detail), which used to NRE on the continuation.
		E621Post? post = Post;
		if (ModuleType is null || post is null) {
			return;
		}

		foreach (int poolId in post.Pools ?? []) {
			PoolItems.Add(new PoolChipItem(poolId));
		}
		RaiseRelationsUi();

		CancelAndDisposeCts(ref relations_cts);
		CancellationTokenSource cts = new();
		relations_cts = cts;
		CancellationToken token = cts.Token;

		try {
			RelationsLoadingStatus.Initialize();
			RaiseRelationsUi();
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
				RaiseRelationsUi();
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
				ParentItems.Add(new RelationNeighborItem(parentPost, RelationNodeRole.Parent));
			}
			foreach (int cid in childIds) {
				if (map.TryGetValue(cid, out E621Post? childPost)) {
					ChildItems.Add(new RelationNeighborItem(childPost, RelationNodeRole.Child));
				}
			}

			RelationsLoadingStatus.Done();
			RaiseRelationsUi();
			if (isKeyboardModeActive && SelectedTabIndex == 2 && keyboardFocusedTarget == null) {
				_ = Dispatcher.BeginInvoke(() => {
					if (isKeyboardModeActive && SelectedTabIndex == 2 && keyboardFocusedTarget == null) {
						EnsureCursorForActiveTab();
					}
				}, DispatcherPriority.Loaded);
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!token.IsCancellationRequested) {
				RelationsLoadingStatus.Error(ex.Message);
				RaiseRelationsUi();
				Debug.WriteLine(ex);
			}
		}
	}

	private async void ReloadActiveDockTab_Click(object sender, RoutedEventArgs e) => await ReloadActiveDockTabAsync();

	internal async Task ReloadActiveDockTabAsync() {
		E621Post? targetPost = Post;
		if (targetPost is not { ID: > 0 } || ModuleType is not ModuleType moduleType || !CanReloadActiveDockTab) {
			return;
		}

		if (SelectedTabIndex == 1) {
			commentsLoadedForPostId = 0;
			knownExactMaxCommentsPage = null;
			int pageToLoad = IsCommentsPaginatorMode ? CommentsCurrentPage : 1;
			await LoadCommentsPageAsync(targetPage: pageToLoad, replace: true, resetScroll: false);
			return;
		}

		int activeTabAtStart = SelectedTabIndex;
		CancelAndDisposeCts(ref dock_reload_cts);
		CancellationTokenSource cts = new();
		dock_reload_cts = cts;
		isReloadingDockMetadata = true;
		Raise(nameof(IsReloadingDockMetadata));
		Raise(nameof(CanReloadActiveDockTab));

		try {
			E621Post? fresh = await E621API.GetAPI(moduleType).GetPostAsync(targetPost.ID, cts.Token);
			if (cts.IsCancellationRequested || !ReferenceEquals(Post, targetPost)) {
				return;
			}

			if (fresh != null) {
				if (ResolveDetailViewModel() is { } detailVm) {
					detailVm.ApplyFreshPostMetadata(targetPost, fresh, reloadDockTabs: false, reloadMedia: false);
				} else {
					targetPost.ApplyRefreshedFrom(fresh);
					RefreshFromCurrentPostMetadata(reloadRelationsAndComments: false);
				}
			}

			if (activeTabAtStart == 2 || SelectedTabIndex == 2) {
				UpdateRelations();
			}
		} catch (OperationCanceledException) {
		} catch (Exception ex) {
			if (!cts.IsCancellationRequested && ReferenceEquals(Post, targetPost)) {
				if (activeTabAtStart == 2 || SelectedTabIndex == 2) {
					UpdateRelations();
				} else {
					GetMainViewModel()?.ShowToast(LocalizationService.Instance.Format(LocKeys.E621_Detail_ReloadPostFailedToast, targetPost.ID));
				}
			}
			Log.Warn(ex, "Failed to reload post detail dock metadata");
		} finally {
			if (ReferenceEquals(dock_reload_cts, cts)) {
				dock_reload_cts = null;
				isReloadingDockMetadata = false;
				Raise(nameof(IsReloadingDockMetadata));
				Raise(nameof(CanReloadActiveDockTab));
			}
			cts.Dispose();
		}
	}

	private PostDetailViewModel? ResolveDetailViewModel() {
		if (DataContext is PostDetailViewModel direct) {
			return direct;
		}

		for (DependencyObject? current = this; current != null; current = ViewHelper.GetParent(current)) {
			if (current is FrameworkElement { DataContext: PostDetailViewModel vm }) {
				return vm;
			}
		}
		return null;
	}

	private E621MainViewModel? GetMainViewModel() {
		if (DataContext is PostDetailViewModel detail) {
			return detail.ParentViewModel?.TabItem.ParentViewModel;
		}

		for (DependencyObject? current = this; current != null; current = ViewHelper.GetParent(current)) {
			if (current is FrameworkElement { DataContext: PostDetailViewModel vm }) {
				return vm.ParentViewModel?.TabItem.ParentViewModel;
			}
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

	private void RelationNeighbor_MouseRightButtonUp(object sender, MouseButtonEventArgs e) {
		if (sender is FrameworkElement { DataContext: RelationNeighborItem item } anchor && item.Post.ID > 0) {
			OpenRelationNeighborContextMenu(item, anchor);
			e.Handled = true;
		}
	}

	private void OpenRelationNeighborContextMenu(RelationNeighborItem item, FrameworkElement? anchor) {
		LocalizationService loc = LocalizationService.Instance;
		E621Post post = item.Post;
		ModuleType moduleType = EffectiveModuleType;
		E621MainViewModel? mainVm = GetMainViewModel();
		PostsViewModel? postsVm = ResolveDetailViewModel()?.ParentViewModel;
		ContextMenu menu = new();

		MenuItem openGraphItem = new() { Header = loc.GetString(LocKeys.E621_DockView_OpenRelationsGraph) };
		IconExtension.SetIcon(openGraphItem, IconNameEnum.Organization_Regular);
		openGraphItem.Click += (_, _) => mainVm?.OpenRelationsTab(post.ID);
		menu.Items.Add(openGraphItem);

		MenuItem openTabItem = new() { Header = loc.GetString(LocKeys.E621_Posts_OpenInNewTab) };
		IconExtension.SetIcon(openTabItem, IconNameEnum.TabAdd_Regular);
		openTabItem.Click += (_, _) => {
			if (postsVm != null) {
				postsVm.OpenPostInNewTab(post, activate: true);
			} else {
				mainVm?.OpenPostByIdTab(post.ID);
			}
		};
		menu.Items.Add(openTabItem);

		if (postsVm != null) {
			MenuItem openBgTabItem = new() { Header = loc.GetString(LocKeys.E621_Posts_OpenInBackgroundTab) };
			IconExtension.SetIcon(openBgTabItem, IconNameEnum.TabAdd_Regular);
			openBgTabItem.Click += (_, _) => postsVm.OpenPostInNewTab(post, activate: false);
			menu.Items.Add(openBgTabItem);
		}

		menu.Items.Add(new Separator());

		MenuItem copyImageItem = new() { Header = loc.GetString(LocKeys.E621_Posts_CopyImage) };
		IconExtension.SetIcon(copyImageItem, IconNameEnum.Image_Regular);
		copyImageItem.Click += (_, _) => _ = PostImageClipboardHelper.CopyPostImageAsync(post, msg => mainVm?.ShowToast(msg));
		menu.Items.Add(copyImageItem);

		MenuItem copyLinkItem = new() { Header = loc.GetString(LocKeys.E621_Posts_CopyPostLink) };
		IconExtension.SetIcon(copyLinkItem, IconNameEnum.Link_Regular);
		copyLinkItem.Click += (_, _) => {
			post.GetPostLink(moduleType).CopyToClipboard();
			mainVm?.ShowToast(loc.GetString(LocKeys.E621_Header_CopiedPostUrlToast));
		};
		menu.Items.Add(copyLinkItem);

		MenuItem copyIdItem = new() { Header = loc.GetString(LocKeys.E621_Posts_CopyPostId) };
		IconExtension.SetIcon(copyIdItem, IconNameEnum.Copy_Regular);
		copyIdItem.Click += (_, _) => {
			post.ID.ToString().CopyToClipboard();
			mainVm?.ShowToast(loc.Format(LocKeys.E621_Header_CopiedPostIdToast, post.ID));
		};
		menu.Items.Add(copyIdItem);

		if (postsVm != null && postsVm.DownloadPostCommand.CanExecute(post)) {
			menu.Items.Add(new Separator());
			MenuItem downloadItem = new() { Header = loc.GetString(LocKeys.E621_Posts_QuickDownload) };
			IconExtension.SetIcon(downloadItem, IconNameEnum.ArrowDownload_Regular);
			downloadItem.Click += (_, _) => postsVm.DownloadPostCommand.Execute(post);
			menu.Items.Add(downloadItem);
		}

		AttachRefocusOnMenuClosed(menu);
		menu.PlacementTarget = anchor ?? (FrameworkElement)RelationsScrollViewer;
		menu.Placement = PlacementMode.Left;
		menu.IsOpen = true;
		_ = menu.Dispatcher.BeginInvoke(() => {
			LeftHandNavigationHelper.TryHandleOpenContextMenu(menu, ShortcutActions.NavDown);
		}, DispatcherPriority.Input);
	}

	private void PoolChip_Click(object sender, RoutedEventArgs e) {
		if (sender is FrameworkElement { DataContext: PoolChipItem chip }) {
			GetMainViewModel()?.OpenPoolTab(chip.PoolId);
		}
	}

}

public sealed class RelationNeighborItem(E621Post post, RelationNodeRole roleKind) : INotifyPropertyChanged {
	public event PropertyChangedEventHandler? PropertyChanged;

	public E621Post Post { get; } = post;
	public RelationNodeRole RoleKind { get; } = roleKind;
	public string Role => LocalizationService.Instance.GetEnumDisplay(RoleKind);
	public string Title => $"#{Post.ID}";
	public string? PreviewUrl => Post.Preview?.URL;

	public void RefreshLocalization() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Role)));
}

public sealed class PoolChipItem : INotifyPropertyChanged {
	public event PropertyChangedEventHandler? PropertyChanged;

	public int PoolId { get; }
	public string Label => LocalizationService.Instance.Format(LocKeys.E621_Tabs_TitlePoolId, PoolId);

	public PoolChipItem(int poolId) => PoolId = poolId;

	public void RefreshLocalization() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
}
