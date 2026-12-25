using Newtonsoft.Json;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.Strings;

namespace YiffBrowser.BaseFramework.Services;

public enum TrafficCategory {
	Previews,
	Images,
	Videos,
	Downloads,
	Api,
}

public enum TrafficTimeRange {
	Session,
	Today,
	Last7Days,
	AllTime,
}

[JsonObject(MemberSerialization.OptIn)]
public sealed class TrafficBucket {
	[JsonProperty]
	public long DownloadedBytes { get; set; }

	[JsonProperty]
	public long UploadedBytes { get; set; }

	[JsonProperty]
	public long RequestCount { get; set; }

	[JsonProperty]
	public long CacheSavedBytes { get; set; }

	[JsonProperty]
	public long CacheHitCount { get; set; }

	[JsonProperty]
	public Dictionary<TrafficCategory, long> BytesByCategory { get; set; } = [];

	[JsonProperty]
	public Dictionary<string, long> BytesBySite { get; set; } = new(StringComparer.OrdinalIgnoreCase);

	public void AddDownload(TrafficCategory category, string site, long bytes) {
		if (bytes <= 0) {
			return;
		}
		DownloadedBytes += bytes;
		BytesByCategory[category] = BytesByCategory.GetValueOrDefault(category) + bytes;
		string normalizedSite = string.IsNullOrWhiteSpace(site) ? NetworkTrafficService.SiteOther : site;
		BytesBySite[normalizedSite] = BytesBySite.GetValueOrDefault(normalizedSite) + bytes;
	}

	public void AddUpload(long bytes) {
		if (bytes > 0) {
			UploadedBytes += bytes;
		}
	}

	public void AddRequest() => RequestCount++;

	public void AddCacheHit(long savedBytes) {
		CacheHitCount++;
		if (savedBytes > 0) {
			CacheSavedBytes += savedBytes;
		}
	}

	public void MergeFrom(TrafficBucket other) {
		DownloadedBytes += other.DownloadedBytes;
		UploadedBytes += other.UploadedBytes;
		RequestCount += other.RequestCount;
		CacheSavedBytes += other.CacheSavedBytes;
		CacheHitCount += other.CacheHitCount;

		if (other.BytesByCategory != null) {
			foreach ((TrafficCategory cat, long bytes) in other.BytesByCategory) {
				if (bytes > 0) {
					BytesByCategory[cat] = BytesByCategory.GetValueOrDefault(cat) + bytes;
				}
			}
		}

		if (other.BytesBySite != null) {
			foreach ((string site, long bytes) in other.BytesBySite) {
				if (bytes > 0 && !string.IsNullOrWhiteSpace(site)) {
					BytesBySite[site] = BytesBySite.GetValueOrDefault(site) + bytes;
				}
			}
		}
	}

	public TrafficBucket Clone() {
		TrafficBucket copy = new();
		copy.MergeFrom(this);
		return copy;
	}

	public void Clear() {
		DownloadedBytes = 0;
		UploadedBytes = 0;
		RequestCount = 0;
		CacheSavedBytes = 0;
		CacheHitCount = 0;
		BytesByCategory.Clear();
		BytesBySite.Clear();
	}
}

[JsonObject(MemberSerialization.OptIn)]
public sealed class TrafficPersistenceModel {
	[JsonProperty]
	public int SchemaVersion { get; set; } = 1;

	[JsonProperty]
	public Dictionary<string, TrafficBucket> DailyBuckets { get; set; } = new(StringComparer.Ordinal);

	[JsonProperty]
	public TrafficBucket ArchiveBucket { get; set; } = new();
}

public sealed record TrafficCategoryStat(
	TrafficCategory Category,
	string Name,
	long Bytes,
	double Ratio,
	string ColorHex
);

public sealed record TrafficSiteStat(
	string Name,
	long Bytes,
	double Ratio,
	string ColorHex
);

public sealed record TrafficSnapshot(
	TrafficTimeRange Range,
	DateTime SessionStartedAt,
	TimeSpan SessionDuration,
	long DownloadedBytes,
	long UploadedBytes,
	long RequestCount,
	long CacheSavedBytes,
	long CacheHitCount,
	double CacheHitRatio,
	long CurrentBytesPerSecond,
	long PeakBytesPerSecond,
	long AverageBytesPerSecond,
	int ActiveTransferCount,
	IReadOnlyList<long> SpeedHistoryBytesPerSecond,
	IReadOnlyList<TrafficCategoryStat> CategoryBreakdown,
	IReadOnlyList<TrafficSiteStat> SiteBreakdown
);

public sealed class NetworkTrafficService : INotifyPropertyChanged, IDisposable {
	public const string SiteE621 = "E621";
	public const string SiteE926 = "E926";
	public const string SiteE6AI = "E6AI";
	public const string SiteBlepArt = "Blep.art";
	public const string SiteFloofgens = "Floofgens";
	public const string SiteOther = "Other";

	public const int SpeedHistorySeconds = 60;
	private const int MaxRetainedDailyBuckets = 365;
	private const int IdleDecayGraceSeconds = 3;

	public static NetworkTrafficService Instance { get; } = new();

	public event PropertyChangedEventHandler? PropertyChanged;

	private readonly object gate = new();
	private readonly Func<DateTimeOffset> clock;
	private readonly long[] speedRing = new long[SpeedHistorySeconds];
	private readonly TrafficBucket sessionBucket = new();
	private readonly Timer? tickTimer;
	private readonly DebouncedAction? debouncedSave;

	private TrafficPersistenceModel persistence = new();
	private string? storageFilePath;
	private DateTime sessionStartedAt;
	private long lastRingEpochSecond;
	private long lastActivityEpochSecond;
	private long peakBytesPerSecond;
	private int activeTransferCount;
	private int liveViewSubscribers;
	private bool tickRunning;
	private bool disposed;

	public NetworkTrafficService() : this(storagePath: null, clock: null, enableBackgroundTimers: true) { }

	public NetworkTrafficService(string? storagePath, Func<DateTimeOffset>? clock = null, bool enableBackgroundTimers = false) {
		this.clock = clock ?? (() => DateTimeOffset.Now);
		DateTimeOffset now = this.clock();
		sessionStartedAt = now.LocalDateTime;
		lastRingEpochSecond = now.ToUnixTimeSeconds();
		lastActivityEpochSecond = lastRingEpochSecond - IdleDecayGraceSeconds - 1;

		if (enableBackgroundTimers) {
			tickTimer = new Timer(OnTick, null, Timeout.Infinite, Timeout.Infinite);
			debouncedSave = new DebouncedAction(TimeSpan.FromSeconds(3), SaveNowSafe);
			TranslationSource.Instance.PropertyChanged += OnTranslationChanged;
		}

		if (!string.IsNullOrWhiteSpace(storagePath)) {
			Initialize(storagePath);
		}
	}

	public void Initialize(string filePath) {
		if (string.IsNullOrWhiteSpace(filePath)) {
			return;
		}

		lock (gate) {
			storageFilePath = filePath;
			LoadFromDiskLocked(filePath);
		}

		NotifyStatusBar();
	}

	public void BeginLiveUpdates() {
		lock (gate) {
			liveViewSubscribers++;
			EnsureTickRunningLocked(immediateMs: 100);
		}
	}

	public void EndLiveUpdates() {
		lock (gate) {
			liveViewSubscribers = Math.Max(0, liveViewSubscribers - 1);
		}
	}

	public IDisposable TrackActiveTransfer() {
		lock (gate) {
			activeTransferCount++;
		}
		return new ActiveTransferLease(this);
	}

	private void ReleaseActiveTransfer() {
		lock (gate) {
			activeTransferCount = Math.Max(0, activeTransferCount - 1);
		}
	}

	public void RecordRequest(TrafficCategory category, Uri? uri) {
		DateTimeOffset now = clock();
		string todayKey = FormatDateKey(now);

		lock (gate) {
			sessionBucket.AddRequest();
			GetOrCreateDailyBucketLocked(todayKey).AddRequest();
		}

		ScheduleSave();
	}

	public void RecordRequest(TrafficCategory category, string? url) =>
		RecordRequest(category, TryParseUri(url));

	public void RecordDownloadBytes(TrafficCategory category, Uri? uri, long bytes) =>
		RecordDownloadBytes(category, ResolveSite(uri), bytes);

	public void RecordDownloadBytes(TrafficCategory category, string? siteOrUrl, long bytes) {
		if (bytes <= 0) {
			return;
		}

		string site = ResolveSiteFromHint(siteOrUrl);
		DateTimeOffset now = clock();
		long nowSec = now.ToUnixTimeSeconds();
		string todayKey = FormatDateKey(now);

		bool shouldStartTick;
		lock (gate) {
			AdvanceRingLocked(nowSec);
			speedRing[RingIndex(nowSec)] += bytes;
			lastActivityEpochSecond = nowSec;

			sessionBucket.AddDownload(category, site, bytes);
			GetOrCreateDailyBucketLocked(todayKey).AddDownload(category, site, bytes);

			long currentSpeed = ComputeSlidingSpeedLocked(now);
			if (currentSpeed > peakBytesPerSecond) {
				peakBytesPerSecond = currentSpeed;
			}

			shouldStartTick = !tickRunning;
			if (shouldStartTick) {
				EnsureTickRunningLocked(immediateMs: 250);
			}
		}

		ScheduleSave();
		if (tickTimer == null) {
			NotifyStatusBar();
		}
	}

	public void RecordUploadBytes(Uri? uri, long bytes) {
		if (bytes <= 0) {
			return;
		}

		DateTimeOffset now = clock();
		string todayKey = FormatDateKey(now);

		lock (gate) {
			sessionBucket.AddUpload(bytes);
			GetOrCreateDailyBucketLocked(todayKey).AddUpload(bytes);
		}

		ScheduleSave();
	}

	public void RecordCacheHit(long savedBytes) {
		DateTimeOffset now = clock();
		string todayKey = FormatDateKey(now);

		lock (gate) {
			sessionBucket.AddCacheHit(savedBytes);
			GetOrCreateDailyBucketLocked(todayKey).AddCacheHit(savedBytes);
		}

		ScheduleSave();
	}

	public void ResetSession() {
		DateTimeOffset now = clock();
		long nowSec = now.ToUnixTimeSeconds();

		lock (gate) {
			sessionBucket.Clear();
			Array.Clear(speedRing);
			sessionStartedAt = now.LocalDateTime;
			lastRingEpochSecond = nowSec;
			lastActivityEpochSecond = nowSec - IdleDecayGraceSeconds - 1;
			peakBytesPerSecond = 0;
		}

		NotifyStatusBar();
	}

	public void ClearHistory() {
		lock (gate) {
			persistence = new TrafficPersistenceModel();
		}

		SaveNowSafe();
		NotifyStatusBar();
	}

	public void FlushSave() {
		if (debouncedSave != null) {
			try {
				debouncedSave.Flush();
			} catch {
				// Best-effort persistence on shutdown.
			}
		} else {
			SaveNowSafe();
		}
	}

	public long SessionDownloadedBytes {
		get { lock (gate) { return sessionBucket.DownloadedBytes; } }
	}

	public long CurrentBytesPerSecond {
		get {
			DateTimeOffset now = clock();
			lock (gate) {
				AdvanceRingLocked(now.ToUnixTimeSeconds());
				return ComputeSlidingSpeedLocked(now);
			}
		}
	}

	public bool IsActiveTransfer => CurrentBytesPerSecond > 0;

	public string CompactSummary {
		get {
			DateTimeOffset now = clock();
			long totalBytes;
			long speed;
			lock (gate) {
				AdvanceRingLocked(now.ToUnixTimeSeconds());
				totalBytes = sessionBucket.DownloadedBytes;
				speed = ComputeSlidingSpeedLocked(now);
			}

			string totalText = FormatBytes(totalBytes);
			return speed > 0
				? $"{totalText} · ↓ {FormatSpeed(speed)}"
				: totalText;
		}
	}

	public string DetailedToolTip {
		get {
			TrafficSnapshot session = GetSnapshot(TrafficTimeRange.Session);
			TrafficSnapshot today = GetSnapshot(TrafficTimeRange.Today);

			long previews = GetCategoryBytes(session, TrafficCategory.Previews);
			long images = GetCategoryBytes(session, TrafficCategory.Images);
			long videos = GetCategoryBytes(session, TrafficCategory.Videos);
			long downloads = GetCategoryBytes(session, TrafficCategory.Downloads);
			long api = GetCategoryBytes(session, TrafficCategory.Api);

			LocalizationService loc = LocalizationService.Instance;
			return string.Join(
				"\n",
				loc.Format(LocKeys.Traffic_ToolTip_Header, FormatBytes(session.DownloadedBytes), FormatBytes(today.DownloadedBytes)),
				loc.Format(LocKeys.Traffic_ToolTip_Speed, FormatSpeed(session.CurrentBytesPerSecond), FormatSpeed(session.PeakBytesPerSecond)),
				loc.Format(LocKeys.Traffic_ToolTip_MediaLine, FormatBytes(previews), FormatBytes(images), FormatBytes(videos)),
				loc.Format(LocKeys.Traffic_ToolTip_OtherLine, FormatBytes(downloads), FormatBytes(api)),
				loc.Format(LocKeys.Traffic_ToolTip_CacheSaved, FormatBytes(session.CacheSavedBytes), session.CacheHitCount.ToString("N0", loc.CurrentUiCulture)),
				loc.GetString(LocKeys.Traffic_ToolTip_ClickHint));
		}
	}

	private void OnTranslationChanged(object? sender, PropertyChangedEventArgs e) {
		if (e.PropertyName == nameof(TranslationSource.Version)) {
			NotifyStatusBar();
		}
	}

	public TrafficSnapshot GetSnapshot(TrafficTimeRange range) {
		DateTimeOffset now = clock();
		long nowSec = now.ToUnixTimeSeconds();
		DateOnly today = DateOnly.FromDateTime(now.LocalDateTime);

		lock (gate) {
			AdvanceRingLocked(nowSec);

			TrafficBucket aggregated = range switch {
				TrafficTimeRange.Session => sessionBucket.Clone(),
				TrafficTimeRange.Today => GetBucketForDateLocked(today),
				TrafficTimeRange.Last7Days => AggregateLastNDaysLocked(today, 7),
				TrafficTimeRange.AllTime => AggregateAllTimeLocked(),
				_ => sessionBucket.Clone(),
			};

			long currentSpeed = ComputeSlidingSpeedLocked(now);
			if (currentSpeed > peakBytesPerSecond) {
				peakBytesPerSecond = currentSpeed;
			}

			TimeSpan sessionDuration = now.LocalDateTime - sessionStartedAt;
			if (sessionDuration < TimeSpan.Zero) {
				sessionDuration = TimeSpan.Zero;
			}

			long avgSpeed = sessionDuration.TotalSeconds >= 1.0
				? (long)(sessionBucket.DownloadedBytes / sessionDuration.TotalSeconds)
				: sessionBucket.DownloadedBytes;

			long[] history = new long[SpeedHistorySeconds];
			long startSec = nowSec - SpeedHistorySeconds + 1;
			for (int i = 0; i < SpeedHistorySeconds; i++) {
				history[i] = speedRing[RingIndex(startSec + i)];
			}
			// Keep rightmost live point aligned with the smooth sliding-window readout.
			history[SpeedHistorySeconds - 1] = Math.Max(history[SpeedHistorySeconds - 1], currentSpeed);

			List<TrafficCategoryStat> categories = BuildCategoryBreakdown(aggregated);
			List<TrafficSiteStat> sites = BuildSiteBreakdown(aggregated);

			long totalOps = aggregated.RequestCount + aggregated.CacheHitCount;
			double hitRatio = totalOps > 0 ? aggregated.CacheHitCount / (double)totalOps : 0.0;

			return new TrafficSnapshot(
				range,
				sessionStartedAt,
				sessionDuration,
				aggregated.DownloadedBytes,
				aggregated.UploadedBytes,
				aggregated.RequestCount,
				aggregated.CacheSavedBytes,
				aggregated.CacheHitCount,
				hitRatio,
				currentSpeed,
				peakBytesPerSecond,
				avgSpeed,
				activeTransferCount,
				history,
				categories,
				sites);
		}
	}

	private TrafficBucket GetOrCreateDailyBucketLocked(string dateKey) {
		if (!persistence.DailyBuckets.TryGetValue(dateKey, out TrafficBucket? bucket)) {
			bucket = new TrafficBucket();
			persistence.DailyBuckets[dateKey] = bucket;
			PruneOldDailyBucketsLocked();
		}
		return bucket;
	}

	private TrafficBucket GetBucketForDateLocked(DateOnly date) {
		string key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
		return persistence.DailyBuckets.TryGetValue(key, out TrafficBucket? bucket)
			? bucket.Clone()
			: new TrafficBucket();
	}

	private TrafficBucket AggregateLastNDaysLocked(DateOnly today, int days) {
		TrafficBucket sum = new();
		for (int i = 0; i < days; i++) {
			string key = today.AddDays(-i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
			if (persistence.DailyBuckets.TryGetValue(key, out TrafficBucket? bucket)) {
				sum.MergeFrom(bucket);
			}
		}
		return sum;
	}

	private TrafficBucket AggregateAllTimeLocked() {
		TrafficBucket sum = persistence.ArchiveBucket.Clone();
		foreach (TrafficBucket bucket in persistence.DailyBuckets.Values) {
			sum.MergeFrom(bucket);
		}
		return sum;
	}

	private void PruneOldDailyBucketsLocked() {
		if (persistence.DailyBuckets.Count <= MaxRetainedDailyBuckets) {
			return;
		}

		List<string> orderedKeys = persistence.DailyBuckets.Keys
			.OrderBy(k => k, StringComparer.Ordinal)
			.ToList();

		int removeCount = orderedKeys.Count - MaxRetainedDailyBuckets;
		for (int i = 0; i < removeCount; i++) {
			string oldKey = orderedKeys[i];
			if (persistence.DailyBuckets.Remove(oldKey, out TrafficBucket? oldBucket)) {
				persistence.ArchiveBucket.MergeFrom(oldBucket);
			}
		}
	}

	private void AdvanceRingLocked(long nowSec) {
		if (nowSec <= lastRingEpochSecond) {
			return;
		}

		long diff = nowSec - lastRingEpochSecond;
		if (diff >= SpeedHistorySeconds) {
			Array.Clear(speedRing);
		} else {
			for (long s = lastRingEpochSecond + 1; s <= nowSec; s++) {
				speedRing[RingIndex(s)] = 0;
			}
		}
		lastRingEpochSecond = nowSec;
	}

	private long ComputeSlidingSpeedLocked(DateTimeOffset now) {
		long nowSec = now.ToUnixTimeSeconds();
		long currentSlot = speedRing[RingIndex(nowSec)];
		long prevSlot = speedRing[RingIndex(nowSec - 1)];
		double frac = Math.Clamp(now.Millisecond / 1000.0, 0.0, 1.0);
		return (long)Math.Round(currentSlot + (1.0 - frac) * prevSlot);
	}

	private static int RingIndex(long epochSecond) {
		int mod = (int)(epochSecond % SpeedHistorySeconds);
		return mod < 0 ? mod + SpeedHistorySeconds : mod;
	}

	private void EnsureTickRunningLocked(int immediateMs) {
		if (disposed || tickTimer == null) {
			return;
		}
		if (!tickRunning) {
			tickRunning = true;
			tickTimer.Change(immediateMs, 1000);
		}
	}

	private void OnTick(object? state) {
		DateTimeOffset now = clock();
		long nowSec = now.ToUnixTimeSeconds();
		bool shouldStop = false;

		lock (gate) {
			if (disposed) {
				return;
			}
			AdvanceRingLocked(nowSec);

			bool idleLongEnough = activeTransferCount == 0
				&& liveViewSubscribers == 0
				&& (nowSec - lastActivityEpochSecond) > IdleDecayGraceSeconds
				&& ComputeSlidingSpeedLocked(now) == 0;

			if (idleLongEnough) {
				tickRunning = false;
				shouldStop = true;
				tickTimer?.Change(Timeout.Infinite, Timeout.Infinite);
			}
		}

		NotifyStatusBar();

		if (shouldStop) {
			// Final notification after speed settled to 0 B/s so status bar returns to idle state cleanly.
		}
	}

	private void ScheduleSave() {
		if (debouncedSave != null && !string.IsNullOrWhiteSpace(storageFilePath)) {
			debouncedSave.Schedule();
		}
	}

	private void SaveNowSafe() {
		string? path;
		string json;
		lock (gate) {
			path = storageFilePath;
			if (string.IsNullOrWhiteSpace(path)) {
				return;
			}
			json = JsonConvert.SerializeObject(persistence, Formatting.Indented);
		}

		try {
			string? dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrWhiteSpace(dir)) {
				Directory.CreateDirectory(dir);
			}
			string tmp = $"{path}.{Guid.NewGuid():N}.tmp";
			File.WriteAllText(tmp, json);
			File.Move(tmp, path, overwrite: true);
		} catch {
			// Best-effort persistence; ignore transient IO errors.
		}
	}

	private void LoadFromDiskLocked(string filePath) {
		if (!File.Exists(filePath)) {
			persistence = new TrafficPersistenceModel();
			return;
		}

		try {
			string json = File.ReadAllText(filePath);
			TrafficPersistenceModel? loaded = JsonConvert.DeserializeObject<TrafficPersistenceModel>(json);
			if (loaded != null) {
				loaded.DailyBuckets ??= new Dictionary<string, TrafficBucket>(StringComparer.Ordinal);
				loaded.ArchiveBucket ??= new TrafficBucket();
				persistence = loaded;
				PruneOldDailyBucketsLocked();
			}
		} catch {
			persistence = new TrafficPersistenceModel();
		}
	}

	private void NotifyStatusBar() {
		void Raise() {
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SessionDownloadedBytes)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentBytesPerSecond)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActiveTransfer)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CompactSummary)));
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DetailedToolTip)));
		}

		Dispatcher? dispatcher = Application.Current?.Dispatcher;
		if (dispatcher == null || dispatcher.CheckAccess()) {
			Raise();
		} else {
			dispatcher.BeginInvoke(Raise, DispatcherPriority.Background);
		}
	}

	public void Dispose() {
		lock (gate) {
			if (disposed) {
				return;
			}
			disposed = true;
			tickRunning = false;
			tickTimer?.Dispose();
			TranslationSource.Instance.PropertyChanged -= OnTranslationChanged;
		}
		FlushSave();
	}

	private static long GetCategoryBytes(TrafficSnapshot snapshot, TrafficCategory category) {
		foreach (TrafficCategoryStat item in snapshot.CategoryBreakdown) {
			if (item.Category == category) {
				return item.Bytes;
			}
		}
		return 0;
	}

	private static List<TrafficCategoryStat> BuildCategoryBreakdown(TrafficBucket bucket) {
		TrafficCategory[] order = [
			TrafficCategory.Previews,
			TrafficCategory.Images,
			TrafficCategory.Videos,
			TrafficCategory.Downloads,
			TrafficCategory.Api,
		];

		long total = Math.Max(1, bucket.DownloadedBytes);
		List<TrafficCategoryStat> list = new(order.Length);
		foreach (TrafficCategory cat in order) {
			long bytes = bucket.BytesByCategory.GetValueOrDefault(cat);
			list.Add(new TrafficCategoryStat(
				cat,
				GetCategoryDisplayName(cat),
				bytes,
				bucket.DownloadedBytes > 0 ? bytes / (double)total : 0.0,
				GetCategoryColorHex(cat)));
		}
		return list;
	}

	private static List<TrafficSiteStat> BuildSiteBreakdown(TrafficBucket bucket) {
		if (bucket.BytesBySite.Count == 0 || bucket.DownloadedBytes <= 0) {
			return [];
		}

		long total = Math.Max(1, bucket.DownloadedBytes);
		return bucket.BytesBySite
			.Where(kv => kv.Value > 0)
			.OrderByDescending(kv => kv.Value)
			.ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
			.Select(kv => new TrafficSiteStat(
				kv.Key,
				kv.Value,
				kv.Value / (double)total,
				GetSiteColorHex(kv.Key)))
			.ToList();
	}

	public static string GetCategoryDisplayName(TrafficCategory category) =>
		LocalizationService.Instance.GetEnumDisplay(category);

	public static string GetCategoryColorHex(TrafficCategory category) => category switch {
		TrafficCategory.Previews => "#38BDF8",
		TrafficCategory.Images => "#8B5CF6",
		TrafficCategory.Videos => "#F43F5E",
		TrafficCategory.Downloads => "#F59E0B",
		TrafficCategory.Api => "#10B981",
		_ => "#94A3B8",
	};

	public static string GetSiteColorHex(string siteName) => siteName switch {
		SiteE621 => "#2589F5",
		SiteE926 => "#22C55E",
		SiteFloofgens => "#A78BFA",
		SiteBlepArt => "#F97316",
		SiteE6AI => "#FACC15",
		_ => "#94A3B8",
	};

	public static TrafficCategory ResolveMediaCategory(string? variant, Uri? uri = null) {
		if (string.Equals(variant, "preview", StringComparison.OrdinalIgnoreCase)) {
			return TrafficCategory.Previews;
		}
		if (string.Equals(variant, "video", StringComparison.OrdinalIgnoreCase)) {
			return TrafficCategory.Videos;
		}
		if (uri != null) {
			string ext = Path.GetExtension(uri.AbsolutePath);
			if (ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase)
				|| ext.Equals(".webm", StringComparison.OrdinalIgnoreCase)
				|| ext.Equals(".mov", StringComparison.OrdinalIgnoreCase)
				|| ext.Equals(".mkv", StringComparison.OrdinalIgnoreCase)) {
				return TrafficCategory.Videos;
			}
			if (uri.AbsolutePath.Contains("/preview/", StringComparison.OrdinalIgnoreCase)) {
				return TrafficCategory.Previews;
			}
		}
		return TrafficCategory.Images;
	}

	public static string ResolveSite(Uri? uri) => uri == null ? SiteOther : ResolveSiteFromHost(uri.Host);

	public static string ResolveSiteFromHint(string? siteOrUrl) {
		if (string.IsNullOrWhiteSpace(siteOrUrl)) {
			return SiteOther;
		}
		if (siteOrUrl is SiteE621 or SiteE926 or SiteE6AI or SiteBlepArt or SiteFloofgens or SiteOther) {
			return siteOrUrl;
		}
		if (Uri.TryCreate(siteOrUrl, UriKind.Absolute, out Uri? uri)) {
			return ResolveSiteFromHost(uri.Host);
		}
		return ResolveSiteFromHost(siteOrUrl);
	}

	private static string ResolveSiteFromHost(string host) {
		if (string.IsNullOrWhiteSpace(host)) {
			return SiteOther;
		}
		if (host.Contains("e6ai", StringComparison.OrdinalIgnoreCase)) {
			return SiteE6AI;
		}
		if (host.Contains("e926", StringComparison.OrdinalIgnoreCase)) {
			return SiteE926;
		}
		if (host.Contains("e621", StringComparison.OrdinalIgnoreCase)) {
			return SiteE621;
		}
		if (host.Contains("blep", StringComparison.OrdinalIgnoreCase)) {
			return SiteBlepArt;
		}
		if (host.Contains("floofgens", StringComparison.OrdinalIgnoreCase)) {
			return SiteFloofgens;
		}
		return SiteOther;
	}

	public static string FormatBytes(long bytes) {
		if (bytes <= 0) {
			return "0 B";
		}
		if (bytes < 1024) {
			return string.Create(CultureInfo.InvariantCulture, $"{bytes} B");
		}
		double kb = bytes / 1024.0;
		if (kb < 1024.0) {
			return string.Create(CultureInfo.InvariantCulture, $"{kb:0.#} KB");
		}
		double mb = kb / 1024.0;
		if (mb < 1024.0) {
			return string.Create(CultureInfo.InvariantCulture, $"{mb:0.##} MB");
		}
		double gb = mb / 1024.0;
		return string.Create(CultureInfo.InvariantCulture, $"{gb:0.##} GB");
	}

	public static string FormatSpeed(long bytesPerSecond) => $"{FormatBytes(Math.Max(0, bytesPerSecond))}/s";

	private static string FormatDateKey(DateTimeOffset dt) => dt.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

	private static Uri? TryParseUri(string? url) =>
		!string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri : null;

	private sealed class ActiveTransferLease(NetworkTrafficService owner) : IDisposable {
		private int disposed;

		public void Dispose() {
			if (Interlocked.Exchange(ref disposed, 1) == 0) {
				owner.ReleaseActiveTransfer();
			}
		}
	}
}
