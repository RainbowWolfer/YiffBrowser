using Xunit;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.Tests;

public sealed class VideoPlaybackSpeedAndAbLoopTests {
	[Fact]
	public void SpeedHelpers_NormalizeStepAndFormatCorrectly() {
		Assert.Equal(1.0, VideoAbLoopState.NormalizeSpeed(0));
		Assert.Equal(1.0, VideoAbLoopState.NormalizeSpeed(double.NaN));
		Assert.Equal(0.25, VideoAbLoopState.NormalizeSpeed(0.1));
		Assert.Equal(2.0, VideoAbLoopState.NormalizeSpeed(5.0));

		Assert.Equal(1.25, VideoAbLoopState.StepSpeed(1.0, 1));
		Assert.Equal(0.75, VideoAbLoopState.StepSpeed(1.0, -1));
		Assert.Equal(2.0, VideoAbLoopState.StepSpeed(2.0, 1));
		Assert.Equal(0.25, VideoAbLoopState.StepSpeed(0.25, -1));
		Assert.Equal(1.0, VideoAbLoopState.StepSpeed(0.8, 1));
		Assert.Equal(0.75, VideoAbLoopState.StepSpeed(0.8, -1));

		Assert.Equal("1x", VideoAbLoopState.FormatSpeed(1.0));
		Assert.Equal("0.5x", VideoAbLoopState.FormatSpeed(0.5));
		Assert.Equal("1.25x", VideoAbLoopState.FormatSpeed(1.25));
		Assert.Equal("2x", VideoAbLoopState.FormatSpeed(2.0));
	}

	[Fact]
	public void AbLoop_CyclesOffToAToActiveRangeToCleared() {
		long duration = TimeSpan.FromSeconds(30).Ticks;
		VideoAbLoopState state = new();

		Assert.False(state.HasPointA);
		Assert.False(state.IsActive);

		Assert.True(state.CycleAt(TimeSpan.FromSeconds(5).Ticks, duration));
		Assert.True(state.HasPointA);
		Assert.False(state.IsActive);
		Assert.Equal(TimeSpan.FromSeconds(5).Ticks, state.PointATicks);

		Assert.True(state.CycleAt(TimeSpan.FromSeconds(12).Ticks, duration));
		Assert.True(state.IsActive);
		Assert.Equal(TimeSpan.FromSeconds(5).Ticks, state.PointATicks);
		Assert.Equal(TimeSpan.FromSeconds(12).Ticks, state.PointBTicks);

		Assert.True(state.CycleAt(TimeSpan.FromSeconds(9).Ticks, duration));
		Assert.False(state.HasPointA);
		Assert.False(state.IsActive);
	}

	[Fact]
	public void AbLoop_SwapsReversedPointsAndEnforcesMinSpan() {
		long duration = TimeSpan.FromSeconds(20).Ticks;
		VideoAbLoopState state = new();

		Assert.True(state.SetPointA(TimeSpan.FromSeconds(10).Ticks, duration));
		// Setting B earlier than A automatically swaps to [4s, 10s].
		Assert.True(state.SetPointB(TimeSpan.FromSeconds(4).Ticks, duration));
		Assert.Equal(TimeSpan.FromSeconds(4).Ticks, state.PointATicks);
		Assert.Equal(TimeSpan.FromSeconds(10).Ticks, state.PointBTicks);

		// Setting B almost identical to A expands to MinLoopSpanTicks rather than creating a zero-width loop.
		state.Clear();
		Assert.True(state.SetPointA(TimeSpan.FromSeconds(5).Ticks, duration));
		Assert.True(state.SetPointB(TimeSpan.FromSeconds(5).Ticks + 10, duration));
		Assert.True(state.IsActive);
		Assert.True(state.PointBTicks!.Value - state.PointATicks!.Value >= VideoAbLoopState.MinLoopSpanTicks);
	}

	[Fact]
	public void AbLoop_EvaluatesForwardReverseAndCooldownGuards() {
		long duration = TimeSpan.FromSeconds(30).Ticks;
		VideoAbLoopState state = new();
		state.SetPointA(TimeSpan.FromSeconds(5).Ticks, duration);
		state.SetPointB(TimeSpan.FromSeconds(10).Ticks, duration);

		// Inside range: no jump.
		Assert.Equal(VideoAbLoopAction.None, state.EvaluateLoopAction(TimeSpan.FromSeconds(7).Ticks, isReversePlayback: false, reachedEnd: false, elapsedSinceLastJumpMs: 500));

		// Past B in forward playback: jump to A.
		Assert.Equal(VideoAbLoopAction.JumpToA, state.EvaluateLoopAction(TimeSpan.FromSeconds(10.1).Ticks, isReversePlayback: false, reachedEnd: false, elapsedSinceLastJumpMs: 500));

		// Cooldown prevents re-entrant rapid seeks before Flyleaf settles.
		Assert.Equal(VideoAbLoopAction.None, state.EvaluateLoopAction(TimeSpan.FromSeconds(10.1).Ticks, isReversePlayback: false, reachedEnd: false, elapsedSinceLastJumpMs: 80));

		// Past A in reverse playback: jump to B.
		Assert.Equal(VideoAbLoopAction.JumpToB, state.EvaluateLoopAction(TimeSpan.FromSeconds(4.9).Ticks, isReversePlayback: true, reachedEnd: false, elapsedSinceLastJumpMs: 500));
	}

	[Fact]
	public void VideoControlsParameters_PersistsSpeedAndSpeedButton() {
		VideoControlsState state = new() {
			PlaybackSpeed = 1.5,
			SpeedButton = false,
		};
		VideoControlsParameters parameters = new();
		parameters.Apply(state);

		Assert.Equal(1.5, parameters.PlaybackSpeed);
		Assert.False(parameters.SpeedButton);

		VideoControlsState roundTrip = new();
		parameters.WriteTo(roundTrip);
		Assert.Equal(1.5, roundTrip.PlaybackSpeed);
		Assert.False(roundTrip.SpeedButton);
	}
}
