using RW.Icons;
using System.Windows;
using System.Windows.Controls;
using YiffBrowser.BaseFramework.Extensions;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Helpers;

internal static class PostCurationMenuBuilder {
	public static void PopulateAddToCollectionSubmenu(
		MenuItem addMenu,
		IReadOnlyList<E621Post> targetPosts,
		ModuleType moduleType,
		Window? ownerWindow,
		Action<string>? showToast) {
		addMenu.Items.Clear();
		bool multi = targetPosts.Count > 1;
		LocalizationService loc = LocalizationService.Instance;
		addMenu.Header = multi
			? loc.Format(LocKeys.E621_Posts_AddSelectedToCollection, targetPosts.Count)
			: loc.GetString(LocKeys.E621_Posts_AddToCollection);

		LocalCollectionService service = LocalCollectionService.Get(moduleType);
		IReadOnlyList<LocalCollection> collections = service.GetAll();

		if (collections.Count == 0) {
			addMenu.Items.Add(new MenuItem {
				Header = loc.GetString(LocKeys.E621_Posts_NoCollectionsYet),
				IsEnabled = false,
			});
		} else {
			foreach (LocalCollection col in collections) {
				bool allPresent = targetPosts.Count > 0 && targetPosts.All(p => col.PostIds.Contains(p.ID));
				MenuItem item = new() {
					Header = new TextBlock { Text = $"{col.Name} ({col.PostCount})" },
				};
				IconExtension.SetIcon(item, allPresent ? IconNameEnum.Checkmark_Regular : IconNameEnum.Bookmark_Regular);
				string colId = col.Id;
				string colName = col.Name;
				item.Click += (_, _) => {
					int added = service.AddPosts(colId, targetPosts.Select(p => p.ID));
					string toast = added > 0
						? loc.Format(LocKeys.E621_Posts_AddedToCollectionToast, added, colName)
						: loc.Format(LocKeys.E621_Posts_AlreadyInCollectionToast, colName);
					showToast?.Invoke(toast);
				};
				addMenu.Items.Add(item);
			}
		}

		addMenu.Items.Add(new Separator());
		MenuItem createNew = new() {
			Header = loc.GetString(LocKeys.E621_Posts_NewCollectionEllipsis),
		};
		IconExtension.SetIcon(createNew, IconNameEnum.Add_Regular);
		createNew.Click += (_, _) => {
			string? name = LocalCollectionDialogs.PromptName(
				ownerWindow,
				loc.GetString(LocKeys.E621_Collections_NewCollectionTitle),
				string.Empty);
			if (!string.IsNullOrWhiteSpace(name)) {
				LocalCollection created = service.Create(name, targetPosts.Select(p => p.ID));
				showToast?.Invoke(loc.Format(LocKeys.E621_Posts_CreatedCollectionToast, created.Name, created.PostCount));
			}
		};
		addMenu.Items.Add(createNew);
	}

	public static void PopulateAddToMySetSubmenu(
		MenuItem setMenu,
		IReadOnlyList<E621Post> targetPosts,
		ModuleType moduleType,
		Action<string>? showToast,
		Action? openMySetsPanel = null) {
		LocalizationService loc = LocalizationService.Instance;
		bool multi = targetPosts.Count > 1;
		setMenu.Header = multi
			? loc.Format(LocKeys.E621_Posts_AddSelectedToMySet, targetPosts.Count)
			: loc.GetString(LocKeys.E621_Posts_AddToMySet);

		UserPostSetsService setsService = UserPostSetsService.Get(moduleType);

		void RenderMenuItems() {
			setMenu.Items.Clear();
			IReadOnlyList<E621PostSet> mySets = setsService.GetCachedMySets();

			if (mySets.Count == 0) {
				string emptyText = setsService.IsLoading || !setsService.HasLoadedOnce
					? loc.GetString(LocKeys.E621_Posts_LoadingMySets)
					: loc.GetString(LocKeys.E621_Posts_NoMySetsYet);
				setMenu.Items.Add(new MenuItem {
					Header = emptyText,
					IsEnabled = false,
				});
			} else {
				foreach (E621PostSet set in mySets) {
					HashSet<int> memberIds = set.PostIds is { Count: > 0 } ? [.. set.PostIds] : [];
					bool allInSet = targetPosts.Count > 0 && targetPosts.All(p => memberIds.Contains(p.ID));
					string privacySuffix = set.IsPublic ? string.Empty : $" · {loc.GetString(LocKeys.E621_Posts_PrivateSetBadge)}";
					MenuItem item = new() {
						Header = new TextBlock { Text = $"{set.DisplayName} ({set.PostCount}){privacySuffix}" },
					};
					IconExtension.SetIcon(item, allInSet ? IconNameEnum.Checkmark_Regular : IconNameEnum.Collections_Regular);

					int setId = set.ID;
					string setName = set.DisplayName;
					bool shouldRemove = allInSet;
					item.Click += (_, _) => _ = MutateSetWithToastAsync(setsService, setId, setName, targetPosts, shouldRemove, showToast);
					setMenu.Items.Add(item);
				}
			}

			setMenu.Items.Add(new Separator());

			MenuItem refreshItem = new() {
				Header = loc.GetString(LocKeys.E621_Posts_RefreshMySets),
			};
			IconExtension.SetIcon(refreshItem, IconNameEnum.ArrowClockwise_Regular);
			refreshItem.Click += async (_, _) => {
				IReadOnlyList<E621PostSet> refreshed = await setsService.RefreshMySetsAsync(force: true);
				showToast?.Invoke(loc.Format(LocKeys.E621_Posts_RefreshedMySetsToast, refreshed.Count));
			};
			setMenu.Items.Add(refreshItem);

			if (openMySetsPanel != null) {
				MenuItem openPanelItem = new() {
					Header = loc.GetString(LocKeys.E621_Posts_OpenMySetsPanel),
				};
				IconExtension.SetIcon(openPanelItem, IconNameEnum.Tag_Regular);
				openPanelItem.Click += (_, _) => openMySetsPanel();
				setMenu.Items.Add(openPanelItem);
			}
		}

		RenderMenuItems();

		if (!setsService.HasLoadedOnce) {
			_ = FetchAndRepopulateAsync(setsService, RenderMenuItems);
		}
	}

	private static async Task FetchAndRepopulateAsync(UserPostSetsService setsService, Action renderMenuItems) {
		_ = await setsService.RefreshMySetsAsync(force: false);
		if (Application.Current?.Dispatcher is { } dispatcher) {
			if (dispatcher.CheckAccess()) {
				renderMenuItems();
			} else {
				_ = dispatcher.BeginInvoke(renderMenuItems);
			}
		}
	}

	internal static async Task MutateSetWithToastAsync(
		UserPostSetsService setsService,
		int setId,
		string setDisplayName,
		IReadOnlyList<E621Post> targetPosts,
		bool remove,
		Action<string>? showToast) {
		int[] postIds = targetPosts.Select(p => p.ID).Where(id => id > 0).Distinct().ToArray();
		if (postIds.Length == 0) {
			return;
		}

		LocalizationService loc = LocalizationService.Instance;
		(bool success, _) = await setsService.MutateSetPostsAsync(setId, postIds, remove);
		string toast = success
			? loc.Format(
				remove ? LocKeys.E621_Posts_RemovedFromSetToast : LocKeys.E621_Posts_AddedToSetToast,
				postIds.Length,
				setDisplayName)
			: loc.Format(LocKeys.E621_Posts_SetUpdateFailedToast, setDisplayName);

		if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()) {
			_ = dispatcher.BeginInvoke(() => showToast?.Invoke(toast));
		} else {
			showToast?.Invoke(toast);
		}
	}
}
