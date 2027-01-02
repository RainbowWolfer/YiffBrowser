using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.BaseFramework.Modules;

/// <summary>
/// Coordinates taskbar grouping (<c>AppUserModelID</c>) and active-window site overlay icons
/// across all independent site module windows (E621 family and FurAffinity).
/// </summary>
public static class SiteWindowTaskbarCoordinator {
	private const string GroupedAppUserModelId = "RainbowWolfer.YiffBrowser";

	private static readonly List<WindowEntry> Entries = [];
	private static WindowEntry? activeEntry;

	public static void Register(WindowBase window, string moduleId, BitmapImage appIcon, BitmapImage? siteIcon, BitmapImage? siteOverlayIcon) {
		WindowEntry entry = new(window, moduleId, appIcon, siteIcon, siteOverlayIcon);
		Entries.Add(entry);
		activeEntry ??= entry;

		window.SourceInitialized += OnSourceInitialized;
		window.Activated += OnWindowActivated;
		window.IsVisibleChanged += OnWindowIsVisibleChanged;
		window.Closed += OnWindowClosed;

		ApplyPresentation(entry, AppSettingsService.Instance.Model.SeparateTaskbarIcons, applyAppId: false);
	}

	public static void ApplyAll(bool separateTaskbarIcons) {
		foreach (WindowEntry entry in Entries) {
			ApplyPresentation(entry, separateTaskbarIcons, applyAppId: true);
		}
		if (!separateTaskbarIcons) {
			SyncGroupedOverlays();
		}
	}

	private static WindowEntry? FindEntry(object? sender) {
		if (sender is not WindowBase window) {
			return null;
		}
		return Entries.FirstOrDefault(e => ReferenceEquals(e.Window, window));
	}

	private static void OnSourceInitialized(object? sender, EventArgs e) {
		if (FindEntry(sender) is { } entry) {
			ApplyPresentation(entry, AppSettingsService.Instance.Model.SeparateTaskbarIcons, applyAppId: true);
		}
	}

	private static void OnWindowActivated(object? sender, EventArgs e) {
		if (FindEntry(sender) is not { } entry) {
			return;
		}
		activeEntry = entry;
		if (!AppSettingsService.Instance.Model.SeparateTaskbarIcons) {
			SyncGroupedOverlays();
		}
	}

	private static void OnWindowIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (FindEntry(sender) is not { } entry) {
			return;
		}

		if (entry.Window.IsVisible) {
			if (activeEntry == null || !activeEntry.Window.IsVisible) {
				activeEntry = entry;
			}
		} else if (ReferenceEquals(activeEntry, entry)) {
			activeEntry = Entries.FirstOrDefault(x => x != entry && x.Window.IsVisible);
		}

		if (!AppSettingsService.Instance.Model.SeparateTaskbarIcons) {
			SyncGroupedOverlays();
		}
	}

	private static void OnWindowClosed(object? sender, EventArgs e) {
		if (FindEntry(sender) is not { } entry) {
			return;
		}

		entry.Window.SourceInitialized -= OnSourceInitialized;
		entry.Window.Activated -= OnWindowActivated;
		entry.Window.IsVisibleChanged -= OnWindowIsVisibleChanged;
		entry.Window.Closed -= OnWindowClosed;

		Entries.Remove(entry);
		if (ReferenceEquals(activeEntry, entry)) {
			activeEntry = Entries.FirstOrDefault(x => x.Window.IsVisible) ?? Entries.FirstOrDefault();
			if (!AppSettingsService.Instance.Model.SeparateTaskbarIcons) {
				SyncGroupedOverlays();
			}
		}
	}

	private static void ApplyPresentation(WindowEntry entry, bool separateTaskbarIcons, bool applyAppId) {
		if (applyAppId) {
			string appId = separateTaskbarIcons
				? $"{GroupedAppUserModelId}.{entry.ModuleId}"
				: GroupedAppUserModelId;
			WindowTaskbarHelper.SetAppUserModelId(entry.Window, appId);
		}

		entry.Window.TaskbarItemInfo ??= new TaskbarItemInfo();
		if (separateTaskbarIcons) {
			entry.Window.Icon = entry.SiteIcon ?? entry.AppIcon;
			entry.Window.TaskbarItemInfo.Overlay = null;
		} else {
			entry.Window.Icon = entry.AppIcon;
			SyncGroupedOverlays();
		}
	}

	private static void SyncGroupedOverlays() {
		WindowEntry? active = activeEntry is { Window.IsVisible: true }
			? activeEntry
			: Entries.FirstOrDefault(x => x.Window.IsVisible) ?? Entries.FirstOrDefault();
		BitmapImage? overlay = active?.SiteOverlayIcon;

		foreach (WindowEntry entry in Entries) {
			entry.Window.TaskbarItemInfo ??= new TaskbarItemInfo();
			if (!ReferenceEquals(entry.Window.TaskbarItemInfo.Overlay, overlay)) {
				entry.Window.TaskbarItemInfo.Overlay = overlay;
			}
		}
	}

	public static BitmapImage? LoadFrozenBitmap(string url, int decodePixelWidth) {
		if (string.IsNullOrWhiteSpace(url)) {
			return null;
		}

		BitmapImage bitmap = new();
		bitmap.BeginInit();
		bitmap.UriSource = new Uri(url);
		if (decodePixelWidth > 0) {
			bitmap.DecodePixelWidth = decodePixelWidth;
		}
		bitmap.CacheOption = BitmapCacheOption.OnLoad;
		bitmap.EndInit();
		bitmap.Freeze();
		return bitmap;
	}

	private sealed record WindowEntry(
		WindowBase Window,
		string ModuleId,
		BitmapImage AppIcon,
		BitmapImage? SiteIcon,
		BitmapImage? SiteOverlayIcon
	);
}
