using Xunit;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Helpers;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Tests;

public sealed class PageQuickFilterTests {
	private static E621Post MakePost(
		int id,
		string ext = "png",
		int score = 10,
		int favs = 5,
		int width = 1000,
		int height = 1000,
		long size = 500_000,
		E621Rating rating = E621Rating.Safe,
		string[]? general = null,
		string[]? artists = null,
		string? uploader = null
	) => new() {
		ID = id,
		Rating = rating,
		FavCount = favs,
		UploaderName = uploader,
		Score = new Score { Total = score, Up = score },
		File = new Models.E621.File {
			Ext = ext,
			Width = width,
			Height = height,
			Size = size,
			URL = $"https://static1.e621.net/data/{id}.{ext}",
		},
		Tags = new Tags {
			General = general?.ToList() ?? [],
			Artist = artists?.ToList() ?? [],
		},
	};

	[Fact]
	public void Filter_ByMediaDownloadAndHighlighted_CombinesCorrectly() {
		E621Post[] posts = [
			MakePost(1, "png", general: ["wolf"]),
			MakePost(2, "gif", general: ["fox"]),
			MakePost(3, "webm", general: ["wolf"]),
			MakePost(4, "jpg", general: ["dragon"]),
		];
		HashSet<int> downloaded = [1, 3];
		HashSet<int> highlighted = [2, 3];

		List<E621Post> staticOnly = PageQuickFilter.Apply(
			posts, p => p, p => downloaded.Contains(p.ID), p => highlighted.Contains(p.ID),
			PageQuickFilterState.Empty with { MediaFilter = PageMediaFilter.StaticImages });
		Assert.Equal([1, 4], staticOnly.Select(p => p.ID).ToArray());

		List<E621Post> animatedOnly = PageQuickFilter.Apply(
			posts, p => p, p => downloaded.Contains(p.ID), p => highlighted.Contains(p.ID),
			PageQuickFilterState.Empty with { MediaFilter = PageMediaFilter.Animated });
		Assert.Equal([2, 3], animatedOnly.Select(p => p.ID).ToArray());

		List<E621Post> notDownloadedVideos = PageQuickFilter.Apply(
			posts, p => p, p => downloaded.Contains(p.ID), p => highlighted.Contains(p.ID),
			PageQuickFilterState.Empty with {
				MediaFilter = PageMediaFilter.VideosOnly,
				DownloadFilter = PageDownloadFilter.NotDownloaded,
			});
		Assert.Empty(notDownloadedVideos);

		List<E621Post> highlightedNotDownloaded = PageQuickFilter.Apply(
			posts, p => p, p => downloaded.Contains(p.ID), p => highlighted.Contains(p.ID),
			PageQuickFilterState.Empty with {
				DownloadFilter = PageDownloadFilter.NotDownloaded,
				HighlightedOnly = true,
			});
		Assert.Equal([2], highlightedNotDownloaded.Select(p => p.ID).ToArray());
	}

	[Fact]
	public void Filter_QuerySupportsTagsNegationIdAndMetaExpressions() {
		E621Post[] posts = [
			MakePost(101, "png", score: 120, rating: E621Rating.Safe, general: ["red_wolf", "forest"], artists: ["alice"]),
			MakePost(202, "png", score: 40, rating: E621Rating.Safe, general: ["red_wolf", "sketch"], artists: ["bob"]),
			MakePost(303, "webm", score: 250, rating: E621Rating.Explicit, general: ["dragon"], artists: ["alice"]),
		];

		// Substring + negation
		List<E621Post> wolfNoSketch = PageQuickFilter.Apply(
			posts, p => p, _ => false, _ => false,
			PageQuickFilterState.Empty with { Query = "wolf -sketch" });
		Assert.Equal([101], wolfNoSketch.Select(p => p.ID).ToArray());

		// Meta expression + artist match
		List<E621Post> highScoreAlice = PageQuickFilter.Apply(
			posts, p => p, _ => false, _ => false,
			PageQuickFilterState.Empty with { Query = "alice score:>=100 -rating:e" });
		Assert.Equal([101], highScoreAlice.Select(p => p.ID).ToArray());

		// Post ID with leading #
		List<E621Post> byId = PageQuickFilter.Apply(
			posts, p => p, _ => false, _ => false,
			PageQuickFilterState.Empty with { Query = "#202" });
		Assert.Equal([202], byId.Select(p => p.ID).ToArray());
	}

	[Fact]
	public void Sort_OrdersByScoreFavoritesResolutionFileSizeAndNewest() {
		E621Post[] posts = [
			MakePost(10, score: 50, favs: 20, width: 1000, height: 1000, size: 100),
			MakePost(30, score: 200, favs: 10, width: 500, height: 500, size: 500),
			MakePost(20, score: 100, favs: 90, width: 4000, height: 2000, size: 300),
		];

		Assert.Equal([30, 20, 10], PageQuickFilter.Apply(posts, p => p, _ => false, _ => false, PageQuickFilterState.Empty with { Sort = PageQuickSort.ScoreDesc }).Select(p => p.ID).ToArray());
		Assert.Equal([20, 10, 30], PageQuickFilter.Apply(posts, p => p, _ => false, _ => false, PageQuickFilterState.Empty with { Sort = PageQuickSort.FavoritesDesc }).Select(p => p.ID).ToArray());
		Assert.Equal([20, 10, 30], PageQuickFilter.Apply(posts, p => p, _ => false, _ => false, PageQuickFilterState.Empty with { Sort = PageQuickSort.ResolutionDesc }).Select(p => p.ID).ToArray());
		Assert.Equal([30, 20, 10], PageQuickFilter.Apply(posts, p => p, _ => false, _ => false, PageQuickFilterState.Empty with { Sort = PageQuickSort.FileSizeDesc }).Select(p => p.ID).ToArray());
		Assert.Equal([30, 20, 10], PageQuickFilter.Apply(posts, p => p, _ => false, _ => false, PageQuickFilterState.Empty with { Sort = PageQuickSort.NewestFirst }).Select(p => p.ID).ToArray());
	}
}
