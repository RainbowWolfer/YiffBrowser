using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.Tests;

public class VideoScrubberRegressionTests {

	[Fact]
	public void SliderEx_FastClickReleasedDuringPause_CompletesImmediatelyWithoutSticking() {
		RunOnSta(() => {
			TestableSliderEx slider = CreateTemplatedSlider(livePressed: false, captureSucceeded: true);

			int startedCount = 0;
			int completedCount = 0;
			int progressedCount = 0;
			slider.ScrubStarted += (_, _) => startedCount++;
			slider.ScrubProgressed += (_, _) => progressedCount++;
			slider.ScrubCompleted += (_, _) => completedCount++;

			MouseButtonEventArgs downArgs = new(Mouse.PrimaryDevice, 0, MouseButton.Left) {
				RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
				Source = slider,
			};
			slider.RaiseEvent(downArgs);

			Assert.Equal(1, startedCount);
			Assert.Equal(1, completedCount);
			Assert.False(slider.IsScrubbing);

			// Simulate PlaybackControl.Tick advancing Slider.Value during normal playback while mouse moves elsewhere
			slider.Value = 5000;
			int progressedAfterComplete = progressedCount;

			MouseEventArgs moveArgs = new(Mouse.PrimaryDevice, 1) {
				RoutedEvent = UIElement.MouseMoveEvent,
				Source = slider,
			};
			slider.RaiseEvent(moveArgs);

			Assert.Equal(5000, slider.Value);
			Assert.Equal(progressedAfterComplete, progressedCount);
			Assert.False(slider.IsScrubbing);
		});
	}

	[Fact]
	public void SliderEx_SwallowedMouseUpAcrossWindowSwitch_SelfHealsOnFirstReleasedMouseMove() {
		RunOnSta(() => {
			TestableSliderEx slider = CreateTemplatedSlider(livePressed: true, captureSucceeded: true);

			int startedCount = 0;
			int completedCount = 0;
			slider.ScrubStarted += (_, _) => startedCount++;
			slider.ScrubCompleted += (_, _) => completedCount++;

			MouseButtonEventArgs downArgs = new(Mouse.PrimaryDevice, 0, MouseButton.Left) {
				RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
				Source = slider,
			};
			slider.RaiseEvent(downArgs);

			Assert.Equal(1, startedCount);
			Assert.Equal(0, completedCount);
			Assert.True(slider.IsScrubbing);

			// Simulate swallowed MouseUp across FlyleafHost.Overlay / multi-window focus switch:
			// Mouse.PrimaryDevice.LeftButton is Released during test, so the first MouseMove must self-heal.
			MouseEventArgs moveArgs = new(Mouse.PrimaryDevice, 1) {
				RoutedEvent = UIElement.MouseMoveEvent,
				Source = slider,
			};
			slider.RaiseEvent(moveArgs);

			Assert.False(slider.IsScrubbing);
			Assert.Equal(1, completedCount);

			// Subsequent playback timer updates must never be yanked back by ghost dragging
			slider.Value = 7500;
			slider.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 2) {
				RoutedEvent = UIElement.MouseMoveEvent,
				Source = slider,
			});
			Assert.Equal(7500, slider.Value);
			Assert.Equal(1, completedCount);
		});
	}

	[Fact]
	public void SliderEx_WhenHiddenDuringActiveScrub_CancelsScrubCleanly() {
		RunOnSta(() => {
			TestableSliderEx slider = CreateTemplatedSlider(livePressed: true, captureSucceeded: true);
			int completedCount = 0;
			slider.ScrubCompleted += (_, _) => completedCount++;

			slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) {
				RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
				Source = slider,
			});
			Assert.True(slider.IsScrubbing);

			slider.Visibility = Visibility.Collapsed;
			Assert.False(slider.IsScrubbing);
			Assert.Equal(1, completedCount);
		});
	}

	[Fact]
	public void PlaybackControl_CurTimeSetter_IgnoredOutsideActiveScrub() {
		RunOnSta(() => {
			PlaybackControl control = new();
			control.CurTime = 123_456_789L;
			Assert.Equal(0L, control.CurTime);
		});
	}

	[Fact]
	public void PlaybackControlsXaml_RealTemplate_AppliesCleanlyWithZeroBindingErrorsAndThumbTrigger() {
		RunOnSta(() => {
			Application app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
			if (app.Resources.MergedDictionaries.Count == 0) {
				app.Resources.MergedDictionaries.Add(new ResourceDictionary {
					Source = new Uri("pack://application:,,,/HandyControl;component/Themes/Theme.xaml", UriKind.Absolute),
				});
				app.Resources.MergedDictionaries.Add(new ResourceDictionary {
					Source = new Uri("pack://application:,,,/HandyControl;component/Themes/Basic/Colors/Dark.xaml", UriKind.Absolute),
				});
				app.Resources.MergedDictionaries.Add(new ResourceDictionary {
					Source = new Uri("pack://application:,,,/YiffBrowser.BaseFramework;component/Resources/FrameworkTheme.xaml", UriKind.Absolute),
				});
			}

			ResourceDictionary playbackDict = new() {
				Source = new Uri("pack://application:,,,/YiffBrowser.BaseFramework;component/Resources/PlaybackControls.xaml", UriKind.Absolute),
			};

			List<string> bindingErrors = [];
			BindingErrorTraceListener listener = new(bindingErrors);
			SourceLevels previousLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
			PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning | SourceLevels.Error;
			PresentationTraceSources.DataBindingSource.Listeners.Add(listener);

			try {
				TestableSliderEx slider = new() {
					LiveMousePressed = true,
					CaptureResult = true,
					Style = (Style)playbackDict["Slider.Playback"],
					Minimum = 0,
					Maximum = 10000,
					Value = 2500,
					Width = 400,
					Height = 24,
				};

				slider.ApplyTemplate();
				slider.Measure(new Size(400, 24));
				slider.Arrange(new Rect(0, 0, 400, 24));
				slider.UpdateLayout();

				Track? track = slider.Template.FindName("PART_Track", slider) as Track;
				Assert.NotNull(track);
				Assert.NotNull(track.Thumb);
				track.Thumb.ApplyTemplate();
				track.Thumb.UpdateLayout();

				Border? borderDot = track.Thumb.Template.FindName("BorderDot", track.Thumb) as Border;
				Assert.NotNull(borderDot);
				Assert.Equal(new Thickness(0), borderDot.BorderThickness);
				Assert.Null(track.Thumb.Template.FindName("AnywhereCover", track.Thumb));

				// Enter scrub -> DataTrigger sets BorderDot.BorderThickness to 4; CancelScrub reverts to 0
				slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) {
					RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
					Source = slider,
				});
				slider.UpdateLayout();
				Assert.True(slider.IsScrubbing);
				Assert.Equal(new Thickness(4), borderDot.BorderThickness);

				slider.CancelScrub();
				slider.UpdateLayout();
				Assert.False(slider.IsScrubbing);
				Assert.Equal(new Thickness(0), borderDot.BorderThickness);

				PresentationTraceSources.DataBindingSource.Flush();
				Assert.Empty(bindingErrors);
			} finally {
				PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
				PresentationTraceSources.DataBindingSource.Switch.Level = previousLevel;
			}
		});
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

	private static TestableSliderEx CreateTemplatedSlider(bool livePressed, bool captureSucceeded) {
		const string templateXaml = """
			<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
			                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
			                 TargetType="Slider">
				<Grid>
					<Track x:Name="PART_Track">
						<Track.Thumb>
							<Thumb Width="18" Height="18"/>
						</Track.Thumb>
					</Track>
				</Grid>
			</ControlTemplate>
			""";

		ControlTemplate template = (ControlTemplate)XamlReader.Parse(templateXaml);
		TestableSliderEx slider = new() {
			LiveMousePressed = livePressed,
			CaptureResult = captureSucceeded,
			Minimum = 0,
			Maximum = 10000,
			Value = 1000,
			Width = 400,
			Height = 24,
			Template = template,
		};

		slider.ApplyTemplate();
		slider.Measure(new Size(400, 24));
		slider.Arrange(new Rect(0, 0, 400, 24));
		slider.UpdateLayout();
		return slider;
	}

	private static void RunOnSta(Action action) {
		Exception? failure = null;
		Thread thread = new(() => {
			try {
				action();
			} catch (Exception ex) {
				failure = ex;
			}
		});
		thread.SetApartmentState(ApartmentState.STA);
		thread.Start();
		thread.Join();
		if (failure != null) {
			ExceptionDispatchInfo.Capture(failure).Throw();
		}
	}

	private sealed class TestableSliderEx : SliderEx {
		public bool LiveMousePressed { get; set; }
		public bool CaptureResult { get; set; } = true;

		internal override bool IsLiveMouseLeftButtonPressed() => LiveMousePressed;
		internal override bool TryCapturePointer() => CaptureResult;
	}
}
