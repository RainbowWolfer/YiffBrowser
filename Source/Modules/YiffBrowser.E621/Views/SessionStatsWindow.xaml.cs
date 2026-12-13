using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.E621.Services;

namespace YiffBrowser.E621.Views;

public partial class SessionStatsWindow : WindowBase {
	private static SessionStatsWindow? activeInstance;

	private Action<string[]>? onSearchTag;
	private readonly DispatcherTimer clockTimer;

	public SessionStatsWindow() {
		InitializeComponent();

		clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
		clockTimer.Tick += (_, _) => RefreshDurationOnly();

		Loaded += OnLoaded;
		Closed += OnClosed;
	}

	public static void ShowOrActivate(Window? owner, Action<string[]>? onSearchTag) {
		if (activeInstance != null) {
			activeInstance.onSearchTag = onSearchTag;
			if (activeInstance.WindowState == WindowState.Minimized) {
				activeInstance.WindowState = WindowState.Normal;
			}
			activeInstance.RefreshAll();
			activeInstance.Activate();
			return;
		}

		SessionStatsWindow window = new() {
			Owner = owner,
			onSearchTag = onSearchTag,
		};
		activeInstance = window;
		window.Show();
	}

	private void OnLoaded(object sender, RoutedEventArgs e) {
		SessionStatsService.Instance.PropertyChanged += OnStatsChanged;
		RefreshAll();
		clockTimer.Start();
	}

	private void OnClosed(object? sender, EventArgs e) {
		clockTimer.Stop();
		SessionStatsService.Instance.PropertyChanged -= OnStatsChanged;
		if (ReferenceEquals(activeInstance, this)) {
			activeInstance = null;
		}
	}

	private void OnStatsChanged(object? sender, PropertyChangedEventArgs e) => RefreshAll();

	private void RefreshDurationOnly() {
		DateTime started = SessionStatsService.Instance.SessionStartedAt;
		TimeSpan elapsed = DateTime.Now - started;
		DurationText.Text = $"Active for {(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00} · Started at {started.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}";
	}

	private void RefreshAll() {
		SessionStatsSnapshot snap = SessionStatsService.Instance.GetSnapshot();

		RefreshDurationOnly();

		ViewedCountText.Text = snap.UniquePostsViewed.ToString("N0", CultureInfo.InvariantCulture);
		TotalViewsSubText.Text = $"{snap.TotalPostViews:N0} total opens";
		FavoritesCountText.Text = snap.PostsFavorited.ToString("N0", CultureInfo.InvariantCulture);
		VotesCountText.Text = (snap.UpvotesCast + snap.DownvotesCast).ToString("N0", CultureInfo.InvariantCulture);
		VotesSplitSubText.Text = $"↑{snap.UpvotesCast} / ↓{snap.DownvotesCast}";
		DownloadsCountText.Text = snap.PostsDownloaded.ToString("N0", CultureInfo.InvariantCulture);
		SearchesSubText.Text = $"{snap.SearchesSubmitted:N0} search{(snap.SearchesSubmitted == 1 ? "" : "es")}";

		int ratedTotal = snap.SafeViewed + snap.QuestionableViewed + snap.ExplicitViewed;
		if (ratedTotal <= 0) {
			RatingSummaryText.Text = "No posts viewed yet";
			SafeCol.Width = new GridLength(1, GridUnitType.Star);
			QuestionableCol.Width = new GridLength(0, GridUnitType.Star);
			ExplicitCol.Width = new GridLength(0, GridUnitType.Star);
			SafeBar.Visibility = Visibility.Collapsed;
			QuestionableBar.Visibility = Visibility.Collapsed;
			ExplicitBar.Visibility = Visibility.Collapsed;
			SafeLegendText.Text = "Safe: 0";
			QuestionableLegendText.Text = "Questionable: 0";
			ExplicitLegendText.Text = "Explicit: 0";
		} else {
			RatingSummaryText.Text = $"{ratedTotal:N0} rated posts";
			SafeCol.Width = new GridLength(snap.SafeViewed, GridUnitType.Star);
			QuestionableCol.Width = new GridLength(snap.QuestionableViewed, GridUnitType.Star);
			ExplicitCol.Width = new GridLength(snap.ExplicitViewed, GridUnitType.Star);
			SafeBar.Visibility = snap.SafeViewed > 0 ? Visibility.Visible : Visibility.Collapsed;
			QuestionableBar.Visibility = snap.QuestionableViewed > 0 ? Visibility.Visible : Visibility.Collapsed;
			ExplicitBar.Visibility = snap.ExplicitViewed > 0 ? Visibility.Visible : Visibility.Collapsed;

			SafeLegendText.Text = $"Safe: {snap.SafeViewed} ({snap.SafeViewed * 100.0 / ratedTotal:0}%)";
			QuestionableLegendText.Text = $"Questionable: {snap.QuestionableViewed} ({snap.QuestionableViewed * 100.0 / ratedTotal:0}%)";
			ExplicitLegendText.Text = $"Explicit: {snap.ExplicitViewed} ({snap.ExplicitViewed * 100.0 / ratedTotal:0}%)";
		}

		SitesItemsControl.ItemsSource = snap.SiteBreakdown;
		SitesEmptyText.Visibility = snap.SiteBreakdown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

		TopArtistsList.ItemsSource = snap.TopArtists;
		ArtistsEmptyText.Visibility = snap.TopArtists.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

		TopTagsList.ItemsSource = snap.TopTags;
		TagsEmptyText.Visibility = snap.TopTags.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
	}

	private void ResetButton_Click(object sender, RoutedEventArgs e) {
		SessionStatsService.Instance.Reset();
		RefreshAll();
	}

	private void TagRow_Click(object sender, RoutedEventArgs e) {
		if (sender is FrameworkElement { DataContext: SessionRankedTag tag }) {
			onSearchTag?.Invoke([tag.Name]);
			Owner?.Activate();
		}
	}
}
