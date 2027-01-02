using DevExpress.Mvvm;
using Mapster;
using MapsterMapper;
using Newtonsoft.Json;
using RW.Base.WPF.Events;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using YiffBrowser.BaseFramework;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Enums;
using YiffBrowser.BaseFramework.Events;
using YiffBrowser.BaseFramework.Interfaces;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.BaseFramework.ViewModels;
using YiffBrowser.BaseFramework.Views.Dialogs;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Services;
using YiffBrowser.E621.Views;

namespace YiffBrowser.E621.Tests;

public class E621PaginatorTests {

	[Theory]
	[InlineData(0, 75, 0)]
	[InlineData(1, 75, 1)]
	[InlineData(75, 75, 1)]
	[InlineData(76, 75, 2)]
	[InlineData(75, 25, 3)]
	[InlineData(76, 25, 4)]
	[InlineData(300, 150, 2)]
	[InlineData(301, 150, 3)]
	[InlineData(320, 320, 1)]
	[InlineData(240000, 320, E621API.MaxNumberedPages)]
	[InlineData(240001, 320, E621API.MaxNumberedPages)]
	[InlineData(240001, 75, E621API.MaxNumberedPages)]
	[InlineData(100, 0, 0)]
	[InlineData(-1, 75, 0)]
	public void ToMaxPage_caps_numbered_pagination(int count, int pageLimit, int expected) {
		Assert.Equal(expected, E621API.ToMaxPage(count, pageLimit));
	}

	[Theory]
	[InlineData(0, 75)]
	[InlineData(-10, 75)]
	[InlineData(1, 1)]
	[InlineData(25, 25)]
	[InlineData(75, 75)]
	[InlineData(150, 150)]
	[InlineData(320, 320)]
	[InlineData(321, 320)]
	[InlineData(1000, 320)]
	public void NormalizePostsPerPage_DefaultsZeroAndClampsApiRange(int input, int expected) {
		Assert.Equal(expected, AppSettingsModel.NormalizePostsPerPage(input));
	}

	[Theory]
	[InlineData(0, 25)]
	[InlineData(-5, 25)]
	[InlineData(5, 10)]
	[InlineData(10, 10)]
	[InlineData(25, 25)]
	[InlineData(75, 75)]
	[InlineData(320, 320)]
	[InlineData(500, 320)]
	public void NormalizeCommentsPerPage_DefaultsZeroAndClampsRange(int input, int expected) {
		Assert.Equal(expected, AppSettingsModel.NormalizeCommentsPerPage(input));
	}

	[Fact]
	public void AppSettingsModel_LegacyJsonWithoutPostsPerPage_DefaultsTo75_AndPaginatorModes() {
		AppSettingsModel legacy = JsonConvert.DeserializeObject<AppSettingsModel>("{}")!;
		Assert.Equal(AppSettingsModel.DefaultPostsPerPage, legacy.PostsPerPage);
		Assert.Equal(AppSettingsModel.DefaultCommentsPerPage, legacy.CommentsPerPage);
		Assert.Equal(ListPaginationMode.Paginator, legacy.PostsPaginationMode);
		Assert.Equal(ListPaginationMode.Paginator, legacy.CommentsPaginationMode);

		AppSettingsModel explicitZero = JsonConvert.DeserializeObject<AppSettingsModel>("{\"PostsPerPage\":0,\"CommentsPerPage\":0}")!;
		Assert.Equal(AppSettingsModel.DefaultPostsPerPage, AppSettingsModel.NormalizePostsPerPage(explicitZero.PostsPerPage));
		Assert.Equal(AppSettingsModel.DefaultCommentsPerPage, AppSettingsModel.NormalizeCommentsPerPage(explicitZero.CommentsPerPage));
	}

	[Theory]
	[InlineData(0, 25, 1, null, false, 1)]
	[InlineData(0, 25, 1, null, true, 2)]
	[InlineData(12, 25, 1, 1, false, 1)]
	[InlineData(24, 25, 1, null, false, 1)]
	[InlineData(25, 25, 1, null, true, 1)]
	[InlineData(26, 25, 1, null, true, 2)]
	[InlineData(139, 25, 1, null, true, 6)]
	[InlineData(139, 25, 4, 4, false, 4)]
	[InlineData(24, 25, 1, null, true, 2)]
	[InlineData(20, 25, 2, null, true, 3)]
	public void CalculateCommentsMaxPage_HandlesCounts_ExactMultiples_AndKnownBounds(
		int postCommentCount,
		int pageSize,
		int currentPage,
		int? knownExactMaxPage,
		bool lastPageWasFull,
		int expected
	) {
		int actual = PostDetailDockView.CalculateCommentsMaxPage(
			postCommentCount,
			pageSize,
			currentPage,
			knownExactMaxPage,
			lastPageWasFull);
		Assert.Equal(expected, actual);
	}

	[Fact]
	public void ViewConfigService_PostsPaginationMode_SyncsBidirectionallyWithAppSettings() {
		WpfTestApplicationHost.Run(() => {
			InMemorySettingsService settings = new();
			InMemoryProfileService profile = new();
			EventAggregator aggregator = new();
			int eventCount = 0;
			aggregator.GetEvent<AppSettingsChangedEvent>().Subscribe(_ => eventCount++);

			ViewConfigService service = new(settings, profile, aggregator);
			((RW.Base.WPF.Interfaces.IAppInitialize)service).AppInitialize(null!);

			Assert.Equal(ListPaginationMode.Paginator, service.PostsPaginationMode);
			Assert.True(service.IsPostsPaginatorMode);
			Assert.False(service.IsPostsInfiniteScrollMode);

			service.IsPostsInfiniteScrollMode = true;
			Assert.Equal(ListPaginationMode.InfiniteScroll, settings.Model.PostsPaginationMode);
			Assert.True(service.IsPostsInfiniteScrollMode);
			Assert.False(service.IsPostsPaginatorMode);
			Assert.Equal(1, eventCount);

			settings.Model.PostsPaginationMode = ListPaginationMode.Paginator;
			aggregator.GetEvent<AppSettingsChangedEvent>().Publish(new AppSettingsChangedEventArgs(settings.Model));
			Assert.Equal(ListPaginationMode.Paginator, service.PostsPaginationMode);
			Assert.True(service.IsPostsPaginatorMode);
			Assert.Equal(2, eventCount);
		});
	}

	[Fact]
	public void PostImageLoader_SuspendOffscreen_ReleasesCacheSubscription_UntilReinitialized() {
		string previewUrl = $"https://static1.e621.net/data/preview/test_{Guid.NewGuid():N}.jpg";
		string sampleUrl = $"https://static1.e621.net/data/sample/test_{Guid.NewGuid():N}.jpg";
		YiffBrowser.E621.Models.E621.E621Post post = new() {
			ID = 987654,
			Preview = new YiffBrowser.E621.Models.E621.Preview { URL = previewUrl },
			Sample = new YiffBrowser.E621.Models.E621.Sample { URL = sampleUrl },
		};

		using PostImageLoader loader = new(post);
		typeof(BitmapCacheItem).GetProperty(nameof(BitmapCacheItem.HasCompleted))!.SetValue(loader.Preview, true);
		typeof(BitmapCacheItem).GetProperty(nameof(BitmapCacheItem.HasCompleted))!.SetValue(loader.Sample, true);

		Assert.True(loader.IsSubscribed);
		Assert.False(BitmapCacheService.CanEvict(previewUrl));
		Assert.False(BitmapCacheService.CanEvict(sampleUrl));

		loader.SuspendOffscreen();
		Assert.False(loader.IsSubscribed);
		Assert.True(BitmapCacheService.CanEvict(previewUrl));
		Assert.True(BitmapCacheService.CanEvict(sampleUrl));

		loader.EnsureSubscribed();
		Assert.True(loader.IsSubscribed);
		Assert.False(BitmapCacheService.CanEvict(previewUrl));
		Assert.False(BitmapCacheService.CanEvict(sampleUrl));
	}

	[Fact]
	public void SyncObservablePosts_IncrementalAppend_PreservesTwoWayListBoxSelectedItem() {
		WpfTestApplicationHost.Run(() => {
			YiffBrowser.E621.Models.E621.E621Post post1 = new() { ID = 1001 };
			YiffBrowser.E621.Models.E621.E621Post post2 = new() { ID = 1002 };
			YiffBrowser.E621.Models.E621.E621Post post3 = new() { ID = 1003 };
			YiffBrowser.E621.Models.E621.E621Post post4 = new() { ID = 1004 };

			SelectedPostHost hostVm = new();
			PostsViewModel.SyncObservablePosts(hostVm.VisiblePosts, [post1, post2]);
			hostVm.CurrentPost = post2;

			ListBox slideListBox = new() {
				DataContext = hostVm,
			};
			slideListBox.SetBinding(ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(nameof(SelectedPostHost.VisiblePosts)));
			slideListBox.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new System.Windows.Data.Binding(nameof(SelectedPostHost.CurrentPost)) {
				Mode = System.Windows.Data.BindingMode.TwoWay,
			});

			slideListBox.Measure(new Size(300, 80));
			slideListBox.Arrange(new Rect(0, 0, 300, 80));
			slideListBox.UpdateLayout();

			Assert.Same(post2, hostVm.CurrentPost);

			// Appending Page 2 posts while PostDetailView's SlidePanel ListBox is bound TwoWay must NOT reset CurrentPost to null.
			PostsViewModel.SyncObservablePosts(hostVm.VisiblePosts, [post1, post2, post3, post4]);
			slideListBox.UpdateLayout();

			Assert.Same(post2, hostVm.CurrentPost);
			Assert.Equal([1001, 1002, 1003, 1004], hostVm.VisiblePosts.Select(p => p.ID));
		});
	}

	private sealed class SelectedPostHost : BindableBase {
		public ObservableCollection<YiffBrowser.E621.Models.E621.E621Post> VisiblePosts { get; } = [];
		public YiffBrowser.E621.Models.E621.E621Post? CurrentPost {
			get => GetProperty(() => CurrentPost);
			set => SetProperty(() => CurrentPost, value);
		}
	}

	[Fact]
	public void PostsView_And_PostDetailDockView_XamlStructure_MeetsDualPaginationContracts() {
		string repoRoot = FindRepoRoot();
		System.Xml.Linq.XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

		string postsXamlPath = Path.Combine(repoRoot, "Source", "Modules", "YiffBrowser.E621", "Views", "PostsView.xaml");
		System.Xml.Linq.XDocument postsDoc = System.Xml.Linq.XDocument.Load(postsXamlPath);

		System.Xml.Linq.XElement prevBtn = Assert.Single(postsDoc.Descendants(), e => (string?)e.Attribute(xNs + "Name") == "PreviousPageButton");
		System.Xml.Linq.XElement nextBtn = Assert.Single(postsDoc.Descendants(), e => (string?)e.Attribute(xNs + "Name") == "NextPageButton");
		Assert.Contains("IsPaginatorMode", (string?)prevBtn.Attribute("Visibility") ?? string.Empty);
		Assert.Contains("IsPaginatorMode", (string?)nextBtn.Attribute("Visibility") ?? string.Empty);

		System.Xml.Linq.XElement currentBtn = Assert.Single(postsDoc.Descendants(), e => (string?)e.Attribute(xNs + "Name") == "CurrentPageButton");
		System.Xml.Linq.XElement currentText = Assert.Single(currentBtn.Descendants(), e => e.Name.LocalName == "TextBlock");
		Assert.Equal("{Binding CurrentPageDisplayText}", (string?)currentText.Attribute("Text"));

		System.Xml.Linq.XElement infiniteFooter = Assert.Single(postsDoc.Descendants(), e => (string?)e.Attribute(xNs + "Name") == "PostsInfiniteScrollFooter");
		System.Xml.Linq.XElement footerSpinner = Assert.Single(infiniteFooter.Descendants(), e => e.Name.LocalName == "CircleProgressBar");
		Assert.DoesNotContain("True", (string?)footerSpinner.Attribute("IsIndeterminate") ?? string.Empty);

		string dockXamlPath = Path.Combine(repoRoot, "Source", "Modules", "YiffBrowser.E621", "Views", "PostDetailDockView.xaml");
		System.Xml.Linq.XDocument dockDoc = System.Xml.Linq.XDocument.Load(dockXamlPath);
		System.Xml.Linq.XElement commentsPaginatorBar = Assert.Single(dockDoc.Descendants(), e => (string?)e.Attribute(xNs + "Name") == "CommentsPaginatorBar");
		Assert.Contains("ShowCommentsPaginatorBar", (string?)commentsPaginatorBar.Attribute("Visibility") ?? string.Empty);
	}

	[Fact]
	public void SettingsPackageService_RoundTripsAndClampsPostsPerPage() {
		InMemorySettingsService srcSettings = new();
		srcSettings.Model.PostsPerPage = 150;
		srcSettings.Model.CommentsPerPage = 50;
		srcSettings.Model.PostsPaginationMode = ListPaginationMode.InfiniteScroll;
		srcSettings.Model.CommentsPaginationMode = ListPaginationMode.InfiniteScroll;
		InMemoryProfileService srcProfile = new();
		InMemoryVideoControlsService srcVideo = new();
		ShortcutService srcShortcuts = new(srcSettings);

		SettingsPackageService exporter = new(srcSettings, srcProfile, srcVideo, srcShortcuts);
		SettingsPackageModel package = exporter.CreatePackage(SettingsPackageSections.GeneralSettings);
		string json = exporter.SerializePackage(package);

		InMemorySettingsService dstSettings = new();
		InMemoryProfileService dstProfile = new();
		InMemoryVideoControlsService dstVideo = new();
		ShortcutService dstShortcuts = new(dstSettings);

		SettingsPackageService importer = new(dstSettings, dstProfile, dstVideo, dstShortcuts);
		SettingsPackageModel parsed = importer.DeserializePackage(json);
		importer.ImportPackage(parsed, SettingsPackageSections.GeneralSettings, ListImportMode.MergeDeduplicate);

		Assert.Equal(150, dstSettings.Model.PostsPerPage);
		Assert.Equal(50, dstSettings.Model.CommentsPerPage);
		Assert.Equal(ListPaginationMode.InfiniteScroll, dstSettings.Model.PostsPaginationMode);
		Assert.Equal(ListPaginationMode.InfiniteScroll, dstSettings.Model.CommentsPaginationMode);

		parsed.GeneralSettings!.PostsPerPage = 999;
		parsed.GeneralSettings.CommentsPerPage = 999;
		importer.ImportPackage(parsed, SettingsPackageSections.GeneralSettings, ListImportMode.MergeDeduplicate);
		Assert.Equal(AppSettingsModel.MaxPostsPerPage, dstSettings.Model.PostsPerPage);
		Assert.Equal(AppSettingsModel.MaxCommentsPerPage, dstSettings.Model.CommentsPerPage);

		parsed.GeneralSettings.PostsPerPage = 0;
		parsed.GeneralSettings.CommentsPerPage = 0;
		importer.ImportPackage(parsed, SettingsPackageSections.GeneralSettings, ListImportMode.MergeDeduplicate);
		Assert.Equal(AppSettingsModel.DefaultPostsPerPage, dstSettings.Model.PostsPerPage);
		Assert.Equal(AppSettingsModel.DefaultCommentsPerPage, dstSettings.Model.CommentsPerPage);
	}

	[Fact]
	public void CustomDownloadViewModel_OrderedPostIds_ComputesMaxPageFromConfiguredPageLimit() {
		InMemoryE621ProfileService e621Profile = new();
		CustomDownloadViewModel vm = new(api: null!, pageLimit: 2, profileService: e621Profile) {
			ParentViewModel = null!,
			Tags = [],
			AppSettingsDownloadFolder = "C:\\Downloads",
			CurrentPage = 1,
			OrderedPostIds = [101, 102, 103, 104, 105],
		};

		vm.Initialize();
		Assert.True(vm.IsMaxPageKnown);
		Assert.Equal(3, vm.MaxPage);
	}

	[Fact]
	public void AppSettingsDialog_BrowsingTab_PostsPerPageControlAndPresets_BindWithZeroErrors() {
		WpfTestApplicationHost.Run(() => {
			string tempRoot = Path.Combine(Path.GetTempPath(), $"YiffBrowser_PostsPerPageUiTest_{Guid.NewGuid():N}");
			Directory.CreateDirectory(tempRoot);
			try {
				AppFolderConfig folderConfig = new(new AppManagerEx(), Path.Combine(tempRoot, "App"), Path.Combine(tempRoot, "Local"), setGlobalInstance: false);
				folderConfig.Initialize();

				InMemorySettingsService settingsService = new();
				settingsService.Model.PostsPerPage = 75;
				InMemoryProfileService profileService = new();
				InMemoryVideoControlsService videoService = new();
				ShortcutService shortcutService = new(settingsService);
				EventAggregator eventAggregator = new();
				SettingsPackageService packageService = new(settingsService, profileService, videoService, shortcutService, eventAggregator);
				TypeAdapterConfig mapsterConfig = new();
				Mapper mapper = new(mapsterConfig);

				AppSettingsDialogViewModel vm = new(
					eventAggregator,
					null!,
					settingsService,
					new LocalizationService(eventAggregator, settingsService, folderConfig, null, registerAsGlobal: false),
					videoService,
					new NoOpDownloadService(),
					shortcutService,
					packageService,
					mapper,
					new AppManagerEx(),
					folderConfig);

				((ISupportParameter)vm).Parameter = new object();
				((ISupportParentViewModel)vm).ParentViewModel = new object();
				vm.SelectedTabIndex = 2;

				Assert.Equal(75, vm.PostsPerPage);
				Assert.Contains(vm.AvailablePostsPerPagePresets, p => p.Value == 75);
				Assert.Contains(vm.AvailablePostsPerPagePresets, p => p.Value == 320);

				List<string> bindingErrors = [];
				BindingErrorTraceListener listener = new(bindingErrors);
				SourceLevels previousLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
				PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning | SourceLevels.Error;
				PresentationTraceSources.DataBindingSource.Listeners.Add(listener);

				try {
					UserControl dialogControl = LoadAppSettingsDialogFromSourceXaml();
					dialogControl.DataContext = vm;

					Border host = new() {
						Width = 960,
						Height = 640,
						Background = (Brush)Application.Current!.FindResource("RegionBrush"),
						Child = dialogControl,
					};

					host.Measure(new Size(960, 640));
					host.Arrange(new Rect(0, 0, 960, 640));
					host.UpdateLayout();

					NumericUpDown? upDown = FindByAutomationId<NumericUpDown>(host, "PostsPerPageUpDown");
					Assert.NotNull(upDown);
					Assert.Equal(1d, upDown.Minimum);
					Assert.Equal(320d, upDown.Maximum);
					Assert.Equal(75d, upDown.Value);

					FrameworkElement? presetButton = FindByAutomationId<FrameworkElement>(host, "PostsPerPagePresetsButton");
					Assert.NotNull(presetButton);

					PostsPerPagePreset preset150 = vm.AvailablePostsPerPagePresets.Single(p => p.Value == 150);
					vm.ApplyPostsPerPagePresetCommand.Execute(preset150);
					host.UpdateLayout();

					Assert.Equal(150, vm.PostsPerPage);
					Assert.Equal(150, vm.Model.PostsPerPage);
					Assert.Equal(150d, upDown.Value);

					upDown.Value = 200;
					host.UpdateLayout();
					Assert.Equal(200, vm.PostsPerPage);
					Assert.Equal(200, vm.Model.PostsPerPage);

					System.Windows.Controls.ComboBox? postsModeCombo = FindByAutomationId<System.Windows.Controls.ComboBox>(host, "PostsPaginationModeComboBox");
					System.Windows.Controls.ComboBox? commentsModeCombo = FindByAutomationId<System.Windows.Controls.ComboBox>(host, "CommentsPaginationModeComboBox");
					NumericUpDown? commentsUpDown = FindByAutomationId<NumericUpDown>(host, "CommentsPerPageUpDown");
					Assert.NotNull(postsModeCombo);
					Assert.NotNull(commentsModeCombo);
					Assert.NotNull(commentsUpDown);
					Assert.Equal(ListPaginationMode.Paginator, postsModeCombo.SelectedValue);
					Assert.Equal(ListPaginationMode.Paginator, commentsModeCombo.SelectedValue);
					Assert.Equal(25d, commentsUpDown.Value);

					postsModeCombo.SelectedValue = ListPaginationMode.InfiniteScroll;
					commentsModeCombo.SelectedValue = ListPaginationMode.InfiniteScroll;
					PostsPerPagePreset commentPreset50 = vm.AvailableCommentsPerPagePresets.Single(p => p.Value == 50);
					vm.ApplyCommentsPerPagePresetCommand.Execute(commentPreset50);
					host.UpdateLayout();

					Assert.Equal(ListPaginationMode.InfiniteScroll, vm.Model.PostsPaginationMode);
					Assert.Equal(ListPaginationMode.InfiniteScroll, vm.Model.CommentsPaginationMode);
					Assert.Equal(50, vm.CommentsPerPage);
					Assert.Equal(50, vm.Model.CommentsPerPage);
					Assert.Equal(50d, commentsUpDown.Value);

					string? previewPath = Environment.GetEnvironmentVariable("YIFFBROWSER_RENDER_BROWSING_PREVIEW");
					if (!string.IsNullOrWhiteSpace(previewPath)) {
						string? dir = Path.GetDirectoryName(previewPath);
						if (!string.IsNullOrEmpty(dir)) {
							Directory.CreateDirectory(dir);
						}
						RenderTargetBitmap rtb = new(960, 640, 96, 96, PixelFormats.Pbgra32);
						rtb.Render(host);
						PngBitmapEncoder encoder = new();
						encoder.Frames.Add(BitmapFrame.Create(rtb));
						using FileStream fs = File.Create(previewPath);
						encoder.Save(fs);
					}

					PresentationTraceSources.DataBindingSource.Flush();
					Assert.Empty(bindingErrors);
				} finally {
					PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
					PresentationTraceSources.DataBindingSource.Switch.Level = previousLevel;
				}
			} finally {
				try {
					if (Directory.Exists(tempRoot)) {
						Directory.Delete(tempRoot, recursive: true);
					}
				} catch (IOException) {
				}
			}
		});
	}

	private static UserControl LoadAppSettingsDialogFromSourceXaml() {
		string repoRoot = FindRepoRoot();
		string xamlPath = Path.Combine(repoRoot, "Source", "YiffBrowser.BaseFramework", "Views", "Dialogs", "AppSettingsDialog.xaml");
		string raw = File.ReadAllText(xamlPath);

		// Strip code-behind class, IoC DISource DataContext, and code-behind Click handler so XamlReader parses the full real XAML.
		string sanitized = Regex.Replace(raw, @"\bx:Class=""[^""]+""", "");
		sanitized = Regex.Replace(sanitized, @"DataContext=""\{base:DISource[^""]+\}""", "");
		sanitized = Regex.Replace(sanitized, @"\bClick=""InsertFileNameMacro_Click""", "");
		sanitized = Regex.Replace(sanitized, @"xmlns:c=""clr-namespace:YiffBrowser\.BaseFramework\.Controls""", @"xmlns:c=""clr-namespace:YiffBrowser.BaseFramework.Controls;assembly=YiffBrowser.BaseFramework""");
		sanitized = Regex.Replace(sanitized, @"xmlns:bf=""clr-namespace:YiffBrowser\.BaseFramework""", @"xmlns:bf=""clr-namespace:YiffBrowser.BaseFramework;assembly=YiffBrowser.BaseFramework""");
		sanitized = Regex.Replace(sanitized, @"xmlns:enums=""clr-namespace:YiffBrowser\.BaseFramework\.Enums""", @"xmlns:enums=""clr-namespace:YiffBrowser.BaseFramework.Enums;assembly=YiffBrowser.BaseFramework""");
		sanitized = Regex.Replace(sanitized, @"xmlns:ex=""clr-namespace:YiffBrowser\.BaseFramework\.Extensions""", @"xmlns:ex=""clr-namespace:YiffBrowser.BaseFramework.Extensions;assembly=YiffBrowser.BaseFramework""");
		sanitized = Regex.Replace(sanitized, @"xmlns:loc=""clr-namespace:YiffBrowser\.BaseFramework\.Localization""", @"xmlns:loc=""clr-namespace:YiffBrowser.BaseFramework.Localization;assembly=YiffBrowser.BaseFramework""");
		sanitized = Regex.Replace(sanitized, @"xmlns:local=""clr-namespace:YiffBrowser\.BaseFramework\.Views\.Dialogs""", @"xmlns:local=""clr-namespace:YiffBrowser.BaseFramework.Views.Dialogs;assembly=YiffBrowser.BaseFramework""");
		sanitized = Regex.Replace(sanitized, @"xmlns:models=""clr-namespace:YiffBrowser\.BaseFramework\.Models""", @"xmlns:models=""clr-namespace:YiffBrowser.BaseFramework.Models;assembly=YiffBrowser.BaseFramework""");
		sanitized = Regex.Replace(sanitized, @"xmlns:services=""clr-namespace:YiffBrowser\.BaseFramework\.Services""", @"xmlns:services=""clr-namespace:YiffBrowser.BaseFramework.Services;assembly=YiffBrowser.BaseFramework""");

		return (UserControl)XamlReader.Parse(sanitized);
	}

	private static string FindRepoRoot() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate YiffBrowser.slnx from test base directory.");
	}

	private static T? FindByAutomationId<T>(DependencyObject root, string automationId) where T : DependencyObject {
		if (root is T match && string.Equals(AutomationProperties.GetAutomationId(root), automationId, StringComparison.Ordinal)) {
			return match;
		}
		int children = VisualTreeHelper.GetChildrenCount(root);
		for (int i = 0; i < children; i++) {
			if (FindByAutomationId<T>(VisualTreeHelper.GetChild(root, i), automationId) is { } found) {
				return found;
			}
		}
		return null;
	}

	private sealed class BindingErrorTraceListener(List<string> sink) : TraceListener {
		public override void Write(string? message) {
			if (!string.IsNullOrEmpty(message)) {
				sink.Add(message);
			}
		}

		public override void WriteLine(string? message) {
			if (!string.IsNullOrEmpty(message)) {
				sink.Add(message);
			}
		}
	}

	private sealed class NoOpDownloadService : IDownloadService {
		public ObservableCollection<DownloadItem> DownloadItems { get; } = [];
		public LoadingStatus OverallStatus { get; } = new();
		public event EventHandler<int>? DownloadsQueued { add { } remove { } }
		public void StartDownloads(IEnumerable<IDownloadable> items, string destinationFolder) { }
		public void ClearCompleted() { }
		public void ClearFailed() { }
		public void RemoveItem(DownloadItem item) { }
		public void CancelActive() { }
		public void PauseActive() { }
		public void ResumePaused() { }
		public void RetryFailed() { }
		public void RecreateHttpClient() { }
		public void ApplyConcurrencyLimit() { }
		public void FlushPersistence() { }
	}

	private sealed class InMemorySettingsService : IAppSettingsService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
		public string FilePath => string.Empty;
		public AppSettingsModel Model { get; set; } = new();
		public AppSettingsModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
	}

	private sealed class InMemoryProfileService : IAppProfileService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
		public string FilePath => string.Empty;
		public AppProfileModel Model { get; set; } = new();
		public AppProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
		public void ScheduleSave() { }
		public void FlushSave() { }
	}

	private sealed class InMemoryVideoControlsService : IVideoControlsService {
		public VideoControlsParameters Parameters { get; } = new();
	}

	private sealed class InMemoryE621ProfileService : IE621ProfileService {
		public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
		public string FilePath => string.Empty;
		public E621ProfileModel Model { get; set; } = new();
		public E621ProfileModel GetDefaultModel() => new();
		public void LoadSettings() { }
		public Task LoadSettingsAsync() => Task.CompletedTask;
		public void SaveSettings() { }
		public Task SaveSettingsAsync() => Task.CompletedTask;
		public void ResetSettings() => Model = new();
		public (string? username, string? apiKey) GetUser(ModuleType moduleType) => (null, null);
		public void SetUser(ModuleType moduleType, string? username, string? apiKey) { }
	}
}
