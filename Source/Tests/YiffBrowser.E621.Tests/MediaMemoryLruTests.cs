using Xunit;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.E621.Tests;

public class MediaMemoryLruTests {
	private static MediaMemoryLru Create(long maxBytes) {
		long time = 0;
		return new MediaMemoryLru(maxBytes, () => ++time);
	}

	[Fact]
	public void Under_limit_evicts_nothing() {
		MediaMemoryLru lru = Create(100);
		lru.Upsert("a", 40);
		lru.Upsert("b", 40);

		Assert.Empty(lru.ChooseEvictions(_ => true));
	}

	[Fact]
	public void Over_limit_evicts_oldest_first() {
		MediaMemoryLru lru = Create(50);
		lru.Upsert("old", 40);
		lru.Upsert("new", 40);

		Assert.Equal(["old"], lru.ChooseEvictions(_ => true));
	}

	[Fact]
	public void Touch_keeps_an_item_from_being_oldest() {
		MediaMemoryLru lru = Create(50);
		lru.Upsert("kept", 40);
		lru.Upsert("other", 40);
		lru.Touch("kept");

		Assert.Equal(["other"], lru.ChooseEvictions(_ => true));
	}

	[Fact]
	public void Pinned_items_are_skipped() {
		MediaMemoryLru lru = Create(10);
		lru.Upsert("pinned", 40);
		lru.Upsert("free", 40);

		List<string> evicted = lru.ChooseEvictions(key => key != "pinned");

		Assert.Equal(["free"], evicted);
	}

	[Fact]
	public void Zero_limit_means_unlimited() {
		MediaMemoryLru lru = Create(0);
		lru.Upsert("a", 1_000_000);

		Assert.Empty(lru.ChooseEvictions(_ => true));
	}

	[Fact]
	public void Lowering_the_limit_takes_effect_on_next_choice() {
		MediaMemoryLru lru = Create(100);
		lru.Upsert("old", 40);
		lru.Upsert("new", 40);
		Assert.Empty(lru.ChooseEvictions(_ => true));

		lru.MaxBytes = 50;

		Assert.Equal(["old"], lru.ChooseEvictions(_ => true));
	}

	[Fact]
	public void Remove_drops_bytes_from_the_budget() {
		MediaMemoryLru lru = Create(100);
		lru.Upsert("a", 80);
		lru.Remove("a");

		Assert.Equal(0, lru.CurrentBytes);
		Assert.Empty(lru.ChooseEvictions(_ => true));
	}
}
