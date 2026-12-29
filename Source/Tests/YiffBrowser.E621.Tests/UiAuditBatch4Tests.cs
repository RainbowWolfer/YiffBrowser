using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;
using YiffBrowser.BaseFramework.Controls;

namespace YiffBrowser.E621.Tests;

public sealed class UiAuditBatch4Tests {
	private static string GetRepoRoot() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		return dir!.FullName;
	}

	[Fact]
	public void PlaybackControl_SpeedFlags_TrackActivePresetExclusively() {
		WpfTestApplicationHost.Run(() => {
			PlaybackControl control = new();
			Assert.True(control.IsSpeed100);
			Assert.False(control.IsSpeed150);

			control.PlaybackSpeed = 1.5;
			Assert.False(control.IsSpeed100);
			Assert.True(control.IsSpeed150);
			Assert.Equal("1.5x", control.PlaybackSpeedText);

			control.PlaybackSpeed = 0.25;
			Assert.True(control.IsSpeed025);
			Assert.False(control.IsSpeed150);
		});
	}

	[Fact]
	public void PostDetailAndPlaybackXaml_EnforceTabularTimeDisabledTooltipsAndSingleResetZoom() {
		string root = GetRepoRoot();

		XDocument playbackDoc = XDocument.Load(Path.Combine(root, "Source", "YiffBrowser.BaseFramework", "Resources", "PlaybackControls.xaml"));
		XElement? playTimeText = playbackDoc
			.Descendants()
			.FirstOrDefault(e => e.Name.LocalName == "TextBlock" && e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == "PlayTimeText"));
		Assert.NotNull(playTimeText);
		string? fontFamily = playTimeText!.Attribute("FontFamily")?.Value;
		Assert.NotNull(fontFamily);
		Assert.Contains("Cascadia Mono", fontFamily!);

		XDocument detailDoc = XDocument.Load(Path.Combine(root, "Source", "Modules", "YiffBrowser.E621", "Views", "PostDetailView.xaml"));
		int showOnDisabledCount = detailDoc
			.Descendants()
			.Count(e => e.Name.LocalName == "Button" && e.Attributes().Any(a => a.Name.LocalName == "ToolTipService.ShowOnDisabled" && a.Value == "True"));
		Assert.Equal(3, showOnDisabledCount);

		XDocument dockDoc = XDocument.Load(Path.Combine(root, "Source", "Modules", "YiffBrowser.E621", "Views", "PostDetailDockView.xaml"));
		XElement? dockTabControl = dockDoc
			.Descendants()
			.FirstOrDefault(e => e.Name.LocalName == "TabControl" && e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == "DockTabControl"));
		Assert.NotNull(dockTabControl);
		Assert.Contains(dockTabControl!.Descendants(), e => e.Name.LocalName == "ScrollViewerEx");

		XDocument relationsDoc = XDocument.Load(Path.Combine(root, "Source", "Modules", "YiffBrowser.E621", "Views", "RelationsGraphView.xaml"));
		int resetZoomButtons = relationsDoc
			.Descendants()
			.Count(e => e.Name.LocalName == "Button" && e.Attribute("Click")?.Value == "ResetZoom_Click");
		Assert.Equal(1, resetZoomButtons);
	}
}
