using DevExpress.Mvvm;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Shortcuts;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Views;

internal partial class PostDetailViewModel {
	private DispatcherTimer? slideshowTimer;
	private readonly Stopwatch slideshowStopwatch = new();

	private bool isSlideshowRunning;
	public bool IsSlideshowRunning {
		get => isSlideshowRunning;
		set {
			if (isSlideshowRunning == value) {
				return;
			}
			if (value) {
				StartSlideshow();
				if (!isSlideshowRunning) {
					RaisePropertyChanged(() => IsSlideshowRunning);
				}
			} else {
				StopSlideshow();
			}
		}
	}

	public double SlideshowProgress {
		get => GetProperty(() => SlideshowProgress);
		private set => SetProperty(() => SlideshowProgress, value);
	}

	public double SlideshowIntervalSeconds {
		get => GetProperty(() => SlideshowIntervalSeconds);
		set {
			double clamped = Math.Clamp(value, 1, 60);
			if (SetProperty(() => SlideshowIntervalSeconds, clamped)) {
				RaisePropertyChanged(() => SlideshowToolTip);
				RaiseSlideshowIntervalPresets();
				if (IsSlideshowRunning) {
					slideshowStopwatch.Restart();
					SlideshowProgress = 0;
				}
				SaveLayoutPreference();
			}
		}
	}

	public bool IsSlideshowInterval2s => Math.Abs(SlideshowIntervalSeconds - 2) < 0.01;
	public bool IsSlideshowInterval3s => Math.Abs(SlideshowIntervalSeconds - 3) < 0.01;
	public bool IsSlideshowInterval5s => Math.Abs(SlideshowIntervalSeconds - 5) < 0.01;
	public bool IsSlideshowInterval8s => Math.Abs(SlideshowIntervalSeconds - 8) < 0.01;
	public bool IsSlideshowInterval12s => Math.Abs(SlideshowIntervalSeconds - 12) < 0.01;

	private void RaiseSlideshowIntervalPresets() {
		RaisePropertyChanged(() => IsSlideshowInterval2s);
		RaisePropertyChanged(() => IsSlideshowInterval3s);
		RaisePropertyChanged(() => IsSlideshowInterval5s);
		RaisePropertyChanged(() => IsSlideshowInterval8s);
		RaisePropertyChanged(() => IsSlideshowInterval12s);
	}

	public bool SlideshowShuffle {
		get => GetProperty(() => SlideshowShuffle);
		set {
			if (SetProperty(() => SlideshowShuffle, value)) {
				RaisePropertyChanged(() => SlideshowToolTip);
				SaveLayoutPreference();
			}
		}
	}

	public string SlideshowToolTip {
		get {
			LocalizationService loc = LocalizationService.Instance;
			string key = ShortcutUI.FormatPrimary(ShortcutActions.DetailToggleSlideshow);
			string keySuffix = string.IsNullOrEmpty(key) ? string.Empty : $" · {key}";
			string templateKey = IsSlideshowRunning
				? (SlideshowShuffle ? LocKeys.E621_Detail_SlideshowPauseShuffle : LocKeys.E621_Detail_SlideshowPause)
				: (SlideshowShuffle ? LocKeys.E621_Detail_SlideshowStartShuffle : LocKeys.E621_Detail_SlideshowStart);
			return $"{loc.Format(templateKey, SlideshowIntervalSeconds.ToString("0", CultureInfo.InvariantCulture))}{keySuffix}";
		}
	}

	private DelegateCommand? toggleSlideshowCommand;
	public ICommand ToggleSlideshowCommand => toggleSlideshowCommand ??= new DelegateCommand(ToggleSlideshow);
	private void ToggleSlideshow() {
		if (IsSlideshowRunning) {
			StopSlideshow();
		} else {
			StartSlideshow();
		}
	}

	private DelegateCommand<string?>? setSlideshowIntervalCommand;
	public ICommand SetSlideshowIntervalCommand => setSlideshowIntervalCommand ??= new DelegateCommand<string?>(param => {
		if (double.TryParse(param, NumberStyles.Any, CultureInfo.InvariantCulture, out double seconds)) {
			SlideshowIntervalSeconds = seconds;
		}
	});

	private void StartSlideshow() {
		if (Post == null || ParentViewModel == null) {
			return;
		}
		if (SlideshowIntervalSeconds < 1) {
			SlideshowIntervalSeconds = 5;
		}

		slideshowTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
		slideshowTimer.Tick -= OnSlideshowTimerTick;
		slideshowTimer.Tick += OnSlideshowTimerTick;
		slideshowStopwatch.Restart();
		SlideshowProgress = 0;
		isSlideshowRunning = true;
		RaisePropertyChanged(() => IsSlideshowRunning);
		RaisePropertyChanged(() => SlideshowToolTip);
		slideshowTimer.Start();
	}

	private void StopSlideshow() {
		slideshowTimer?.Stop();
		slideshowStopwatch.Stop();
		if (isSlideshowRunning) {
			isSlideshowRunning = false;
			RaisePropertyChanged(() => IsSlideshowRunning);
			RaisePropertyChanged(() => SlideshowToolTip);
		}
		SlideshowProgress = 0;
	}

	private void OnSlideshowTimerTick(object? sender, EventArgs e) {
		if (!IsSlideshowRunning || Post == null || ParentViewModel == null) {
			StopSlideshow();
			return;
		}

		double intervalMs = Math.Max(1000, SlideshowIntervalSeconds * 1000.0);
		double progress = slideshowStopwatch.Elapsed.TotalMilliseconds / intervalMs;
		if (progress < 1.0) {
			SlideshowProgress = progress;
			return;
		}

		SlideshowProgress = 0;
		slideshowStopwatch.Restart();
		AdvanceSlideshow();
	}

	private void AdvanceSlideshow() {
		if (ParentViewModel == null) {
			return;
		}

		if (SlideshowShuffle) {
			IList<E621Post> pool = ParentViewModel.VisiblePosts.Count > 0 ? ParentViewModel.VisiblePosts : ParentViewModel.TabItem.Posts;
			if (pool.Count > 1) {
				E621Post? candidate = null;
				for (int i = 0; i < 6; i++) {
					E621Post pick = pool[Random.Shared.Next(pool.Count)];
					if (Post == null || pick.ID != Post.ID) {
						candidate = pick;
						break;
					}
				}
				candidate ??= pool[Random.Shared.Next(pool.Count)];
				ParentViewModel.ViewPostDetailCommandDirect.Execute(candidate);
				return;
			}
		}

		ParentViewModel.NextPost();
	}
}
