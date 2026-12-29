using System.IO;
using Xunit;
using YiffBrowser.E621.Views;
using YiffBrowser.E621.Views.Subs;

namespace YiffBrowser.E621.Tests;

public sealed class CodeBehindModularityTests {
	private static string FindRepoRoot() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate YiffBrowser.slnx from test base directory.");
	}

	[Fact]
	public void SplitViewsAndViewModels_KeepFocusedPartialFiles_UnderModularLineBudget() {
		string repoRoot = FindRepoRoot();
		string viewsDir = Path.Combine(repoRoot, "Source", "Modules", "YiffBrowser.E621", "Views");
		string subsDir = Path.Combine(viewsDir, "Subs");

		string[] expectedModularFiles = [
			Path.Combine(viewsDir, "PostsView.xaml.cs"),
			Path.Combine(viewsDir, "PostsViewModel.cs"),
			Path.Combine(viewsDir, "PostsViewModel.Pagination.cs"),
			Path.Combine(viewsDir, "PostsViewModel.Loading.cs"),
			Path.Combine(viewsDir, "PostsViewModel.Filtering.cs"),
			Path.Combine(viewsDir, "PostsViewModel.Maintenance.cs"),
			Path.Combine(viewsDir, "PostsViewModel.Actions.cs"),
			Path.Combine(viewsDir, "PostsViewModel.DetailNavigation.cs"),
			Path.Combine(viewsDir, "PostDetailView.xaml.cs"),
			Path.Combine(viewsDir, "PostDetailView.CursorAutoHide.cs"),
			Path.Combine(viewsDir, "PostDetailViewModel.cs"),
			Path.Combine(viewsDir, "PostDetailViewModel.Actions.cs"),
			Path.Combine(viewsDir, "PostDetailViewModel.Slideshow.cs"),
			Path.Combine(subsDir, "VideoDisplayer.xaml.cs"),
			Path.Combine(subsDir, "VideoDisplayer.Engine.cs"),
			Path.Combine(subsDir, "VideoDisplayer.NativeHost.cs"),
			Path.Combine(subsDir, "VideoDisplayer.Controls.cs"),
		];

		foreach (string filePath in expectedModularFiles) {
			Assert.True(File.Exists(filePath), $"Expected modular partial file missing: {Path.GetFileName(filePath)}");
			int lineCount = File.ReadAllLines(filePath).Length;
			Assert.True(
				lineCount <= 950,
				$"{Path.GetFileName(filePath)} grew to {lineCount} lines (keep modular partial files <= 950 lines).");
		}

		// Ensure XAML code-behind files no longer embed entire ViewModels inline.
		string postsCodeBehind = File.ReadAllText(Path.Combine(viewsDir, "PostsView.xaml.cs"));
		Assert.DoesNotContain("class PostsViewModel", postsCodeBehind, StringComparison.Ordinal);

		string detailCodeBehind = File.ReadAllText(Path.Combine(viewsDir, "PostDetailView.xaml.cs"));
		Assert.DoesNotContain("class PostDetailViewModel", detailCodeBehind, StringComparison.Ordinal);

		// Verify compiled types preserve exact namespaces for XAML local: bindings and IoC registration.
		Assert.Equal("YiffBrowser.E621.Views", typeof(PostsView).Namespace);
		Assert.Equal("YiffBrowser.E621.Views", typeof(PostsViewModel).Namespace);
		Assert.Equal("YiffBrowser.E621.Views", typeof(PostDetailView).Namespace);
		Assert.Equal("YiffBrowser.E621.Views", typeof(PostDetailViewModel).Namespace);
		Assert.Equal("YiffBrowser.E621.Views.Subs", typeof(VideoDisplayer).Namespace);
	}
}
