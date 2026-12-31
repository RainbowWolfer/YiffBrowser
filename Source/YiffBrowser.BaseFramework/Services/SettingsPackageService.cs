using Newtonsoft.Json;
using RW.Base.WPF.DependencyInjections;
using RW.Base.WPF.Events;
using System.IO;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Services;

[Flags]
public enum SettingsPackageSections {
	None = 0,
	GeneralSettings = 1 << 0,
	Shortcuts = 1 << 1,
	VideoControls = 1 << 2,
	Bookmarks = 1 << 3,
	TagLists = 1 << 4,
	QuickSearchPresets = 1 << 5,
	Subscriptions = 1 << 6,
	All = GeneralSettings | Shortcuts | VideoControls | Bookmarks | TagLists | QuickSearchPresets | Subscriptions,
}

public enum ListImportMode {
	MergeDeduplicate,
	Replace,
}

[JsonObject(MemberSerialization.OptIn)]
public sealed class SettingsPackageModel {
	public const string ExpectedFormat = "YiffBrowser.SettingsPackage";
	public const int CurrentVersion = 1;

	[JsonProperty]
	public string Format { get; set; } = ExpectedFormat;

	[JsonProperty]
	public int Version { get; set; } = CurrentVersion;

	[JsonProperty]
	public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public AppSettingsModel? GeneralSettings { get; set; }

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public ShortcutSettingsModel? Shortcuts { get; set; }

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public VideoControlsState? VideoControls { get; set; }

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public List<ModuleBookmarksState>? Bookmarks { get; set; }

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public List<ModuleTagListsState>? TagLists { get; set; }

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public List<ModuleHiddenPostsState>? HiddenPosts { get; set; }

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public List<ModuleExemptPostsState>? ExemptPosts { get; set; }

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public List<QuickSearchPresetState>? QuickSearchPresets { get; set; }

	[JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
	public List<ModuleSubscriptionsState>? Subscriptions { get; set; }

	public SettingsPackageSections GetAvailableSections() {
		SettingsPackageSections sections = SettingsPackageSections.None;
		if (GeneralSettings != null) {
			sections |= SettingsPackageSections.GeneralSettings;
		}
		if (Shortcuts != null) {
			sections |= SettingsPackageSections.Shortcuts;
		}
		if (VideoControls != null) {
			sections |= SettingsPackageSections.VideoControls;
		}
		if (Bookmarks != null) {
			sections |= SettingsPackageSections.Bookmarks;
		}
		if (TagLists != null || HiddenPosts != null || ExemptPosts != null) {
			sections |= SettingsPackageSections.TagLists;
		}
		if (QuickSearchPresets != null) {
			sections |= SettingsPackageSections.QuickSearchPresets;
		}
		if (Subscriptions != null) {
			sections |= SettingsPackageSections.Subscriptions;
		}
		return sections;
	}
}

public sealed record SettingsImportSummary(
	SettingsPackageSections ImportedSections,
	int ShortcutActionsUpdated,
	ListImportMode ListMode
) {
	public string ToDisplayMessage() {
		LocalizationService loc = LocalizationService.Instance;
		List<string> items = [];
		if (ImportedSections.HasFlag(SettingsPackageSections.GeneralSettings)) {
			items.Add(loc.GetString(LocKeys.Settings_PackageSummary_GeneralSettings));
		}
		if (ImportedSections.HasFlag(SettingsPackageSections.Shortcuts)) {
			items.Add(loc.FormatNamed(LocKeys.Settings_PackageSummary_Shortcuts, ("count", ShortcutActionsUpdated)));
		}
		if (ImportedSections.HasFlag(SettingsPackageSections.VideoControls)) {
			items.Add(loc.GetString(LocKeys.Settings_PackageSummary_VideoControls));
		}
		string modeText = loc.GetString(
			ListMode == ListImportMode.MergeDeduplicate
				? LocKeys.Settings_PackageSummary_ModeMerged
				: LocKeys.Settings_PackageSummary_ModeReplaced);
		if (ImportedSections.HasFlag(SettingsPackageSections.Bookmarks)) {
			items.Add(loc.FormatNamed(LocKeys.Settings_PackageSummary_Bookmarks, ("mode", modeText)));
		}
		if (ImportedSections.HasFlag(SettingsPackageSections.TagLists)) {
			items.Add(loc.FormatNamed(LocKeys.Settings_PackageSummary_TagLists, ("mode", modeText)));
		}
		if (ImportedSections.HasFlag(SettingsPackageSections.QuickSearchPresets)) {
			items.Add(loc.FormatNamed(LocKeys.Settings_PackageSummary_QuickSearchPresets, ("mode", modeText)));
		}
		if (ImportedSections.HasFlag(SettingsPackageSections.Subscriptions)) {
			items.Add(loc.FormatNamed(LocKeys.Settings_PackageSummary_Subscriptions, ("mode", modeText)));
		}

		if (items.Count == 0) {
			return loc.GetString(LocKeys.Settings_PackageSummary_Empty);
		}
		string separator = loc.GetString(LocKeys.Settings_PackageSummary_ItemSeparator);
		return loc.FormatNamed(LocKeys.Settings_PackageSummary_SuccessHeader, ("items", string.Join(separator, items)));
	}
}

public interface ISettingsPackageService {
	SettingsPackageModel CreatePackage(SettingsPackageSections sections);
	string SerializePackage(SettingsPackageModel package);
	SettingsPackageModel DeserializePackage(string json);
	void ExportToFile(string filePath, SettingsPackageSections sections);
	SettingsPackageModel LoadFromFile(string filePath);
	SettingsImportSummary ImportPackage(SettingsPackageModel package, SettingsPackageSections sections, ListImportMode listMode);
}

public sealed class SettingsPackageService(
	IAppSettingsService appSettingsService,
	IAppProfileService appProfileService,
	IVideoControlsService videoControlsService,
	IShortcutService shortcutService,
	IEventAggregator? eventAggregator = null
) : ISettingsPackageService, ISingletonDependency {
	private static readonly JsonSerializerSettings SerializerSettings = new() {
		Formatting = Formatting.Indented,
		NullValueHandling = NullValueHandling.Ignore,
	};

	public SettingsPackageModel CreatePackage(SettingsPackageSections sections) {
		SettingsPackageModel package = new() {
			ExportedAtUtc = DateTime.UtcNow,
		};

		if (sections.HasFlag(SettingsPackageSections.GeneralSettings)) {
			AppSettingsModel clone = DeepClone(appSettingsService.Model);
			// Keep shortcuts independent and never export proxy credentials.
			clone.Shortcuts = new ShortcutSettingsModel();
			clone.ProxyUsername = string.Empty;
			clone.ProxyPassword = string.Empty;
			package.GeneralSettings = clone;
		}

		if (sections.HasFlag(SettingsPackageSections.Shortcuts)) {
			IReadOnlyDictionary<string, ShortcutBindingPair> snapshot = shortcutService.CreateEffectiveSnapshot();
			ShortcutSettingsModel exportedShortcuts = new();
			foreach ((string id, ShortcutBindingPair pair) in snapshot) {
				exportedShortcuts.Bindings[id] = pair.Clone();
			}
			package.Shortcuts = exportedShortcuts;
		}

		if (sections.HasFlag(SettingsPackageSections.VideoControls)) {
			VideoControlsState videoState = new();
			videoControlsService.Parameters.WriteTo(videoState);
			package.VideoControls = videoState;
		}

		if (sections.HasFlag(SettingsPackageSections.Bookmarks)) {
			package.Bookmarks = DeepClone(appProfileService.Model.ModuleBookmarks ?? []);
		}

		if (sections.HasFlag(SettingsPackageSections.TagLists)) {
			List<ModuleTagListsState> cloned = DeepClone(appProfileService.Model.ModuleTagLists ?? []);
			// Strip account sync metadata so credentials / account ownership never leak.
			foreach (ModuleTagListsState state in cloned) {
				state.SyncedUser = null;
				state.AccountPendingUpload = false;
				state.FollowPendingUpload = false;
			}
			package.TagLists = cloned;
			package.HiddenPosts = DeepClone(appProfileService.Model.ModuleHiddenPosts ?? []);
			package.ExemptPosts = DeepClone(appProfileService.Model.ModuleExemptPosts ?? []);
		}

		if (sections.HasFlag(SettingsPackageSections.QuickSearchPresets)) {
			package.QuickSearchPresets = DeepClone(appProfileService.Model.QuickSearchPresets ?? []);
		}

		if (sections.HasFlag(SettingsPackageSections.Subscriptions)) {
			package.Subscriptions = DeepClone(appProfileService.Model.ModuleSubscriptions ?? []);
		}

		return package;
	}

	public string SerializePackage(SettingsPackageModel package) =>
		JsonConvert.SerializeObject(package, SerializerSettings);

	public SettingsPackageModel DeserializePackage(string json) {
		LocalizationService loc = LocalizationService.Instance;
		if (string.IsNullOrWhiteSpace(json)) {
			throw new InvalidDataException(loc.GetString(LocKeys.Settings_PackageSummary_ErrorEmptyFile));
		}

		SettingsPackageModel? package = JsonConvert.DeserializeObject<SettingsPackageModel>(json);
		if (package == null) {
			throw new InvalidDataException(loc.GetString(LocKeys.Settings_PackageSummary_ErrorParse));
		}
		if (!string.Equals(package.Format, SettingsPackageModel.ExpectedFormat, StringComparison.Ordinal)) {
			throw new InvalidDataException(loc.GetString(LocKeys.Settings_PackageSummary_ErrorInvalidFormat));
		}
		if (package.GetAvailableSections() == SettingsPackageSections.None) {
			throw new InvalidDataException(loc.GetString(LocKeys.Settings_PackageSummary_ErrorNoSections));
		}
		return package;
	}

	public void ExportToFile(string filePath, SettingsPackageSections sections) {
		SettingsPackageModel package = CreatePackage(sections);
		string json = SerializePackage(package);
		File.WriteAllText(filePath, json);
	}

	public SettingsPackageModel LoadFromFile(string filePath) {
		string json = File.ReadAllText(filePath);
		return DeserializePackage(json);
	}

	public SettingsImportSummary ImportPackage(
		SettingsPackageModel package,
		SettingsPackageSections sections,
		ListImportMode listMode
	) {
		SettingsPackageSections applied = SettingsPackageSections.None;
		int shortcutCount = 0;
		bool settingsChanged = false;
		bool profileChanged = false;

		if (sections.HasFlag(SettingsPackageSections.GeneralSettings) && package.GeneralSettings != null) {
			AppSettingsModel incoming = DeepClone(package.GeneralSettings);
			// Preserve existing shortcuts and proxy credentials when importing general settings.
			ShortcutSettingsModel currentShortcuts = appSettingsService.Model.Shortcuts?.Clone() ?? new ShortcutSettingsModel();
			string currentProxyUser = appSettingsService.Model.ProxyUsername;
			string currentProxyPass = appSettingsService.Model.ProxyPassword;

			CopyGeneralSettings(incoming, appSettingsService.Model);
			appSettingsService.Model.Shortcuts = currentShortcuts;
			if (string.IsNullOrEmpty(incoming.ProxyUsername)) {
				appSettingsService.Model.ProxyUsername = currentProxyUser;
			}
			if (string.IsNullOrEmpty(incoming.ProxyPassword)) {
				appSettingsService.Model.ProxyPassword = currentProxyPass;
			}

			applied |= SettingsPackageSections.GeneralSettings;
			settingsChanged = true;
		}

		if (sections.HasFlag(SettingsPackageSections.Shortcuts) && package.Shortcuts != null) {
			// Update only action IDs present in the imported package; any new actions keep defaults.
			Dictionary<string, ShortcutBindingPair> current = new(shortcutService.CreateEffectiveSnapshot(), StringComparer.Ordinal);
			foreach ((string id, ShortcutBindingPair pair) in package.Shortcuts.Bindings ?? []) {
				if (ShortcutRegistry.Find(id) == null || pair == null) {
					continue;
				}
				current[id] = pair.Clone();
				shortcutCount++;
			}
			ShortcutSettingsModel overrides = ShortcutService.ExtractOverrides(current);
			shortcutService.ApplyOverrides(overrides, saveSettings: false);
			applied |= SettingsPackageSections.Shortcuts;
			settingsChanged = true;
		}

		if (sections.HasFlag(SettingsPackageSections.VideoControls) && package.VideoControls != null) {
			VideoControlsState incomingVideo = DeepClone(package.VideoControls);
			videoControlsService.Parameters.Apply(incomingVideo);
			videoControlsService.Parameters.WriteTo(appProfileService.Model.VideoControls);
			applied |= SettingsPackageSections.VideoControls;
			profileChanged = true;
		}

		if (sections.HasFlag(SettingsPackageSections.Bookmarks) && package.Bookmarks != null) {
			List<ModuleBookmarksState> incoming = DeepClone(package.Bookmarks);
			if (listMode == ListImportMode.Replace) {
				appProfileService.Model.ModuleBookmarks = incoming;
			} else {
				appProfileService.Model.ModuleBookmarks ??= [];
				MergeBookmarks(appProfileService.Model.ModuleBookmarks, incoming);
			}
			applied |= SettingsPackageSections.Bookmarks;
			profileChanged = true;
		}

		if (sections.HasFlag(SettingsPackageSections.TagLists) && (package.TagLists != null || package.HiddenPosts != null || package.ExemptPosts != null)) {
			if (package.TagLists != null) {
				List<ModuleTagListsState> incoming = DeepClone(package.TagLists);
				if (listMode == ListImportMode.Replace) {
					ReplaceTagListsPreservingSync(appProfileService.Model.ModuleTagLists ??= [], incoming);
				} else {
					appProfileService.Model.ModuleTagLists ??= [];
					MergeTagLists(appProfileService.Model.ModuleTagLists, incoming);
				}
			}
			if (package.HiddenPosts != null) {
				List<ModuleHiddenPostsState> incomingHidden = DeepClone(package.HiddenPosts);
				if (listMode == ListImportMode.Replace) {
					appProfileService.Model.ModuleHiddenPosts = incomingHidden;
				} else {
					appProfileService.Model.ModuleHiddenPosts ??= [];
					MergeHiddenPosts(appProfileService.Model.ModuleHiddenPosts, incomingHidden);
				}
			}
			if (package.ExemptPosts != null) {
				List<ModuleExemptPostsState> incomingExempt = DeepClone(package.ExemptPosts);
				if (listMode == ListImportMode.Replace) {
					appProfileService.Model.ModuleExemptPosts = incomingExempt;
				} else {
					appProfileService.Model.ModuleExemptPosts ??= [];
					MergeExemptPosts(appProfileService.Model.ModuleExemptPosts, incomingExempt);
				}
			}
			applied |= SettingsPackageSections.TagLists;
			profileChanged = true;
		}

		if (sections.HasFlag(SettingsPackageSections.QuickSearchPresets) && package.QuickSearchPresets != null) {
			List<QuickSearchPresetState> incoming = DeepClone(package.QuickSearchPresets);
			if (listMode == ListImportMode.Replace) {
				appProfileService.Model.QuickSearchPresets = incoming;
			} else {
				appProfileService.Model.QuickSearchPresets ??= [];
				MergeQuickSearchPresets(appProfileService.Model.QuickSearchPresets, incoming);
			}
			applied |= SettingsPackageSections.QuickSearchPresets;
			profileChanged = true;
		}

		if (sections.HasFlag(SettingsPackageSections.Subscriptions) && package.Subscriptions != null) {
			List<ModuleSubscriptionsState> incoming = DeepClone(package.Subscriptions);
			if (listMode == ListImportMode.Replace) {
				appProfileService.Model.ModuleSubscriptions = incoming;
			} else {
				appProfileService.Model.ModuleSubscriptions ??= [];
				MergeSubscriptions(appProfileService.Model.ModuleSubscriptions, incoming);
			}
			applied |= SettingsPackageSections.Subscriptions;
			profileChanged = true;
		}

		if (settingsChanged) {
			appSettingsService.SaveSettings();
			eventAggregator?.GetEvent<AppSettingsChangedEvent>().Publish(new AppSettingsChangedEventArgs(appSettingsService.Model));
			AppSettingsChangedEvent.RaiseGlobalChanged(appSettingsService.Model);
		}

		if (profileChanged) {
			appProfileService.SaveSettings();
			eventAggregator?.GetEvent<ProfileDataImportedEvent>().Publish(new ProfileDataImportedEventArgs(applied));
		}

		return new SettingsImportSummary(applied, shortcutCount, listMode);
	}

	private static void CopyGeneralSettings(AppSettingsModel src, AppSettingsModel dst) {
		dst.EnableTrayIcon = src.EnableTrayIcon;
		dst.ThemeMode = src.ThemeMode;
		dst.Language = string.IsNullOrWhiteSpace(src.Language) ? AppLanguageCodes.Auto : src.Language.Trim();
		dst.PostsPaginationMode = Enum.IsDefined(typeof(Enums.ListPaginationMode), src.PostsPaginationMode)
			? src.PostsPaginationMode
			: Enums.ListPaginationMode.Paginator;
		dst.PostsPerPage = AppSettingsModel.NormalizePostsPerPage(src.PostsPerPage);
		dst.CommentsPaginationMode = Enum.IsDefined(typeof(Enums.ListPaginationMode), src.CommentsPaginationMode)
			? src.CommentsPaginationMode
			: Enums.ListPaginationMode.Paginator;
		dst.CommentsPerPage = AppSettingsModel.NormalizeCommentsPerPage(src.CommentsPerPage);
		dst.PostItemWidth = src.PostItemWidth;
		dst.ShowImageNotes = src.ShowImageNotes;
		dst.DownloadFolderPath = src.DownloadFolderPath ?? string.Empty;
		dst.MaxConcurrentDownloads = Math.Clamp(src.MaxConcurrentDownloads, 1, 10);
		dst.FileCollisionBehavior = src.FileCollisionBehavior;
		dst.IsGroupBySearchedTags = src.IsGroupBySearchedTags;
		dst.IsGroupByAuthorTagOnly = src.IsGroupByAuthorTagOnly;
		dst.FileNameTemplate = string.IsNullOrWhiteSpace(src.FileNameTemplate) ? "<id>" : src.FileNameTemplate;
		dst.ExportTagSidecar = src.ExportTagSidecar;
		dst.PreviewQuality = src.PreviewQuality;
		dst.DetailPrefetchMode = Enum.IsDefined(typeof(Enums.DetailPrefetchMode), src.DetailPrefetchMode)
			? src.DetailPrefetchMode
			: Enums.DetailPrefetchMode.ImagesAndVideos;
		dst.EnableMediaCache = src.EnableMediaCache;
		dst.MediaCacheFolder = src.MediaCacheFolder ?? string.Empty;
		dst.MediaCacheMaxBytes = src.MediaCacheMaxBytes;
		dst.MediaMemoryLimitMegabytes = Math.Clamp(src.MediaMemoryLimitMegabytes, 0, MediaMemoryCache.MaxLimitMegabytes);
		dst.GifAutoPlayType = src.GifAutoPlayType;
		dst.PostCardTypeBadgeMode = Enum.IsDefined(typeof(Enums.PostCardTypeBadgeMode), src.PostCardTypeBadgeMode)
			? src.PostCardTypeBadgeMode
			: Enums.PostCardTypeBadgeMode.AnimatedOnly;
		dst.MediaCursorAutoHideMode = Enum.IsDefined(typeof(Enums.MediaCursorAutoHideMode), src.MediaCursorAutoHideMode)
			? src.MediaCursorAutoHideMode
			: Enums.MediaCursorAutoHideMode.Always;
		dst.BlacklistDisplayMode = src.BlacklistDisplayMode;
		dst.ShowViewedPostBadge = src.ShowViewedPostBadge;
		dst.SubscriptionSyncInterval = Enum.IsDefined(typeof(Enums.SubscriptionSyncInterval), src.SubscriptionSyncInterval)
			? src.SubscriptionSyncInterval
			: Enums.SubscriptionSyncInterval.Every60Minutes;
		dst.SeparateTaskbarIcons = src.SeparateTaskbarIcons;
		dst.ProxyMode = src.ProxyMode;
		dst.ProxyHost = src.ProxyHost ?? "127.0.0.1";
		dst.ProxyPort = Math.Clamp(src.ProxyPort, 1, 65535);
	}

	private static void MergeBookmarks(List<ModuleBookmarksState> target, List<ModuleBookmarksState> incoming) {
		foreach (ModuleBookmarksState incMod in incoming) {
			if (string.IsNullOrWhiteSpace(incMod.Module)) {
				continue;
			}
			ModuleBookmarksState? existing = target.FirstOrDefault(m => string.Equals(m.Module, incMod.Module, StringComparison.OrdinalIgnoreCase));
			if (existing == null) {
				target.Add(incMod);
				continue;
			}
			MergeBookmarkNodes(existing.Roots, incMod.Roots ?? []);
		}
	}

	private static void MergeBookmarkNodes(List<BookmarkNodeState> target, List<BookmarkNodeState> incoming) {
		foreach (BookmarkNodeState node in incoming) {
			bool isPool = node.PoolId is > 0;
			bool isFolder = !isPool && (node.Tags == null || node.Tags.Length == 0);
			if (isFolder) {
				BookmarkNodeState? existingFolder = target.FirstOrDefault(n =>
					n.PoolId is not > 0
					&& (n.Tags == null || n.Tags.Length == 0)
					&& string.Equals(n.Name, node.Name, StringComparison.OrdinalIgnoreCase));
				if (existingFolder == null) {
					target.Add(node);
				} else {
					MergeBookmarkNodes(existingFolder.Children, node.Children ?? []);
				}
			} else if (isPool) {
				bool duplicatePool = target.Any(n => n.PoolId == node.PoolId && n.Page == node.Page);
				if (!duplicatePool) {
					target.Add(node);
				}
			} else {
				string key = NormalizeTagArrayKey(node.Tags);
				bool duplicate = target.Any(n =>
					n.PoolId is not > 0
					&& n.Tags is { Length: > 0 }
					&& string.Equals(n.Name, node.Name, StringComparison.OrdinalIgnoreCase)
					&& n.Page == node.Page
					&& string.Equals(NormalizeTagArrayKey(n.Tags), key, StringComparison.OrdinalIgnoreCase));
				if (!duplicate) {
					target.Add(node);
				}
			}
		}
	}

	private static void ReplaceTagListsPreservingSync(List<ModuleTagListsState> target, List<ModuleTagListsState> incoming) {
		Dictionary<string, (string? SyncedUser, bool AccountPending, bool FollowPending)> syncMeta = target
			.Where(m => !string.IsNullOrWhiteSpace(m.Module))
			.GroupBy(m => m.Module, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(g => g.Key, g => {
				ModuleTagListsState first = g.First();
				return (first.SyncedUser, first.AccountPendingUpload, first.FollowPendingUpload);
			}, StringComparer.OrdinalIgnoreCase);

		target.Clear();
		foreach (ModuleTagListsState inc in incoming) {
			if (syncMeta.TryGetValue(inc.Module, out var meta)) {
				inc.SyncedUser = meta.SyncedUser;
				inc.AccountPendingUpload = meta.AccountPending;
				inc.FollowPendingUpload = meta.FollowPending;
			}
			target.Add(inc);
		}
	}

	private static void MergeTagLists(List<ModuleTagListsState> target, List<ModuleTagListsState> incoming) {
		foreach (ModuleTagListsState incMod in incoming) {
			if (string.IsNullOrWhiteSpace(incMod.Module)) {
				continue;
			}
			ModuleTagListsState? existing = target.FirstOrDefault(m => string.Equals(m.Module, incMod.Module, StringComparison.OrdinalIgnoreCase));
			if (existing == null) {
				target.Add(incMod);
				continue;
			}

			foreach (TagBlockGroupState incGroup in incMod.BlockGroups ?? []) {
				TagBlockGroupState? existingGroup = existing.BlockGroups.FirstOrDefault(g =>
					g.IsAccount == incGroup.IsAccount
					&& string.Equals(g.Name, incGroup.Name, StringComparison.OrdinalIgnoreCase));
				if (existingGroup == null) {
					existing.BlockGroups.Add(incGroup);
				} else {
					HashSet<string> known = new(existingGroup.Rules.Select(r => r.Trim()), StringComparer.OrdinalIgnoreCase);
					foreach (string rule in incGroup.Rules ?? []) {
						string trimmed = rule.Trim();
						if (trimmed.Length > 0 && known.Add(trimmed)) {
							existingGroup.Rules.Add(trimmed);
						}
					}
				}
			}

			foreach (HighlightGroupState incGroup in incMod.HighlightGroups ?? []) {
				HighlightGroupState? existingGroup = existing.HighlightGroups.FirstOrDefault(g =>
					g.IsFollow == incGroup.IsFollow
					&& string.Equals(g.Name, incGroup.Name, StringComparison.OrdinalIgnoreCase));
				if (existingGroup == null) {
					existing.HighlightGroups.Add(incGroup);
				} else {
					foreach (HighlightRuleState rule in incGroup.Rules ?? []) {
						string ruleKey = NormalizeTagListKey(rule.Tags);
						bool duplicate = existingGroup.Rules.Any(r =>
							string.Equals(r.Name, rule.Name, StringComparison.OrdinalIgnoreCase)
							&& string.Equals(NormalizeTagListKey(r.Tags), ruleKey, StringComparison.OrdinalIgnoreCase));
						if (!duplicate) {
							existingGroup.Rules.Add(rule);
						}
					}
				}
			}

			MergeTagBookmarkNodes(existing.BookmarkRoots, incMod.BookmarkRoots ?? []);
		}
	}

	private static void MergeTagBookmarkNodes(List<TagBookmarkNodeState> target, List<TagBookmarkNodeState> incoming) {
		foreach (TagBookmarkNodeState node in incoming) {
			bool isFolder = node.Tags == null || node.Tags.Length == 0;
			if (isFolder) {
				TagBookmarkNodeState? existingFolder = target.FirstOrDefault(n =>
					(n.Tags == null || n.Tags.Length == 0)
					&& string.Equals(n.Name, node.Name, StringComparison.OrdinalIgnoreCase));
				if (existingFolder == null) {
					target.Add(node);
				} else {
					MergeTagBookmarkNodes(existingFolder.Children, node.Children ?? []);
				}
			} else {
				string key = NormalizeTagArrayKey(node.Tags);
				bool duplicate = target.Any(n =>
					n.Tags is { Length: > 0 }
					&& string.Equals(n.Name, node.Name, StringComparison.OrdinalIgnoreCase)
					&& string.Equals(NormalizeTagArrayKey(n.Tags), key, StringComparison.OrdinalIgnoreCase));
				if (!duplicate) {
					target.Add(node);
				}
			}
		}
	}

	private static void MergeHiddenPosts(List<ModuleHiddenPostsState> target, List<ModuleHiddenPostsState> incoming) {
		foreach (ModuleHiddenPostsState incMod in incoming) {
			if (string.IsNullOrWhiteSpace(incMod.Module)) {
				continue;
			}

			ModuleHiddenPostsState? existingMod = target.FirstOrDefault(m => string.Equals(m.Module, incMod.Module, StringComparison.OrdinalIgnoreCase));
			if (existingMod == null) {
				target.Add(incMod);
				continue;
			}

			existingMod.Posts ??= [];
			Dictionary<int, HiddenPostEntryState> byId = [];
			foreach (HiddenPostEntryState entry in existingMod.Posts) {
				if (entry.PostId > 0) {
					byId.TryAdd(entry.PostId, entry);
				}
			}

			foreach (HiddenPostEntryState incEntry in incMod.Posts ?? []) {
				if (incEntry.PostId <= 0) {
					continue;
				}

				if (byId.TryGetValue(incEntry.PostId, out HiddenPostEntryState? current)) {
					if (string.IsNullOrWhiteSpace(current.PreviewUrl) && !string.IsNullOrWhiteSpace(incEntry.PreviewUrl)) {
						current.PreviewUrl = incEntry.PreviewUrl;
					}
					if (string.IsNullOrWhiteSpace(current.Note) && !string.IsNullOrWhiteSpace(incEntry.Note)) {
						current.Note = incEntry.Note;
					}
				} else {
					existingMod.Posts.Add(incEntry);
					byId[incEntry.PostId] = incEntry;
				}
			}
		}
	}

	private static void MergeExemptPosts(List<ModuleExemptPostsState> target, List<ModuleExemptPostsState> incoming) {
		foreach (ModuleExemptPostsState incMod in incoming) {
			if (string.IsNullOrWhiteSpace(incMod.Module)) {
				continue;
			}

			ModuleExemptPostsState? existingMod = target.FirstOrDefault(m => string.Equals(m.Module, incMod.Module, StringComparison.OrdinalIgnoreCase));
			if (existingMod == null) {
				target.Add(incMod);
				continue;
			}

			existingMod.Posts ??= [];
			Dictionary<int, ExemptPostEntryState> byId = [];
			foreach (ExemptPostEntryState entry in existingMod.Posts) {
				if (entry.PostId > 0) {
					byId.TryAdd(entry.PostId, entry);
				}
			}

			foreach (ExemptPostEntryState incEntry in incMod.Posts ?? []) {
				if (incEntry.PostId <= 0) {
					continue;
				}

				if (byId.TryGetValue(incEntry.PostId, out ExemptPostEntryState? current)) {
					if (string.IsNullOrWhiteSpace(current.PreviewUrl) && !string.IsNullOrWhiteSpace(incEntry.PreviewUrl)) {
						current.PreviewUrl = incEntry.PreviewUrl;
					}
					if (string.IsNullOrWhiteSpace(current.Note) && !string.IsNullOrWhiteSpace(incEntry.Note)) {
						current.Note = incEntry.Note;
					}
				} else {
					existingMod.Posts.Add(incEntry);
					byId[incEntry.PostId] = incEntry;
				}
			}
		}
	}

	private static void MergeQuickSearchPresets(List<QuickSearchPresetState> target, List<QuickSearchPresetState> incoming) {
		foreach (QuickSearchPresetState preset in incoming) {
			string normTags = NormalizeWhitespaceKey(preset.Tags);
			if (normTags.Length == 0) {
				continue;
			}
			string normName = (preset.Name ?? string.Empty).Trim();
			bool duplicate = target.Any(existing =>
				string.Equals((existing.Name ?? string.Empty).Trim(), normName, StringComparison.OrdinalIgnoreCase)
				&& string.Equals(NormalizeWhitespaceKey(existing.Tags), normTags, StringComparison.OrdinalIgnoreCase));
			if (!duplicate) {
				if (string.IsNullOrWhiteSpace(preset.Id)) {
					preset.Id = Guid.NewGuid().ToString("N");
				}
				target.Add(preset);
			}
		}
	}

	private static void MergeSubscriptions(List<ModuleSubscriptionsState> target, List<ModuleSubscriptionsState> incoming) {
		foreach (ModuleSubscriptionsState incMod in incoming) {
			if (string.IsNullOrWhiteSpace(incMod.Module)) {
				continue;
			}
			ModuleSubscriptionsState? existingMod = target.FirstOrDefault(m => string.Equals(m.Module, incMod.Module, StringComparison.OrdinalIgnoreCase));
			if (existingMod == null) {
				target.Add(incMod);
				continue;
			}

			existingMod.Groups ??= [];
			foreach (SubscriptionGroupState incGroup in incMod.Groups ?? []) {
				string groupName = (incGroup.Name ?? string.Empty).Trim();
				if (groupName.Length > 0 && !existingMod.Groups.Any(g => string.Equals(g.Name, groupName, StringComparison.OrdinalIgnoreCase))) {
					existingMod.Groups.Add(new SubscriptionGroupState {
						Name = groupName,
						IsCollapsed = incGroup.IsCollapsed,
					});
				}
			}

			existingMod.Items ??= [];
			foreach (SubscriptionItemState incItem in incMod.Items ?? []) {
				int? incPool = incItem.PoolId is > 0 ? incItem.PoolId : null;
				string incKey = incPool.HasValue
					? $"pool:{incPool.Value}"
					: NormalizeWhitespaceKey(incItem.Tags);
				if (incKey.Length == 0) {
					continue;
				}

				bool duplicate = existingMod.Items.Any(existing => {
					int? exPool = existing.PoolId is > 0 ? existing.PoolId : null;
					string exKey = exPool.HasValue
						? $"pool:{exPool.Value}"
						: NormalizeWhitespaceKey(existing.Tags);
					return string.Equals(exKey, incKey, StringComparison.OrdinalIgnoreCase);
				});

				if (!duplicate) {
					if (string.IsNullOrWhiteSpace(incItem.Id)) {
						incItem.Id = Guid.NewGuid().ToString("N");
					}
					existingMod.Items.Add(incItem);
				}
			}
		}
	}

	private static string NormalizeTagArrayKey(string[]? tags) =>
		tags == null ? string.Empty : string.Join(' ', tags.Select(t => t.Trim()).Where(t => t.Length > 0));

	private static string NormalizeTagListKey(List<string>? tags) =>
		tags == null ? string.Empty : string.Join(' ', tags.Select(t => t.Trim()).Where(t => t.Length > 0));

	private static string NormalizeWhitespaceKey(string? text) =>
		string.IsNullOrWhiteSpace(text)
			? string.Empty
			: string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

	private static T DeepClone<T>(T value) =>
		JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value))!;
}
