using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;
using YiffBrowser.BaseFramework.Controls;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.BaseFramework.Views.Dialogs;

namespace YiffBrowser.E621.Tests;

public class NativeControlsPhase3Tests {
	[Fact]
	public void NumericUpDown_ClampsAndRoundsValueToRange() {
		WpfTestApplicationHost.Run(() => {
			NumericUpDown nud = new() {
				Minimum = 1,
				Maximum = 100,
				DecimalPlaces = 0,
				Value = 50,
			};
			Assert.Equal(50.0, nud.Value);

			nud.Value = 250;
			Assert.Equal(100.0, nud.Value);

			nud.Value = -10;
			Assert.Equal(1.0, nud.Value);

			nud.Value = 12.6;
			Assert.Equal(13.0, nud.Value);

			nud.Maximum = 10;
			Assert.Equal(10.0, nud.Value);
		});
	}

	[Fact]
	public void CircleProgressBar_BuildsValidArcGeometry_AcrossSweepAngles() {
		Geometry partial = CircleProgressBar.BuildArcGeometry(16, 16, 14, 0, 90);
		Assert.NotNull(partial);
		Assert.True(partial.IsFrozen);

		Geometry large = CircleProgressBar.BuildArcGeometry(16, 16, 14, 0, 270);
		Assert.NotNull(large);
		Assert.True(large.IsFrozen);

		Geometry full = CircleProgressBar.BuildArcGeometry(16, 16, 14, 0, 360);
		Assert.IsType<EllipseGeometry>(full);
		Assert.True(full.IsFrozen);
	}

	[Fact]
	public void SearchBox_TriggerSearch_RaisesSearchStartedAndExecutesCommand() {
		WpfTestApplicationHost.Run(() => {
			string? eventPayload = null;
			object? commandPayload = null;
			SearchBox box = new() {
				Text = "fox rating:s",
				Command = new DelegateCommandStub(p => commandPayload = p),
			};
			box.SearchStarted += (_, e) => eventPayload = e.Info;

			box.TriggerSearch();

			Assert.Equal("fox rating:s", eventPayload);
			Assert.Equal("fox rating:s", commandPayload);
		});
	}

	[Fact]
	public void PaginationEx_BuildVisiblePages_FormatsCompactAndEllipsisRanges() {
		Assert.Equal([1, 2, 3, 4, 5], PaginationEx.BuildVisiblePages(3, 5, 2));
		Assert.Equal([1, 2, 3, 4, null, 20], PaginationEx.BuildVisiblePages(2, 20, 2));
		Assert.Equal([1, null, 8, 9, 10, 11, 12, null, 20], PaginationEx.BuildVisiblePages(10, 20, 2));
		Assert.Equal([1, null, 17, 18, 19, 20], PaginationEx.BuildVisiblePages(19, 20, 2));
	}

	[Fact]
	public void PaginationEx_SelectPage_UpdatesPageIndexAndRaisesPageUpdated() {
		WpfTestApplicationHost.Run(() => {
			int? updatedPage = null;
			PaginationEx pager = new() {
				MaxPageCount = 12,
				PageIndex = 1,
			};
			pager.PageUpdated += (_, e) => updatedPage = e.Info;

			pager.SelectPage(7);
			Assert.Equal(7, pager.PageIndex);
			Assert.Equal(7, updatedPage);

			pager.SelectPage(999);
			Assert.Equal(12, pager.PageIndex);
			Assert.Equal(12, updatedPage);
		});
	}

	[Fact]
	public void ThemedMessageBox_TestOverrideHandler_InterceptsShowWithoutModal() {
		ThemedMessageBoxRequest? captured = null;
		ThemedMessageBox.TestOverrideHandler = req => {
			captured = req;
			return MessageBoxResult.Yes;
		};
		try {
			MessageBoxResult result = ThemedMessageBox.Show(
				"Delete selected items?",
				"Confirm Deletion",
				MessageBoxButton.YesNo,
				MessageBoxImage.Warning,
				MessageBoxResult.No);

			Assert.Equal(MessageBoxResult.Yes, result);
			Assert.NotNull(captured);
			Assert.Equal("Delete selected items?", captured!.MessageBoxText);
			Assert.Equal("Confirm Deletion", captured.Caption);
			Assert.Equal(MessageBoxButton.YesNo, captured.Button);
			Assert.Equal(MessageBoxImage.Warning, captured.Icon);
		} finally {
			ThemedMessageBox.TestOverrideHandler = null;
		}
	}

	[Theory]
	[InlineData(MessageBoxResult.None, MessageBoxButton.OK, MessageBoxResult.OK)]
	[InlineData(MessageBoxResult.None, MessageBoxButton.OKCancel, MessageBoxResult.Cancel)]
	[InlineData(MessageBoxResult.None, MessageBoxButton.YesNo, MessageBoxResult.No)]
	[InlineData(MessageBoxResult.None, MessageBoxButton.YesNoCancel, MessageBoxResult.Cancel)]
	[InlineData(MessageBoxResult.Yes, MessageBoxButton.YesNo, MessageBoxResult.Yes)]
	public void ThemedMessageBox_ResolveFinalResult_MapsCloseDefaults(
		MessageBoxResult raw,
		MessageBoxButton layout,
		MessageBoxResult expected) {
		Assert.Equal(expected, ThemedMessageBox.ResolveFinalResult(raw, layout));
	}

	[Fact]
	public void ThemedMessageBoxWindow_BuildsExpectedActionButtonsAndCopyButton() {
		WpfTestApplicationHost.Run(() => {
			ThemedMessageBoxWindow dialog = new(
				"Network request failed (HTTP 503).",
				"Connection Error",
				MessageBoxButton.YesNoCancel,
				MessageBoxImage.Error,
				MessageBoxResult.Yes);

			dialog.Measure(new Size(520, 400));
			dialog.Arrange(new Rect(0, 0, 520, 400));
			dialog.UpdateLayout();

			Button? copyBtn = dialog.FindName("CopyButton") as Button;
			StackPanel? actions = dialog.FindName("ActionButtonsPanel") as StackPanel;
			Assert.NotNull(copyBtn);
			Assert.NotNull(actions);
			Assert.Equal(3, actions!.Children.Count);
		});
	}

	[Fact]
	public void NoHandyControlReferences_InAnyCsprojOrXamlFile() {
		System.IO.DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		string sourceRoot = System.IO.Path.Combine(dir!.FullName, "Source");
		List<string> violations = [];

		foreach (string file in System.IO.Directory.EnumerateFiles(sourceRoot, "*.*", System.IO.SearchOption.AllDirectories)) {
			if (file.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase)
				|| file.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase)
				|| file.Contains("_wpftmp.csproj", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			string ext = System.IO.Path.GetExtension(file);
			if (!ext.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
				&& !ext.Equals(".xaml", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			string content = System.IO.File.ReadAllText(file);
			if (content.Contains("HandyControl", StringComparison.OrdinalIgnoreCase)
				|| content.Contains("handyorg.github.io/handycontrol", StringComparison.OrdinalIgnoreCase)) {
				// Ignore harmless historical comments mentioning HandyControl
				string withoutComments = System.Text.RegularExpressions.Regex.Replace(content, "<!--.*?-->", "", System.Text.RegularExpressions.RegexOptions.Singleline);
				if (withoutComments.Contains("HandyControl", StringComparison.OrdinalIgnoreCase)
					|| withoutComments.Contains("handyorg.github.io/handycontrol", StringComparison.OrdinalIgnoreCase)) {
					violations.Add(System.IO.Path.GetRelativePath(dir.FullName, file));
				}
			}
		}

		Assert.True(violations.Count == 0, "Found remaining HandyControl references:\n" + string.Join("\n", violations));
	}

	private sealed class DelegateCommandStub(Action<object?> execute) : System.Windows.Input.ICommand {
		public event EventHandler? CanExecuteChanged {
			add { }
			remove { }
		}

		public bool CanExecute(object? parameter) => true;
		public void Execute(object? parameter) => execute(parameter);
	}
}
