using RW.Icons;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Services;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

public enum StatisticsTab {
	Session,
	Traffic,
}

public partial class SessionStatsWindow : WindowBase {
	private static SessionStatsWindow? activeInstance;

	private static readonly SolidColorBrush ActiveDotBrush = CreateFrozenBrush(0x22, 0xC5, 0x5E);
	private static readonly SolidColorBrush IdleDotBrush = CreateFrozenBrush(0x64, 0x74, 0x8B);
	private static readonly SolidColorBrush TrafficAccentBrush = CreateFrozenBrush(0x38, 0xBD, 0xF8);

	private Action<string[]>? onSearchTag;
	private readonly DispatcherTimer clockTimer;
	private StatisticsTab currentTab = StatisticsTab.Session;
	private TrafficTimeRange currentTrafficRange = TrafficTimeRange.Session;
	private IReadOnlyList<long> lastSpeedHistory = [];
	private bool liveUpdatesRegistered;

	public SessionStatsWindow() {
		InitializeComponent();

		clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
		clockTimer.Tick += (_, _) => OnClockTick();

		Loaded += OnLoaded;
		Closed += OnClosed;
	}

	public static void ShowOrActivate(Window? owner, Action<string[]>? onSearchTag, StatisticsTab initialTab = StatisticsTab.Session) {
		if (activeInstance != null) {
			activeInstance.onSearchTag = onSearchTag;
			if (activeInstance.WindowState == WindowState.Minimized) {
				activeInstance.WindowState = WindowState.Normal;
			}
			activeInstance.SelectTab(initialTab);
			activeInstance.RefreshAll();
			activeInstance.Activate();
			return;
		}

		SessionStatsWindow window = new() {
			Owner = owner,
			onSearchTag = onSearchTag,
			currentTab = initialTab,
		};
		activeInstance = window;
		window.SelectTab(initialTab);
		window.Show();
	}

	public void SelectTab(StatisticsTab tab) {
		currentTab = tab;
		if (SessionTabRadio != null && TrafficTabRadio != null) {
			SessionTabRadio.IsChecked = tab == StatisticsTab.Session;
			TrafficTabRadio.IsChecked = tab == StatisticsTab.Traffic;
		}
		ApplyTabVisualState();
	}

	private void OnLoaded(object sender, RoutedEventArgs e) {
		SessionStatsService.Instance.PropertyChanged += OnSessionStatsChanged;
		NetworkTrafficService.Instance.PropertyChanged += OnTrafficStatsChanged;
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		if (!liveUpdatesRegistered) {
			liveUpdatesRegistered = true;
			NetworkTrafficService.Instance.BeginLiveUpdates();
		}
		ApplyTabVisualState();
		RefreshAll();
		clockTimer.Start();
	}

	private void OnClosed(object? sender, EventArgs e) {
		clockTimer.Stop();
		SessionStatsService.Instance.PropertyChanged -= OnSessionStatsChanged;
		NetworkTrafficService.Instance.PropertyChanged -= OnTrafficStatsChanged;
		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.RemoveHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
		if (liveUpdatesRegistered) {
			liveUpdatesRegistered = false;
			NetworkTrafficService.Instance.EndLiveUpdates();
		}
		if (ReferenceEquals(activeInstance, this)) {
			activeInstance = null;
		}
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		ApplyTabVisualState();
		RefreshAll();
	}

	private void OnSessionStatsChanged(object? sender, PropertyChangedEventArgs e) {
		if (currentTab == StatisticsTab.Session) {
			RefreshSessionStats();
		}
	}

	private void OnTrafficStatsChanged(object? sender, PropertyChangedEventArgs e) {
		if (currentTab == StatisticsTab.Traffic && e.PropertyName == nameof(NetworkTrafficService.CompactSummary)) {
			RefreshTrafficStats();
		}
	}

	private void OnClockTick() {
		RefreshDurationOnly();
		if (currentTab == StatisticsTab.Traffic) {
			RefreshTrafficStats();
		}
	}

	private void MainTabRadio_Checked(object sender, RoutedEventArgs e) {
		if (!IsInitialized) {
			return;
		}

		currentTab = TrafficTabRadio.IsChecked == true ? StatisticsTab.Traffic : StatisticsTab.Session;
		ApplyTabVisualState();
		RefreshAll();
	}

	private void TrafficRangeRadio_Checked(object sender, RoutedEventArgs e) {
		if (!IsInitialized) {
			return;
		}

		if (RangeTodayRadio.IsChecked == true) {
			currentTrafficRange = TrafficTimeRange.Today;
		} else if (Range7DaysRadio.IsChecked == true) {
			currentTrafficRange = TrafficTimeRange.Last7Days;
		} else if (RangeAllTimeRadio.IsChecked == true) {
			currentTrafficRange = TrafficTimeRange.AllTime;
		} else {
			currentTrafficRange = TrafficTimeRange.Session;
		}

		RefreshTrafficStats();
	}

	private void ApplyTabVisualState() {
		if (!IsInitialized) {
			return;
		}

		bool isTraffic = currentTab == StatisticsTab.Traffic;
		SessionTabContent.Visibility = isTraffic ? Visibility.Collapsed : Visibility.Visible;
		TrafficTabContent.Visibility = isTraffic ? Visibility.Visible : Visibility.Collapsed;
		ResetSessionButton.Visibility = isTraffic ? Visibility.Collapsed : Visibility.Visible;
		ResetTrafficButton.Visibility = isTraffic ? Visibility.Visible : Visibility.Collapsed;

		HeaderTitleText.Text = LocalizationService.Instance.GetString(
			isTraffic ? LocKeys.E621_Stats_TrafficHeaderTitle : LocKeys.E621_Stats_SessionHeaderTitle);
		HeaderIcon.Icon = isTraffic ? IconNameEnum.Globe_Regular : IconNameEnum.DataBarVertical_Regular;
		if (isTraffic) {
			HeaderIcon.Foreground = TrafficAccentBrush;
		} else {
			HeaderIcon.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
		}
	}

	private void RefreshDurationOnly() {
		DateTime started = SessionStatsService.Instance.SessionStartedAt;
		TimeSpan elapsed = DateTime.Now - started;
		if (elapsed < TimeSpan.Zero) {
			elapsed = TimeSpan.Zero;
		}
		string duration = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
		string startedAt = started.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
		DurationText.Text = LocalizationService.Instance.Format(LocKeys.E621_Stats_ActiveDuration, duration, startedAt);
	}

	private void RefreshAll() {
		RefreshDurationOnly();
		RefreshSessionStats();
		RefreshTrafficStats();
	}

	private void RefreshSessionStats() {
		LocalizationService loc = LocalizationService.Instance;
		SessionStatsSnapshot snap = SessionStatsService.Instance.GetSnapshot();

		ViewedCountText.Text = snap.UniquePostsViewed.ToString("N0", CultureInfo.InvariantCulture);
		TotalViewsSubText.Text = loc.Format(LocKeys.E621_Stats_TotalOpens, snap.TotalPostViews.ToString("N0", CultureInfo.InvariantCulture));
		FavoritesCountText.Text = snap.PostsFavorited.ToString("N0", CultureInfo.InvariantCulture);
		VotesCountText.Text = (snap.UpvotesCast + snap.DownvotesCast).ToString("N0", CultureInfo.InvariantCulture);
		VotesSplitSubText.Text = $"↑{snap.UpvotesCast} / ↓{snap.DownvotesCast}";
		DownloadsCountText.Text = snap.PostsDownloaded.ToString("N0", CultureInfo.InvariantCulture);
		SearchesSubText.Text = loc.Format(LocKeys.E621_Stats_SearchesCount, snap.SearchesSubmitted);

		string safeLabel = E621Rating.Safe.GetEnumDisplay();
		string questionableLabel = E621Rating.Questionable.GetEnumDisplay();
		string explicitLabel = E621Rating.Explicit.GetEnumDisplay();

		int ratedTotal = snap.SafeViewed + snap.QuestionableViewed + snap.ExplicitViewed;
		if (ratedTotal <= 0) {
			RatingSummaryText.Text = loc.GetString(LocKeys.E621_Stats_NoPostsViewed);
			SafeCol.Width = new GridLength(1, GridUnitType.Star);
			QuestionableCol.Width = new GridLength(0, GridUnitType.Star);
			ExplicitCol.Width = new GridLength(0, GridUnitType.Star);
			SafeBar.Visibility = Visibility.Collapsed;
			QuestionableBar.Visibility = Visibility.Collapsed;
			ExplicitBar.Visibility = Visibility.Collapsed;
			SafeLegendText.Text = loc.Format(LocKeys.E621_Stats_RatingLegendZero, safeLabel);
			QuestionableLegendText.Text = loc.Format(LocKeys.E621_Stats_RatingLegendZero, questionableLabel);
			ExplicitLegendText.Text = loc.Format(LocKeys.E621_Stats_RatingLegendZero, explicitLabel);
		} else {
			RatingSummaryText.Text = loc.Format(LocKeys.E621_Stats_RatedPostsCount, ratedTotal.ToString("N0", CultureInfo.InvariantCulture));
			SafeCol.Width = new GridLength(snap.SafeViewed, GridUnitType.Star);
			QuestionableCol.Width = new GridLength(snap.QuestionableViewed, GridUnitType.Star);
			ExplicitCol.Width = new GridLength(snap.ExplicitViewed, GridUnitType.Star);
			SafeBar.Visibility = snap.SafeViewed > 0 ? Visibility.Visible : Visibility.Collapsed;
			QuestionableBar.Visibility = snap.QuestionableViewed > 0 ? Visibility.Visible : Visibility.Collapsed;
			ExplicitBar.Visibility = snap.ExplicitViewed > 0 ? Visibility.Visible : Visibility.Collapsed;

			SafeLegendText.Text = loc.Format(LocKeys.E621_Stats_RatingLegendPercent, safeLabel, snap.SafeViewed, (snap.SafeViewed * 100.0 / ratedTotal).ToString("0", CultureInfo.InvariantCulture));
			QuestionableLegendText.Text = loc.Format(LocKeys.E621_Stats_RatingLegendPercent, questionableLabel, snap.QuestionableViewed, (snap.QuestionableViewed * 100.0 / ratedTotal).ToString("0", CultureInfo.InvariantCulture));
			ExplicitLegendText.Text = loc.Format(LocKeys.E621_Stats_RatingLegendPercent, explicitLabel, snap.ExplicitViewed, (snap.ExplicitViewed * 100.0 / ratedTotal).ToString("0", CultureInfo.InvariantCulture));
		}

		SitesItemsControl.ItemsSource = snap.SiteBreakdown;
		SitesEmptyText.Visibility = snap.SiteBreakdown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

		TopArtistsList.ItemsSource = snap.TopArtists;
		ArtistsEmptyText.Visibility = snap.TopArtists.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

		TopTagsList.ItemsSource = snap.TopTags;
		TagsEmptyText.Visibility = snap.TopTags.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
	}

	private void RefreshTrafficStats() {
		LocalizationService loc = LocalizationService.Instance;
		TrafficSnapshot snap = NetworkTrafficService.Instance.GetSnapshot(currentTrafficRange);

		// Live transfer indicator
		bool active = snap.ActiveTransferCount > 0 || snap.CurrentBytesPerSecond > 0;
		TransferStatusDot.Fill = active ? ActiveDotBrush : IdleDotBrush;
		TransferStatusText.Text = snap.ActiveTransferCount > 0
			? loc.Format(LocKeys.E621_Stats_StatusActiveCount, snap.ActiveTransferCount)
			: snap.CurrentBytesPerSecond > 0
				? loc.GetString(LocKeys.E621_Stats_StatusTransferring)
				: loc.GetString(LocKeys.E621_Stats_StatusIdle);

		// 4 KPI Cards
		TrafficSpeedText.Text = NetworkTrafficService.FormatSpeed(snap.CurrentBytesPerSecond);
		TrafficPeakSubText.Text = loc.Format(LocKeys.E621_Stats_PeakSpeed, NetworkTrafficService.FormatSpeed(snap.PeakBytesPerSecond));

		TrafficDownloadedText.Text = NetworkTrafficService.FormatBytes(snap.DownloadedBytes);
		TrafficUploadedSubText.Text = loc.Format(LocKeys.E621_Stats_UploadedSub, NetworkTrafficService.FormatBytes(snap.UploadedBytes));

		TrafficRequestsText.Text = snap.RequestCount.ToString("N0", CultureInfo.InvariantCulture);
		TrafficAvgSpeedSubText.Text = currentTrafficRange == TrafficTimeRange.Session
			? loc.Format(LocKeys.E621_Stats_AvgSpeed, NetworkTrafficService.FormatSpeed(snap.AverageBytesPerSecond))
			: loc.Format(LocKeys.E621_Stats_CacheHitRate, (snap.CacheHitRatio * 100.0).ToString("0.#", CultureInfo.InvariantCulture));

		TrafficCacheSavedText.Text = NetworkTrafficService.FormatBytes(snap.CacheSavedBytes);
		TrafficCacheHitsSubText.Text = loc.Format(LocKeys.E621_Stats_DiskHitsCount, snap.CacheHitCount);

		// 60s Live Speed Chart
		lastSpeedHistory = snap.SpeedHistoryBytesPerSecond;
		RenderSpeedChart(lastSpeedHistory);

		// Category Stacked Bar + Rows
		CategorySummaryText.Text = loc.Format(LocKeys.E621_Stats_CategoryTotal, NetworkTrafficService.FormatBytes(snap.DownloadedBytes));
		UpdateCategoryStackedBar(snap);
		CategoryBreakdownList.ItemsSource = snap.CategoryBreakdown
			.Select(c => new TrafficCategoryRow(c))
			.ToList();

		// Site Breakdown Pills
		List<TrafficSiteRow> siteRows = snap.SiteBreakdown
			.Select(s => new TrafficSiteRow(s))
			.ToList();
		TrafficSitesItemsControl.ItemsSource = siteRows;
		TrafficSitesEmptyText.Visibility = siteRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
	}

	private void UpdateCategoryStackedBar(TrafficSnapshot snap) {
		long total = snap.DownloadedBytes;
		if (total <= 0) {
			CatPreviewsCol.Width = new GridLength(1, GridUnitType.Star);
			CatImagesCol.Width = new GridLength(0, GridUnitType.Star);
			CatVideosCol.Width = new GridLength(0, GridUnitType.Star);
			CatDownloadsCol.Width = new GridLength(0, GridUnitType.Star);
			CatApiCol.Width = new GridLength(0, GridUnitType.Star);
			CatPreviewsBar.Visibility = Visibility.Collapsed;
			CatImagesBar.Visibility = Visibility.Collapsed;
			CatVideosBar.Visibility = Visibility.Collapsed;
			CatDownloadsBar.Visibility = Visibility.Collapsed;
			CatApiBar.Visibility = Visibility.Collapsed;
			return;
		}

		long GetBytes(TrafficCategory cat) => snap.CategoryBreakdown.FirstOrDefault(x => x.Category == cat)?.Bytes ?? 0;
		long previews = GetBytes(TrafficCategory.Previews);
		long images = GetBytes(TrafficCategory.Images);
		long videos = GetBytes(TrafficCategory.Videos);
		long downloads = GetBytes(TrafficCategory.Downloads);
		long api = GetBytes(TrafficCategory.Api);

		CatPreviewsCol.Width = new GridLength(previews, GridUnitType.Star);
		CatImagesCol.Width = new GridLength(images, GridUnitType.Star);
		CatVideosCol.Width = new GridLength(videos, GridUnitType.Star);
		CatDownloadsCol.Width = new GridLength(downloads, GridUnitType.Star);
		CatApiCol.Width = new GridLength(api, GridUnitType.Star);

		CatPreviewsBar.Visibility = previews > 0 ? Visibility.Visible : Visibility.Collapsed;
		CatImagesBar.Visibility = images > 0 ? Visibility.Visible : Visibility.Collapsed;
		CatVideosBar.Visibility = videos > 0 ? Visibility.Visible : Visibility.Collapsed;
		CatDownloadsBar.Visibility = downloads > 0 ? Visibility.Visible : Visibility.Collapsed;
		CatApiBar.Visibility = api > 0 ? Visibility.Visible : Visibility.Collapsed;
	}

	private void SpeedChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RenderSpeedChart(lastSpeedHistory);

	private void RenderSpeedChart(IReadOnlyList<long> samples) {
		double width = SpeedChartCanvas.ActualWidth;
		double height = SpeedChartCanvas.ActualHeight;
		if (width <= 4 || height <= 4 || samples.Count < 2) {
			return;
		}

		// Update horizontal reference lines
		SetHorizontalLine(GridLine25, width, height * 0.25);
		SetHorizontalLine(GridLine50, width, height * 0.50);
		SetHorizontalLine(GridLine75, width, height * 0.75);

		long maxObserved = 0;
		for (int i = 0; i < samples.Count; i++) {
			if (samples[i] > maxObserved) {
				maxObserved = samples[i];
			}
		}

		long scaleMax = ComputeNiceSpeedScale(maxObserved);
		SpeedChartScaleText.Text = LocalizationService.Instance.Format(LocKeys.E621_Stats_SpeedChartScale, NetworkTrafficService.FormatSpeed(scaleMax));

		const double topPad = 8.0;
		const double bottomPad = 4.0;
		double plotHeight = Math.Max(1.0, height - topPad - bottomPad);
		double baselineY = height - bottomPad;
		double stepX = width / (samples.Count - 1);

		PointCollection linePoints = new(samples.Count);
		PointCollection areaPoints = new(samples.Count + 2) {
			new Point(0, baselineY),
		};

		double lastX = 0;
		double lastY = baselineY;
		for (int i = 0; i < samples.Count; i++) {
			double x = i * stepX;
			double ratio = Math.Clamp(samples[i] / (double)scaleMax, 0.0, 1.0);
			double y = baselineY - (ratio * plotHeight);
			Point pt = new(x, y);
			linePoints.Add(pt);
			areaPoints.Add(pt);
			lastX = x;
			lastY = y;
		}
		areaPoints.Add(new Point(width, baselineY));

		SpeedLinePolyline.Points = linePoints;
		SpeedAreaPolygon.Points = areaPoints;

		if (samples[^1] > 0) {
			SpeedLiveDot.Visibility = Visibility.Visible;
			Canvas.SetLeft(SpeedLiveDot, Math.Clamp(lastX - SpeedLiveDot.Width / 2.0, 0, width - SpeedLiveDot.Width));
			Canvas.SetTop(SpeedLiveDot, Math.Clamp(lastY - SpeedLiveDot.Height / 2.0, 0, height - SpeedLiveDot.Height));
		} else {
			SpeedLiveDot.Visibility = Visibility.Collapsed;
		}
	}

	private static void SetHorizontalLine(System.Windows.Shapes.Line line, double width, double y) {
		line.X1 = 0;
		line.X2 = width;
		line.Y1 = y;
		line.Y2 = y;
	}

	private static long ComputeNiceSpeedScale(long maxObservedBytesPerSec) {
		long[] steps = [
			64L * 1024,
			256L * 1024,
			512L * 1024,
			1L * 1024 * 1024,
			2L * 1024 * 1024,
			5L * 1024 * 1024,
			10L * 1024 * 1024,
			25L * 1024 * 1024,
			50L * 1024 * 1024,
			100L * 1024 * 1024,
			250L * 1024 * 1024,
		];

		long target = (long)(maxObservedBytesPerSec * 1.15);
		foreach (long step in steps) {
			if (target <= step) {
				return step;
			}
		}
		return Math.Max(steps[^1], target);
	}

	private void ConfirmResetSession_Click(object sender, RoutedEventArgs e) {
		SessionStatsService.Instance.Reset();
		RefreshSessionStats();
	}

	private void ResetTrafficPopup_Opened(object? sender, EventArgs e) {
		ClearTrafficHistoryInitialButton.Visibility = Visibility.Visible;
		TrafficClearConfirmPanel.Visibility = Visibility.Collapsed;
	}

	private void ResetTrafficSession_Click(object sender, RoutedEventArgs e) {
		NetworkTrafficService.Instance.ResetSession();
		RefreshTrafficStats();
	}

	private void ClearTrafficHistoryInitial_Click(object sender, RoutedEventArgs e) {
		ClearTrafficHistoryInitialButton.Visibility = Visibility.Collapsed;
		TrafficClearConfirmPanel.Visibility = Visibility.Visible;
	}

	private void ConfirmClearTrafficHistory_Click(object sender, RoutedEventArgs e) {
		NetworkTrafficService.Instance.ClearHistory();
		RefreshTrafficStats();
	}

	private void TagRow_Click(object sender, RoutedEventArgs e) {
		if (sender is FrameworkElement { DataContext: SessionRankedTag tag }) {
			onSearchTag?.Invoke([tag.Name]);
			Owner?.Activate();
		}
	}

	private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b) {
		SolidColorBrush brush = new(Color.FromRgb(r, g, b));
		brush.Freeze();
		return brush;
	}

	private static SolidColorBrush ParseFrozenBrush(string hex) {
		try {
			Color color = (Color)ColorConverter.ConvertFromString(hex);
			SolidColorBrush brush = new(color);
			brush.Freeze();
			return brush;
		} catch {
			return IdleDotBrush;
		}
	}

	private sealed class TrafficCategoryRow(TrafficCategoryStat stat) {
		public string Name { get; } = stat.Name;
		public SolidColorBrush AccentBrush { get; } = ParseFrozenBrush(stat.ColorHex);
		public string SizeText { get; } = NetworkTrafficService.FormatBytes(stat.Bytes);
		public string PercentText { get; } = stat.Bytes > 0
			? string.Create(CultureInfo.InvariantCulture, $"{stat.Ratio * 100.0:0.#}%")
			: "0%";
		public GridLength FilledLength { get; } = new(Math.Max(0.0, stat.Ratio), GridUnitType.Star);
		public GridLength RemainingLength { get; } = new(Math.Max(0.0001, 1.0 - stat.Ratio), GridUnitType.Star);
	}

	private sealed class TrafficSiteRow(TrafficSiteStat stat) {
		public string Name { get; } = string.Equals(stat.Name, NetworkTrafficService.SiteOther, StringComparison.OrdinalIgnoreCase)
			? LocalizationService.Instance.GetString(LocKeys.Common_Other)
			: stat.Name;
		public SolidColorBrush AccentBrush { get; } = ParseFrozenBrush(stat.ColorHex);
		public string SizeText { get; } = NetworkTrafficService.FormatBytes(stat.Bytes);
		public string PercentText { get; } = string.Create(CultureInfo.InvariantCulture, $"({stat.Ratio * 100.0:0.#}%)");
	}
}
