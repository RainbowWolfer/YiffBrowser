using DevExpress.Mvvm;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Parameters;
using YiffBrowser.Resources.Icons;

namespace YiffBrowser.E621.Views;

public partial class E621MainWindow : WindowBase, IMainWindow {
	private const string GroupedAppUserModelId = "RainbowWolfer.YiffBrowser";

	private static readonly List<E621MainWindow> OpenWindows = [];
	private static E621MainWindow? activeGroupedWindow;

	public ModuleType ModuleType { get; }

	internal static ViewModels.E621MainViewModel? TryGetOpenMainViewModel(ModuleType moduleType) {
		E621MainWindow? window = OpenWindows.FirstOrDefault(w => w.ModuleType == moduleType);
		return window?.Root.Child is E621MainView { DataContext: ViewModels.E621MainViewModel vm } ? vm : null;
	}

	private readonly BitmapImage appIcon;
	private readonly BitmapImage? siteIcon;
	private readonly BitmapImage? siteOverlayIcon;

	public E621MainWindow(ViewParameter viewParameter) {
		InitializeComponent();

		ModuleType = viewParameter.ModuleType;
		Title = $"{AppConfig.DisplayAppName} - {viewParameter.ModuleType.GetDisplayName()}";

		Root.Child = new E621MainView(viewParameter);

		appIcon = LoadFrozenBitmap(IconResources.App.AppIcon_PNG, decodePixelWidth: 0)!;
		string siteIconUrl = GetSiteIconUrl(viewParameter.ModuleType);
		siteIcon = LoadFrozenBitmap(siteIconUrl, decodePixelWidth: 0);
		siteOverlayIcon = LoadFrozenBitmap(siteIconUrl, decodePixelWidth: 32);

		TaskbarItemInfo ??= new TaskbarItemInfo();

		OpenWindows.Add(this);
		activeGroupedWindow ??= this;

		SourceInitialized += OnSourceInitialized;
		Activated += OnWindowActivated;
		IsVisibleChanged += OnWindowIsVisibleChanged;
		Closing += OnWindowClosing;
		Closed += OnWindowClosed;
		IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(OnAppSettingsChanged);

		ApplyTaskbarPresentation(AppSettingsService.Instance.Model.SeparateTaskbarIcons, applyAppId: false);
	}

	private void OnSourceInitialized(object? sender, EventArgs e) {
		ApplyTaskbarPresentation(AppSettingsService.Instance.Model.SeparateTaskbarIcons, applyAppId: true);
	}

	private void OnWindowActivated(object? sender, EventArgs e) {
		activeGroupedWindow = this;
		if (!AppSettingsService.Instance.Model.SeparateTaskbarIcons) {
			SyncGroupedOverlays();
		}
	}

	private void OnWindowIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
		if (IsVisible) {
			if (activeGroupedWindow == null || !activeGroupedWindow.IsVisible) {
				activeGroupedWindow = this;
			}
		} else if (ReferenceEquals(activeGroupedWindow, this)) {
			activeGroupedWindow = OpenWindows.FirstOrDefault(w => w != this && w.IsVisible);
		}

		if (!AppSettingsService.Instance.Model.SeparateTaskbarIcons) {
			SyncGroupedOverlays();
		}
	}

	private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e) {
		if (Root.Child is E621MainView { DataContext: ViewModels.E621MainViewModel vm }) {
			vm.FlushSessionSnapshot();
		}
	}

	private void OnWindowClosed(object? sender, EventArgs e) {
		SourceInitialized -= OnSourceInitialized;
		Activated -= OnWindowActivated;
		IsVisibleChanged -= OnWindowIsVisibleChanged;
		Closing -= OnWindowClosing;
		Closed -= OnWindowClosed;
		IoC.EventAggregator.GetEvent<AppSettingsChangedEvent>().Unsubscribe(OnAppSettingsChanged);

		OpenWindows.Remove(this);
		if (ReferenceEquals(activeGroupedWindow, this)) {
			activeGroupedWindow = OpenWindows.FirstOrDefault(w => w.IsVisible) ?? OpenWindows.FirstOrDefault();
			if (!AppSettingsService.Instance.Model.SeparateTaskbarIcons) {
				SyncGroupedOverlays();
			}
		}
	}

	private void OnAppSettingsChanged(AppSettingsChangedEventArgs args) {
		if (!Dispatcher.CheckAccess()) {
			Dispatcher.BeginInvoke(() => ApplyTaskbarPresentation(args.Model.SeparateTaskbarIcons, applyAppId: true));
			return;
		}

		ApplyTaskbarPresentation(args.Model.SeparateTaskbarIcons, applyAppId: true);
	}

	private void ApplyTaskbarPresentation(bool separateTaskbarIcons, bool applyAppId) {
		if (applyAppId) {
			string appId = separateTaskbarIcons
				? $"{GroupedAppUserModelId}.{ModuleType}"
				: GroupedAppUserModelId;
			WindowTaskbarHelper.SetAppUserModelId(this, appId);
		}

		TaskbarItemInfo ??= new TaskbarItemInfo();
		if (separateTaskbarIcons) {
			Icon = siteIcon ?? appIcon;
			TaskbarItemInfo.Overlay = null;
		} else {
			Icon = appIcon;
			SyncGroupedOverlays();
		}
	}

	/// <summary>
	/// Windows Taskbar shows the overlay of whichever window it treats as the group's primary button
	/// (usually the first window created). Mirroring the active window's site overlay across all
	/// grouped windows makes the badge follow focus immediately.
	/// </summary>
	private static void SyncGroupedOverlays() {
		E621MainWindow? active = activeGroupedWindow is { IsVisible: true }
			? activeGroupedWindow
			: OpenWindows.FirstOrDefault(w => w.IsVisible) ?? OpenWindows.FirstOrDefault();
		BitmapImage? overlay = active?.siteOverlayIcon;

		foreach (E621MainWindow window in OpenWindows) {
			window.TaskbarItemInfo ??= new TaskbarItemInfo();
			if (!ReferenceEquals(window.TaskbarItemInfo.Overlay, overlay)) {
				window.TaskbarItemInfo.Overlay = overlay;
			}
		}
	}

	private static string GetSiteIconUrl(ModuleType moduleType) => moduleType switch {
		ModuleType.E621 => IconResources.Sites.E621Icon_PNG,
		ModuleType.E6AI => IconResources.Sites.E6AI_PNG,
		ModuleType.E926 => IconResources.Sites.E621Icon_PNG,
		ModuleType.Floofgens => IconResources.Sites.Floofgens_PNG,
		ModuleType.BlepArt => IconResources.Sites.BlepArt_PNG,
		_ => string.Empty,
	};

	private static BitmapImage? LoadFrozenBitmap(string url, int decodePixelWidth) {
		if (url.IsBlank()) {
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

}

public class E621MainWindowViewModel() : ViewModelBase {

}
