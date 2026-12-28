using System.Globalization;

namespace YiffBrowser.BaseFramework.Helpers;

public enum VideoAbLoopAction {
	None,
	JumpToA,
	JumpToB,
}

/// <summary>
/// Pure helper for video playback speed presets and A-B loop range state transitions.
/// </summary>
public sealed class VideoAbLoopState {
	public const long MinLoopSpanTicks = 200 * TimeSpan.TicksPerMillisecond;
	public const long DefaultSeekCooldownMs = 250;

	public static IReadOnlyList<double> SpeedPresets { get; } = [0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0];
	public const double MinSpeed = 0.25;
	public const double MaxSpeed = 2.0;

	public long? PointATicks { get; private set; }
	public long? PointBTicks { get; private set; }

	public bool HasPointA => PointATicks.HasValue;
	public bool IsActive => PointATicks.HasValue && PointBTicks.HasValue && PointBTicks.Value > PointATicks.Value;

	public static double NormalizeSpeed(double speed) {
		if (!double.IsFinite(speed) || speed <= 0) {
			return 1.0;
		}
		return Math.Round(Math.Clamp(speed, MinSpeed, MaxSpeed), 2, MidpointRounding.AwayFromZero);
	}

	public static double StepSpeed(double currentSpeed, int delta) {
		double current = NormalizeSpeed(currentSpeed);
		if (delta == 0) {
			return current;
		}

		if (delta > 0) {
			for (int i = 0; i < SpeedPresets.Count; i++) {
				if (SpeedPresets[i] > current + 0.005) {
					return SpeedPresets[i];
				}
			}
			return SpeedPresets[^1];
		}

		for (int i = SpeedPresets.Count - 1; i >= 0; i--) {
			if (SpeedPresets[i] < current - 0.005) {
				return SpeedPresets[i];
			}
		}
		return SpeedPresets[0];
	}

	public static string FormatSpeed(double speed) {
		double normalized = NormalizeSpeed(speed);
		return string.Create(CultureInfo.InvariantCulture, $"{normalized:0.##}x");
	}

	public static string FormatTimestamp(long ticks) {
		TimeSpan ts = TimeSpan.FromTicks(Math.Max(0, ticks));
		return ts.TotalHours >= 1
			? $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}"
			: $"{ts.Minutes:00}:{ts.Seconds:00}";
	}

	/// <summary>
	/// Cycles A-B state: Off -> Set A -> Set B (active) -> Clear.
	/// Returns true when the state changed.
	/// </summary>
	public bool CycleAt(long currentTicks, long durationTicks) {
		if (durationTicks <= 0) {
			Clear();
			return false;
		}

		long clamped = Math.Clamp(currentTicks, 0, durationTicks);
		if (!PointATicks.HasValue) {
			PointATicks = clamped;
			PointBTicks = null;
			return true;
		}

		if (!PointBTicks.HasValue) {
			return SetPointB(clamped, durationTicks);
		}

		Clear();
		return true;
	}

	public bool SetPointA(long ticks, long durationTicks) {
		if (durationTicks <= 0) {
			return false;
		}

		long clamped = Math.Clamp(ticks, 0, durationTicks);
		PointATicks = clamped;
		if (PointBTicks.HasValue && PointBTicks.Value - clamped < MinLoopSpanTicks) {
			PointBTicks = null;
		}
		return true;
	}

	public bool SetPointB(long ticks, long durationTicks) {
		if (durationTicks <= 0) {
			return false;
		}

		long clamped = Math.Clamp(ticks, 0, durationTicks);
		if (!PointATicks.HasValue) {
			PointATicks = 0;
		}

		long a = PointATicks.Value;
		long b = clamped;
		if (b < a) {
			(a, b) = (b, a);
		}

		if (b - a < MinLoopSpanTicks) {
			long expandedB = Math.Min(durationTicks, a + MinLoopSpanTicks);
			if (expandedB - a >= MinLoopSpanTicks) {
				b = expandedB;
			} else {
				long expandedA = Math.Max(0, b - MinLoopSpanTicks);
				if (b - expandedA >= MinLoopSpanTicks) {
					a = expandedA;
				} else {
					return false;
				}
			}
		}

		PointATicks = a;
		PointBTicks = b;
		return true;
	}

	public void Clear() {
		PointATicks = null;
		PointBTicks = null;
	}

	/// <summary>
	/// Evaluates whether playback should jump back to the loop boundary.
	/// </summary>
	public VideoAbLoopAction EvaluateLoopAction(
		long currentTicks,
		bool isReversePlayback,
		bool reachedEnd,
		long elapsedSinceLastJumpMs,
		long cooldownMs = DefaultSeekCooldownMs
	) {
		if (!IsActive || elapsedSinceLastJumpMs < cooldownMs) {
			return VideoAbLoopAction.None;
		}

		long a = PointATicks!.Value;
		long b = PointBTicks!.Value;

		if (!isReversePlayback) {
			if (reachedEnd || currentTicks >= b) {
				return VideoAbLoopAction.JumpToA;
			}
		} else {
			if (reachedEnd || currentTicks <= a) {
				return VideoAbLoopAction.JumpToB;
			}
		}

		return VideoAbLoopAction.None;
	}
}
