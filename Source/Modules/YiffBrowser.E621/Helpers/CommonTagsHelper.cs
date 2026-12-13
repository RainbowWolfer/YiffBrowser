using DevExpress.Mvvm;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Helpers;

public sealed class CommonTagItem(string name, E621TagCategory category) : BindableBase {
	public string Name { get; } = name;
	public E621TagCategory Category { get; } = category;
	public string CategoryLabel => E621Tag.GetCategory(Category);

	public bool IsSelected {
		get => GetProperty(() => IsSelected);
		set => SetProperty(() => IsSelected, value);
	}
}

public static class CommonTagsHelper {
	private static readonly E621TagCategory[] CategoryOrder = [
		E621TagCategory.Artists,
		E621TagCategory.Director,
		E621TagCategory.Contributor,
		E621TagCategory.Copyrights,
		E621TagCategory.Franchise,
		E621TagCategory.Characters,
		E621TagCategory.Species,
		E621TagCategory.General,
		E621TagCategory.Lore,
		E621TagCategory.Meta,
		E621TagCategory.Invalid,
	];

	public static List<CommonTagItem> ComputeCommonTags(IEnumerable<E621Post> posts) {
		List<E621Post> postList = posts.Where(p => p?.Tags != null).ToList();
		if (postList.Count == 0) {
			return [];
		}

		Dictionary<string, E621TagCategory> categoryMap = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string>? intersection = null;

		foreach (E621Post post in postList) {
			HashSet<string> current = CollectCategorizedTags(post.Tags!, categoryMap);
			if (intersection is null) {
				intersection = current;
			} else {
				intersection.IntersectWith(current);
			}

			if (intersection.Count == 0) {
				return [];
			}
		}

		if (intersection is null || intersection.Count == 0) {
			return [];
		}

		Dictionary<E621TagCategory, int> rank = [];
		for (int i = 0; i < CategoryOrder.Length; i++) {
			rank[CategoryOrder[i]] = i;
		}

		return intersection
			.Select(tag => {
				E621TagCategory cat = categoryMap.TryGetValue(tag, out E621TagCategory found) ? found : E621TagCategory.General;
				return new CommonTagItem(tag, cat);
			})
			.OrderBy(item => rank.TryGetValue(item.Category, out int r) ? r : int.MaxValue)
			.ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	private static HashSet<string> CollectCategorizedTags(Tags tags, Dictionary<string, E621TagCategory> categoryMap) {
		HashSet<string> set = new(StringComparer.OrdinalIgnoreCase);

		void AddGroup(List<string>? list, E621TagCategory category) {
			if (list == null) {
				return;
			}
			foreach (string raw in list) {
				if (string.IsNullOrWhiteSpace(raw)) {
					continue;
				}
				set.Add(raw);
				categoryMap.TryAdd(raw, category);
			}
		}

		AddGroup(tags.Artist, E621TagCategory.Artists);
		AddGroup(tags.Director, E621TagCategory.Director);
		AddGroup(tags.Contributor, E621TagCategory.Contributor);
		AddGroup(tags.Copyright, E621TagCategory.Copyrights);
		AddGroup(tags.Franchise, E621TagCategory.Franchise);
		AddGroup(tags.Character, E621TagCategory.Characters);
		AddGroup(tags.Species, E621TagCategory.Species);
		AddGroup(tags.General, E621TagCategory.General);
		AddGroup(tags.Lore, E621TagCategory.Lore);
		AddGroup(tags.Meta, E621TagCategory.Meta);
		AddGroup(tags.Invalid, E621TagCategory.Invalid);

		return set;
	}
}
