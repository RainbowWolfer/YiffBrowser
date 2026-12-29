using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.E621.Converters;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Services;

public sealed record SessionSiteStat(ModuleType ModuleType, string Name, int Count, SolidColorBrush AccentBrush);

public sealed record SessionRankedTag(string Name, int Count, double Ratio, E621TagCategory Category);

public sealed record SessionStatsSnapshot(
	DateTime SessionStartedAt,
	TimeSpan Duration,
	int UniquePostsViewed,
	int TotalPostViews,
	int SearchesSubmitted,
	int PostsFavorited,
	int UpvotesCast,
	int DownvotesCast,
	int PostsDownloaded,
	int SafeViewed,
	int QuestionableViewed,
	int ExplicitViewed,
	IReadOnlyList<SessionSiteStat> SiteBreakdown,
	IReadOnlyList<SessionRankedTag> TopArtists,
	IReadOnlyList<SessionRankedTag> TopTags
);

public sealed class SessionStatsService : INotifyPropertyChanged {
	public static SessionStatsService Instance { get; } = new();

	private SessionStatsService() =>
		TranslationSource.Instance.PropertyChanged += OnTranslationChanged;

	private void OnTranslationChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(TranslationSource.Version)) {
			NotifyAll();
		}
	}

	private static readonly HashSet<string> IgnoredArtistMetaTags = new(StringComparer.OrdinalIgnoreCase) {
		"conditional_dnp",
		"avoid_posting",
		"sound_warning",
		"epilepsy_warning",
		"third-party_edit",
		"anonymous_artist",
		"unknown_artist",
	};

	public event PropertyChangedEventHandler? PropertyChanged;

	private readonly object gate = new();
	private readonly HashSet<(ModuleType Module, int PostId)> viewedPosts = [];
	private readonly Dictionary<ModuleType, int> viewedBySite = [];
	private readonly Dictionary<string, int> artistCounts = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, (int Count, E621TagCategory Category)> tagCounts = new(StringComparer.OrdinalIgnoreCase);

	private DateTime sessionStartedAt = DateTime.Now;
	private int totalPostViews;
	private int searchesSubmitted;
	private int postsFavorited;
	private int upvotesCast;
	private int downvotesCast;
	private int postsDownloaded;
	private int safeViewed;
	private int questionableViewed;
	private int explicitViewed;

	public DateTime SessionStartedAt {
		get { lock (gate) { return sessionStartedAt; } }
	}

	public int PostsViewed {
		get { lock (gate) { return viewedPosts.Count; } }
	}

	public int PostsFavorited {
		get { lock (gate) { return postsFavorited; } }
	}

	public int PostsVoted {
		get { lock (gate) { return upvotesCast + downvotesCast; } }
	}

	public int PostsDownloaded {
		get { lock (gate) { return postsDownloaded; } }
	}

	public string CompactSummary {
		get {
			int viewed, fav, dl;
			lock (gate) {
				viewed = viewedPosts.Count;
				fav = postsFavorited;
				dl = postsDownloaded;
			}

			LocalizationService loc = LocalizationService.Instance;
			List<string> parts = [loc.Format(LocKeys.E621_StatusBar_SessionViewedPart, viewed)];
			if (fav > 0) {
				parts.Add(loc.Format(LocKeys.E621_StatusBar_SessionFavPart, fav));
			}
			if (dl > 0) {
				parts.Add(loc.Format(LocKeys.E621_StatusBar_SessionDlPart, dl));
			}
			return string.Join(" · ", parts);
		}
	}

	public string DetailedToolTip {
		get {
			SessionStatsSnapshot snap = GetSnapshot();
			string duration = FormatShortDuration(snap.Duration);

			return LocalizationService.Instance.Format(
				LocKeys.E621_StatusBar_SessionToolTip,
				duration,
				snap.UniquePostsViewed,
				snap.PostsFavorited,
				snap.UpvotesCast + snap.DownvotesCast,
				snap.UpvotesCast,
				snap.DownvotesCast,
				snap.PostsDownloaded);
		}
	}

	public void RecordPostViewed(E621Post post, ModuleType moduleType) {
		if (post == null || post.ID <= 0) {
			return;
		}

		lock (gate) {
			totalPostViews++;
			bool isNew = viewedPosts.Add((moduleType, post.ID));
			if (isNew) {
				viewedBySite[moduleType] = viewedBySite.GetValueOrDefault(moduleType) + 1;

				switch (post.Rating) {
					case E621Rating.Safe:
						safeViewed++;
						break;
					case E621Rating.Questionable:
						questionableViewed++;
						break;
					case E621Rating.Explicit:
						explicitViewed++;
						break;
				}

				if (post.Tags != null) {
					RecordArtistsLocked(post.Tags.Artist);
					RecordArtistsLocked(post.Tags.Director);
					RecordTagsLocked(post.Tags.Character, E621TagCategory.Characters);
					RecordTagsLocked(post.Tags.Species, E621TagCategory.Species);
					RecordTagsLocked(post.Tags.Copyright, E621TagCategory.Copyrights);
					RecordTagsLocked(post.Tags.Franchise, E621TagCategory.Franchise);
					RecordTagsLocked(post.Tags.General, E621TagCategory.General);
				}
			}
		}

		NotifyAll();
		ViewedHistoryService.TryGet(moduleType)?.Record(post);
	}

	private void RecordArtistsLocked(List<string>? artists) {
		if (artists == null) {
			return;
		}
		foreach (string artist in artists) {
			if (string.IsNullOrWhiteSpace(artist) || IgnoredArtistMetaTags.Contains(artist)) {
				continue;
			}
			artistCounts[artist] = artistCounts.GetValueOrDefault(artist) + 1;
		}
	}

	private void RecordTagsLocked(List<string>? tags, E621TagCategory category) {
		if (tags == null) {
			return;
		}
		foreach (string tag in tags) {
			if (string.IsNullOrWhiteSpace(tag)) {
				continue;
			}
			if (tagCounts.TryGetValue(tag, out (int Count, E621TagCategory Category) existing)) {
				tagCounts[tag] = (existing.Count + 1, existing.Category);
			} else {
				tagCounts[tag] = (1, category);
			}
		}
	}

	public void RecordSearch() {
		lock (gate) {
			searchesSubmitted++;
		}
		NotifyAll();
	}

	public void RecordFavorited() {
		lock (gate) {
			postsFavorited++;
		}
		NotifyAll();
	}

	public void RecordVoted(int score) {
		lock (gate) {
			if (score > 0) {
				upvotesCast++;
			} else if (score < 0) {
				downvotesCast++;
			}
		}
		NotifyAll();
	}

	public void RecordDownloaded(int count) {
		if (count <= 0) {
			return;
		}
		lock (gate) {
			postsDownloaded += count;
		}
		NotifyAll();
	}

	public void Reset() {
		lock (gate) {
			viewedPosts.Clear();
			viewedBySite.Clear();
			artistCounts.Clear();
			tagCounts.Clear();
			sessionStartedAt = DateTime.Now;
			totalPostViews = 0;
			searchesSubmitted = 0;
			postsFavorited = 0;
			upvotesCast = 0;
			downvotesCast = 0;
			postsDownloaded = 0;
			safeViewed = 0;
			questionableViewed = 0;
			explicitViewed = 0;
		}
		NotifyAll();
	}

	public SessionStatsSnapshot GetSnapshot() {
		lock (gate) {
			List<SessionSiteStat> sites = viewedBySite
				.Where(kv => kv.Value > 0)
				.OrderByDescending(kv => kv.Value)
				.Select(kv => new SessionSiteStat(
					kv.Key,
					kv.Key.GetDisplayName(),
					kv.Value,
					ModuleTypeAccentBrushConverter.GetBrush(kv.Key)))
				.ToList();

			int maxArtist = artistCounts.Count > 0 ? artistCounts.Values.Max() : 1;
			List<SessionRankedTag> topArtists = artistCounts
				.OrderByDescending(kv => kv.Value)
				.ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
				.Take(8)
				.Select(kv => new SessionRankedTag(kv.Key, kv.Value, kv.Value / (double)maxArtist, E621TagCategory.Artists))
				.ToList();

			int maxTag = tagCounts.Count > 0 ? tagCounts.Values.Max(v => v.Count) : 1;
			List<SessionRankedTag> topTags = tagCounts
				.OrderByDescending(kv => kv.Value.Count)
				.ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
				.Take(12)
				.Select(kv => new SessionRankedTag(kv.Key, kv.Value.Count, kv.Value.Count / (double)maxTag, kv.Value.Category))
				.ToList();

			return new SessionStatsSnapshot(
				sessionStartedAt,
				DateTime.Now - sessionStartedAt,
				viewedPosts.Count,
				totalPostViews,
				searchesSubmitted,
				postsFavorited,
				upvotesCast,
				downvotesCast,
				postsDownloaded,
				safeViewed,
				questionableViewed,
				explicitViewed,
				sites,
				topArtists,
				topTags);
		}
	}

	private static string FormatShortDuration(TimeSpan elapsed) => elapsed.TotalHours >= 1
		? LocalizationService.Instance.Format(LocKeys.E621_StatusBar_DurationHoursMinutes, (int)elapsed.TotalHours, elapsed.Minutes)
		: LocalizationService.Instance.Format(LocKeys.E621_StatusBar_DurationMinutes, Math.Max(1, (int)elapsed.TotalMinutes));

	private void NotifyAll() {
		void Raise() {
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PostsViewed)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PostsFavorited)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PostsVoted)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PostsDownloaded)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CompactSummary)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DetailedToolTip)));
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Raise();
		} else {
			dispatcher.BeginInvoke(Raise);
		}
	}
}
