using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using RW.Base.WPF.Extensions;
using RW.Common.Helpers;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

public class E621API(ModuleType moduleType) {

	public static int DefaultPageLimit { get; } = AppSettingsModel.DefaultPostsPerPage;

	public const int MaxPageLimit = AppSettingsModel.MaxPostsPerPage;

	/// <summary>e621 numbered pagination only goes this far.</summary>
	public const int MaxNumberedPages = 750;

	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(E621API));

	private static readonly System.Collections.Concurrent.ConcurrentDictionary<ModuleType, E621API> Apis = new();

	public static E621API GetAPI(ModuleType moduleType) => Apis.GetOrAdd(moduleType, static type => new E621API(type));

	public static string GetHost(ModuleType moduleType) => moduleType switch {
		ModuleType.E621 => "e621.net",
		ModuleType.E6AI => "e6ai.net",
		ModuleType.E926 => "e926.net",
		ModuleType.Floofgens => "floofgens.net",
		ModuleType.BlepArt => "blep.art",
		_ => throw new NotSupportedException(),
	};

	/// <summary>
	/// Host used for JSON API requests. e926.net shares the exact same database and accounts as e621.net
	/// (SFW-only view), while e926.net currently gates JSON routes behind a Cloudflare HTML challenge;
	/// querying e621.net with an enforced <c>rating:s</c> filter preserves SFW behavior cleanly.
	/// </summary>
	public static string GetApiHost(ModuleType moduleType) => moduleType switch {
		ModuleType.E621 => "e621.net",
		ModuleType.E926 => "e621.net",
		ModuleType.E6AI => "e6ai.net",
		ModuleType.Floofgens => "floofgens.net",
		ModuleType.BlepArt => "blep.art",
		_ => throw new NotSupportedException(),
	};

	private static IE621ProfileService? ResolveProfileService() =>
		IoC.Container != null ? IoC.GetService<IE621ProfileService>() : null;

	public ModuleType ModuleType { get; } = moduleType;

	public string GetHost() => GetHost(ModuleType);

	public string GetApiHost() => GetApiHost(ModuleType);

	#region API

	public async Task<HttpResult<string>> ReadURLAsync(string url, string username, string api, CancellationToken? token = null) => await NetCode.ReadURLAsync(url, username, api, token);

	public async Task<HttpResult<string>> ReadURLAsync(string url, CancellationToken? token = null) {
		(string? username, string? apiKey) = ResolveProfileService()?.GetUser(ModuleType) ?? (null, null);
		return await NetCode.ReadURLAsync(url, username, apiKey, token);
	}

	public async Task<HttpResult<string>> PutRequestAsync(string url, KeyValuePair<string, string> pair, CancellationToken? token = null) {
		(string? username, string? apiKey) = ResolveProfileService()?.GetUser(ModuleType) ?? (null, null);
		return await NetCode.PutRequestAsync(url, pair, username, apiKey, token);
	}

	public async Task<HttpResult<string>> PostRequestAsync(string url, List<KeyValuePair<string, string>> pairs, CancellationToken? token = null) {
		(string? username, string? apiKey) = ResolveProfileService()?.GetUser(ModuleType) ?? (null, null);
		return await NetCode.PostRequestAsync(url, pairs, username, apiKey, token);
	}

	public async Task<HttpResult<string>> DeleteRequestAsync(string url, CancellationToken? token = null) {
		(string? username, string? apiKey) = ResolveProfileService()?.GetUser(ModuleType) ?? (null, null);
		return await NetCode.DeleteRequestAsync(url, username, apiKey, token);
	}


	#endregion


	#region Posts
	public async ValueTask<E621Post[]> GetPostsByTagsAsync(E621PostParameters parameters, CancellationToken? token = null) {
		int limit = Math.Clamp(parameters.PageLimit <= 0 ? DefaultPageLimit : parameters.PageLimit, AppSettingsModel.MinPostsPerPage, MaxPageLimit);
		CursorPaginationDirection cursorDirection = ClassifyCursorPagination(parameters.Tags);
		bool usingCursor = cursorDirection != CursorPaginationDirection.Unsupported && IsValidPageCursor(parameters.PageCursor);
		string pageParam = FormatPageQueryValue(parameters.Page, usingCursor ? parameters.PageCursor : null);
		string url = $"https://{GetApiHost()}/posts.json?page={pageParam}&limit={limit}&mode=extended";

		string tags = BuildSearchTags(ModuleType, parameters.Tags);
		if (tags.Length > 0) {
			url += $"&tags={Uri.EscapeDataString(tags)}";
		}

		HttpResult<string> result = await ReadURLAsync(url, token: token);
		result.EnsureSuccess();
		E621Post[] posts = E621PostJson.ReadMany(result.Content);
		if (usingCursor && posts.Length > 1) {
			if (cursorDirection == CursorPaginationDirection.IdAscending) {
				Array.Sort(posts, static (a, b) => a.ID.CompareTo(b.ID));
			} else if (cursorDirection == CursorPaginationDirection.IdDescending && pageParam.StartsWith('a')) {
				Array.Sort(posts, static (a, b) => b.ID.CompareTo(a.ID));
			}
		}

		parameters.RawFetchedCount = posts.Length;
		parameters.ResolvedNextCursor = BuildNextPageCursor(cursorDirection, posts);
		parameters.ResolvedPreviousCursor = BuildPreviousPageCursor(cursorDirection, posts);

		return ModuleType == ModuleType.E926
			? posts.Where(p => p.Rating == E621Rating.Safe).ToArray()
			: posts;
	}

	public async ValueTask<E621Post?> GetPostAsync(int? postID, CancellationToken? token = null, string? username = null, string? apiKey = null) {
		if (postID == null) {
			return null;
		}
		string url = $"https://{GetApiHost()}/posts/{postID.Value}.json?mode=extended";
		HttpResult<string> result = username.IsNotBlank() && apiKey.IsNotBlank()
			? await ReadURLAsync(url, username, apiKey, token: token)
			: await ReadURLAsync(url, token: token);
		if (result.Result == HttpResultType.Canceled) {
			throw new OperationCanceledException();
		}

		if (result.StatusCode == System.Net.HttpStatusCode.NotFound) {
			return null;
		}

		result.EnsureSuccess();
		E621Post? post = E621PostJson.ReadOne(result.Content);
		if (ModuleType == ModuleType.E926 && post != null && post.Rating != E621Rating.Safe) {
			return null;
		}

		return post;
	}

	/// <summary>
	/// Fetches posts by id list (chunked via id:a,b,c) and returns them in the requested order.
	/// Missing ids are skipped.
	/// </summary>
	public async ValueTask<E621Post[]> GetPostsByIdsAsync(
		IEnumerable<int> ids,
		CancellationToken? token = null,
		bool includeAnyStatus = false,
		IProgress<(int Fetched, int Total)>? progress = null) {
		int[] ordered = ids.Where(id => id > 0).Distinct().ToArray();
		if (ordered.Length == 0) {
			return [];
		}

		const int chunkSize = 75;
		Dictionary<int, E621Post> map = [];
		progress?.Report((0, ordered.Length));

		for (int i = 0; i < ordered.Length; i += chunkSize) {
			token?.ThrowIfCancellationRequested();
			int[] chunk = ordered.Skip(i).Take(chunkSize).ToArray();
			string idTag = "id:" + string.Join(",", chunk);
			string[] tags = includeAnyStatus ? [idTag, "status:any"] : [idTag];
			E621Post[] posts = await GetPostsByTagsAsync(new E621PostParameters {
				Page = 1,
				PageLimit = chunk.Length,
				Tags = tags,
			}, token);

			foreach (E621Post post in posts) {
				map[post.ID] = post;
			}

			progress?.Report((Math.Min(i + chunk.Length, ordered.Length), ordered.Length));
		}

		return ordered.Where(map.ContainsKey).Select(id => map[id]).ToArray();
	}

	/// <summary>
	/// Walks parent chain to root, then BFS children to build the full relationship tree.
	/// </summary>
	public async ValueTask<RelationTreeBuildResult> BuildRelationTreeAsync(int seedPostId, CancellationToken? token = null) {
		Dictionary<int, E621Post?> cache = [];

		async Task<E621Post?> EnsurePost(int id) {
			if (cache.TryGetValue(id, out E621Post? cached)) {
				return cached;
			}
			E621Post? post = await GetPostAsync(id, token);
			cache[id] = post;
			if (post != null) {
				cache[post.ID] = post;
			}
			return post;
		}

		E621Post? seed = await EnsurePost(seedPostId);
		if (seed == null) {
			return new RelationTreeBuildResult(null, [], []);
		}

		E621Post rootPost = seed;
		HashSet<int> parentVisited = [rootPost.ID];
		while (rootPost.Relationships?.ParentId is int parentId and > 0 && parentVisited.Add(parentId)) {
			token?.ThrowIfCancellationRequested();
			E621Post? parent = await EnsurePost(parentId);
			if (parent == null) {
				break;
			}
			rootPost = parent;
		}

		Queue<int> queue = new();
		HashSet<int> visited = [];
		queue.Enqueue(rootPost.ID);
		visited.Add(rootPost.ID);

		while (queue.Count > 0) {
			token?.ThrowIfCancellationRequested();
			int currentId = queue.Dequeue();
			E621Post? current = await EnsurePost(currentId);
			if (current?.Relationships?.Children is not { Count: > 0 } children) {
				continue;
			}

			List<int> missing = [];
			foreach (int? childId in children) {
				if (childId is int cid and > 0 && visited.Add(cid)) {
					if (!cache.ContainsKey(cid)) {
						missing.Add(cid);
					}
					queue.Enqueue(cid);
				}
			}

			if (missing.Count > 0) {
				E621Post[] fetched = await GetPostsByIdsAsync(missing, token, includeAnyStatus: true);
				foreach (E621Post post in fetched) {
					cache[post.ID] = post;
				}
				foreach (int missingId in missing) {
					if (!cache.ContainsKey(missingId)) {
						cache[missingId] = null;
					}
				}
			}
		}

		HashSet<int> treeVisited = [];
		List<E621Post> treeOrdered = [];
		RelationTreeNode BuildNode(E621Post post, int depth) {
			treeVisited.Add(post.ID);
			treeOrdered.Add(post);
			RelationTreeNode node = new() {
				Post = post,
				Depth = depth,
				IsSeed = post.ID == seedPostId,
			};
			IEnumerable<int> childIds = (post.Relationships?.Children ?? [])
				.Where(id => id is int and > 0)
				.Select(id => id!.Value);
			foreach (int childId in childIds) {
				if (treeVisited.Add(childId) && cache.TryGetValue(childId, out E621Post? childPost) && childPost != null) {
					node.Children.Add(BuildNode(childPost, depth + 1));
				}
			}
			return node;
		}

		RelationTreeNode root = BuildNode(rootPost, 0);
		return new RelationTreeBuildResult(root, treeOrdered, treeOrdered);
	}

	#endregion

	#region Tags

	public async ValueTask<E621AutoComplete[]> GetE621AutoCompleteAsync(string tag, CancellationToken? token = null) {
		HttpResult<string> result = await ReadURLAsync($"https://{GetApiHost()}/tags/autocomplete.json?search[name_matches]={Uri.EscapeDataString(tag)}", token: token);
		if (result.Result == HttpResultType.Canceled) {
			throw new OperationCanceledException();
		}

		if (result.Result != HttpResultType.Success) {
			Log.Warn("Tag autocomplete failed: {Failure}", result.DescribeFailure());
			return [];
		}

		return JsonDeserialize<E621AutoComplete[]>(result.Content) ?? [];
	}

	public async ValueTask<E621Tag?> GetE621TagAsync(string tag, CancellationToken? token = null) {
		if (tag.IsBlank()) {
			return null;
		}
		tag = tag.ToLowerInvariant().Trim();
		(ModuleType, string) cacheKey = (ModuleType, tag);

		if (E621Tag.Pool.TryGetValue(cacheKey, out E621Tag? e621Tag)) {
			return e621Tag;
		}

		string url = $"https://{GetApiHost()}/tags.json?search[name_matches]={Uri.EscapeDataString(tag)}";
		HttpResult<string> result = await ReadURLAsync(url, token: token);
		if (result.Result == HttpResultType.Success) {
			E621Tag[] tags = DeserializeArray<E621Tag>(result.Content, "tags");
			E621Tag? exact = tags.FirstOrDefault(x => string.Equals(x.Name, tag, StringComparison.OrdinalIgnoreCase));
			if (exact != null) {
				if (E621Tag.Pool.Count > 4096) {
					E621Tag.Pool.Clear();
				}
				E621Tag.Pool.TryAdd(cacheKey, exact);
			}
			return exact;
		} else {
			return null;
		}
	}

	public async ValueTask<E621Wiki?> GetE621WikiAsync(string tag, CancellationToken? token = null) {
		if (tag.IsBlank()) {
			return null;
		}
		tag = tag.ToLowerInvariant().Trim();

		if (E621Wiki.wikiDictionary.TryGetValue(tag, out string? value)) {
			return new E621Wiki() {
				Body = value
			};
		} else if (tag.StartsWith("fav:")) {
			return new E621Wiki() {
				Body = $"Favorites of \"{tag[4..]}\"",
			};
		}

		(ModuleType, string) cacheKey = (ModuleType, tag);
		if (E621Wiki.Pool.TryGetValue(cacheKey, out E621Wiki? e621Wiki)) {
			return e621Wiki;
		}

		string url = $"https://{GetApiHost()}/wiki_pages.json?search[title]={Uri.EscapeDataString(tag)}";
		HttpResult<string> result = await ReadURLAsync(url, token: token);
		if (result.Result == HttpResultType.Success) {
			E621Wiki[] wikis = DeserializeArray<E621Wiki>(result.Content, "wiki_pages");
			E621Wiki? wiki = wikis.FirstOrDefault(x => string.Equals(x.Title, tag, StringComparison.OrdinalIgnoreCase))
				?? wikis.FirstOrDefault()
				?? new E621Wiki();
			if (E621Wiki.Pool.Count > 2048) {
				E621Wiki.Pool.Clear();
			}
			E621Wiki.Pool.TryAdd(cacheKey, wiki);
			return wiki;
		} else {
			return null;
		}
	}

	public async ValueTask<bool> UploadBlacklistTags(string username, string[] tags) {
		HttpResult<string> result = await PutRequestAsync(
			$"https://{GetApiHost()}/users/{Uri.EscapeDataString(username)}.json",
			new KeyValuePair<string, string>("user[blacklisted_tags]", string.Join("\n", tags))
		);
		return result.Result == HttpResultType.Success;
	}

	public async ValueTask<bool> UploadFavoriteTags(string username, string[] tags) {
		HttpResult<string> result = await PutRequestAsync(
			$"https://{GetApiHost()}/users/{Uri.EscapeDataString(username)}.json",
			new KeyValuePair<string, string>("user[favorite_tags]", string.Join(" ", tags))
		);
		return result.Result == HttpResultType.Success;
	}

	/// <summary>
	/// Looks up an active tag alias on the server (e.g. when a subscribed tag was renamed/merged).
	/// Returns the active consequent tag name if found; otherwise null.
	/// </summary>
	public async ValueTask<string?> GetActiveTagAliasAsync(string antecedentTag, CancellationToken? token = null) {
		if (antecedentTag.IsBlank()) {
			return null;
		}

		string normalized = antecedentTag.Trim().ToLowerInvariant();
		string url = $"https://{GetApiHost()}/tag_aliases.json?search[antecedent_name]={Uri.EscapeDataString(normalized)}&search[status]=active";
		HttpResult<string> result = await ReadURLAsync(url, token: token);
		if (result.Result == HttpResultType.Canceled) {
			throw new OperationCanceledException();
		}
		if (result.Result != HttpResultType.Success) {
			return null;
		}

		E621TagAliasRecord[] aliases = DeserializeArray<E621TagAliasRecord>(result.Content, "tag_aliases");
		E621TagAliasRecord? exact = aliases.FirstOrDefault(a =>
			string.Equals(a.AntecedentName, normalized, StringComparison.OrdinalIgnoreCase)
			&& !string.IsNullOrWhiteSpace(a.ConsequentName)
			&& (string.IsNullOrWhiteSpace(a.Status) || string.Equals(a.Status, "active", StringComparison.OrdinalIgnoreCase)));
		return exact?.ConsequentName?.Trim().ToLowerInvariant();
	}

	#endregion

	#region Comments
	public async ValueTask<E621Comment[]> GetCommentsAsync(int postID, int page = 1, int limit = 75, CancellationToken? token = null) {
		string url = $"https://{GetApiHost()}/comments.json?group_by=comment&search[post_id]={postID}&page={Math.Max(1, page)}&limit={Math.Clamp(limit, 1, 320)}";
		HttpResult<string> result = await ReadURLAsync(url, token: token);
		result.EnsureSuccess();
		return DeserializeArray<E621Comment>(result.Content, "comments");
	}

	public async ValueTask<E621Comment?> PostCommentAsync(int postID, string body, CancellationToken? token = null) {
		HttpResult<string> result = await PostRequestAsync($"https://{GetApiHost()}/comments.json", [
			new KeyValuePair<string, string>("comment[post_id]", postID.ToString()),
			new KeyValuePair<string, string>("comment[body]", body),
		], token: token);
		result.EnsureSuccess();
		return JsonDeserialize<E621Comment>(result.Content);
	}

	#endregion

	#region Notes

	public async ValueTask<E621Note[]> GetNotesAsync(int postID, CancellationToken? token = null) {
		string url = $"https://{GetApiHost()}/notes.json?search[post_id]={postID}&limit=320";
		HttpResult<string> result = await ReadURLAsync(url, token: token);
		result.EnsureSuccess();
		return DeserializeArray<E621Note>(result.Content, "notes");
	}

	#endregion


	#region Pool

	public async ValueTask<E621Pool?> GetPoolAsync(string id, CancellationToken? token = null) {
		HttpResult<string> result = await ReadURLAsync($"https://{GetApiHost()}/pools/{Uri.EscapeDataString(id)}.json", token: token);
		result.EnsureSuccess();
		return JsonDeserialize<E621Pool>(result.Content);
	}

	public async ValueTask<(E621Pool? Pool, bool IsNotFound)> TryGetPoolAsync(int poolId, CancellationToken? token = null) {
		if (poolId <= 0) {
			return (null, true);
		}
		HttpResult<string> result = await ReadURLAsync($"https://{GetApiHost()}/pools/{poolId}.json", token: token);
		if (result.Result == HttpResultType.Canceled) {
			throw new OperationCanceledException();
		}
		if (result.StatusCode == System.Net.HttpStatusCode.NotFound) {
			return (null, true);
		}
		result.EnsureSuccess();
		return (JsonDeserialize<E621Pool>(result.Content), false);
	}

	public async ValueTask<E621Pool[]> GetPoolsAsync(string? query, int page, int limit = 25, CancellationToken? token = null) {
		string url = $"https://{GetApiHost()}/pools.json?page={Math.Max(1, page)}&limit={limit}&search[order]=updated_at";
		if (query.IsNotBlank()) {
			url += $"&search[name_matches]={Uri.EscapeDataString(query.Trim())}";
		}

		HttpResult<string> result = await ReadURLAsync(url, token: token);
		result.EnsureSuccess();
		return DeserializeArray<E621Pool>(result.Content, "pools");
	}

	#endregion

	#region Sets

	public static string BuildPostSetsQueryUrl(string apiHost, string? query, int page, int limit = 25, int? creatorId = null) {
		string url = $"https://{apiHost}/post_sets.json?page={Math.Max(1, page)}&limit={limit}";
		if (creatorId is > 0) {
			url += $"&search[creator_id]={creatorId.Value}&search[order]=update";
		}
		if (query.IsNotBlank()) {
			url += $"&search[name]={Uri.EscapeDataString(query.Trim())}";
		}
		return url;
	}

	public static List<KeyValuePair<string, string>> BuildPostSetIdsFormPairs(IEnumerable<int> postIds) {
		List<KeyValuePair<string, string>> pairs = [];
		if (postIds == null) {
			return pairs;
		}
		HashSet<int> seen = [];
		foreach (int id in postIds) {
			if (id > 0 && seen.Add(id)) {
				pairs.Add(new KeyValuePair<string, string>("post_ids[]", id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
			}
		}
		return pairs;
	}

	public async ValueTask<E621PostSet[]> GetPostSetsAsync(string? query, int page, int limit = 25, CancellationToken? token = null, int? creatorId = null) {
		string url = BuildPostSetsQueryUrl(GetApiHost(), query, page, limit, creatorId);
		HttpResult<string> result = await ReadURLAsync(url, token: token);
		result.EnsureSuccess();
		return DeserializeArray<E621PostSet>(result.Content, "post_sets");
	}

	public async ValueTask<E621PostSet?> GetPostSetAsync(int id, CancellationToken? token = null) {
		HttpResult<string> result = await ReadURLAsync($"https://{GetApiHost()}/post_sets/{id}.json", token: token);
		result.EnsureSuccess();
		return JsonDeserialize<E621PostSet>(result.Content);
	}

	public async ValueTask<DataResult<E621PostSet>> AddPostsToSetAsync(int setId, IEnumerable<int> postIds, CancellationToken? token = null) {
		if (setId <= 0) {
			return new DataResult<E621PostSet>(HttpResultType.Error, null);
		}
		List<KeyValuePair<string, string>> pairs = BuildPostSetIdsFormPairs(postIds);
		if (pairs.Count == 0) {
			return new DataResult<E621PostSet>(HttpResultType.Error, null);
		}
		string url = $"https://{GetApiHost()}/post_sets/{setId}/add_posts.json";
		HttpResult<string> result = await PostRequestAsync(url, pairs, token);
		E621PostSet? updated = result.IsSuccess ? JsonDeserialize<E621PostSet>(result.Content) : null;
		return new DataResult<E621PostSet>(result.Result, updated);
	}

	public async ValueTask<DataResult<E621PostSet>> RemovePostsFromSetAsync(int setId, IEnumerable<int> postIds, CancellationToken? token = null) {
		if (setId <= 0) {
			return new DataResult<E621PostSet>(HttpResultType.Error, null);
		}
		List<KeyValuePair<string, string>> pairs = BuildPostSetIdsFormPairs(postIds);
		if (pairs.Count == 0) {
			return new DataResult<E621PostSet>(HttpResultType.Error, null);
		}
		string url = $"https://{GetApiHost()}/post_sets/{setId}/remove_posts.json";
		HttpResult<string> result = await PostRequestAsync(url, pairs, token);
		E621PostSet? updated = result.IsSuccess ? JsonDeserialize<E621PostSet>(result.Content) : null;
		return new DataResult<E621PostSet>(result.Result, updated);
	}

	#endregion

	#region Users

	public async ValueTask<E621User?> GetUserAsync(string username, string apiKey, CancellationToken? token = null) {
		string trimmed = username.Trim();
		string url = $"https://{GetApiHost()}/users.json?search[name_matches]={Uri.EscapeDataString(trimmed)}";
		HttpResult<string> result = await ReadURLAsync(url, trimmed, apiKey, token);
		result.EnsureSuccess();
		E621User[] users = DeserializeArray<E621User>(result.Content, "users");
		return users.FirstOrDefault(u => string.Equals(u.Name, trimmed, StringComparison.OrdinalIgnoreCase));
	}

	public async ValueTask<E621User?> GetUserAsync(int id, CancellationToken? token = null) {
		if (id <= 0) {
			return null;
		}

		return await GetUserDetailAsync(id, token);
	}

	public async ValueTask<E621User?> GetUserDetailAsync(int id, CancellationToken? token = null) {
		if (id <= 0) {
			return null;
		}

		string url = $"https://{GetApiHost()}/users/{id}.json";
		HttpResult<string> result = await ReadURLAsync(url, token: token);
		if (result.Result == HttpResultType.Canceled) {
			throw new OperationCanceledException();
		}

		if (result.StatusCode == System.Net.HttpStatusCode.NotFound) {
			return null;
		}

		result.EnsureSuccess();
		if (string.IsNullOrWhiteSpace(result.Content)) {
			return null;
		}

		try {
			JToken tokenObj = JToken.Parse(result.Content);
			if (tokenObj is not JObject obj) {
				return null;
			}

			JObject target = obj["user"] as JObject ?? obj;
			JsonSerializer serializer = JsonSerializer.Create(new JsonSerializerSettings {
				NullValueHandling = NullValueHandling.Ignore,
				Error = JsonDeserializeErrorHandler,
			});
			return target.ToObject<E621User>(serializer);
		} catch (JsonException ex) {
			Log.Warn(ex, "JSON parse error for user detail #{UserId}", id);
			return null;
		}
	}

	public async ValueTask<E621User[]> GetUsersAsync(IReadOnlyCollection<int> ids, CancellationToken? token = null) {
		if (ids.Count == 0) {
			return [];
		}

		List<E621User> users = [];
		foreach (int[] chunk in ids.Distinct().Chunk(100)) {
			string url = $"https://{GetApiHost()}/users.json?search[id]={string.Join(",", chunk)}&limit={chunk.Length}";
			HttpResult<string> result = await ReadURLAsync(url, token: token);
			result.EnsureSuccess();
			users.AddRange(DeserializeArray<E621User>(result.Content, "users"));
		}
		return [.. users];
	}

	public async ValueTask<HttpResult<string>> PostAddFavoriteAsync(int postID, CancellationToken? token = null) {
		string url = $"https://{GetApiHost()}/favorites.json";
		return await PostRequestAsync(url, [
			new KeyValuePair<string, string>("post_id", postID.ToString())
		], token: token);
	}

	public async ValueTask<HttpResult<string>> PostDeleteFavoriteAsync(int postID, CancellationToken? token = null) {
		string url = $"https://{GetApiHost()}/favorites/{postID}.json";
		return await DeleteRequestAsync(url, token: token);
	}

	public async ValueTask<DataResult<E621Vote>> VotePost(int postID, int score, bool no_unvote, CancellationToken? token = null) {
		HttpResult<string> result = await PostRequestAsync($"https://{GetApiHost()}/posts/{postID}/votes.json", [
			new KeyValuePair<string, string>("score", $"{score}"),
			new KeyValuePair<string, string>("no_unvote", $"{no_unvote}"),
		], token: token);
		return new DataResult<E621Vote>(result.Result, JsonDeserialize<E621Vote>(result.Content));
	}

	// no up and down
	public async ValueTask<DataResult<E621Vote>> VoteComment(int commentID, int score, bool no_unvote, CancellationToken? token = null) {
		HttpResult<string> result = await PostRequestAsync($"https://{GetApiHost()}/comments/{commentID}/votes.json", [
			new KeyValuePair<string, string>("score", $"{score}"),
			new KeyValuePair<string, string>("no_unvote", $"{no_unvote}"),
		], token: token);
		return new DataResult<E621Vote>(result.Result, JsonDeserialize<E621Vote>(result.Content));
	}

	#endregion

	#region Paginator

	/// <summary>
	/// API keys are only accepted on <c>.json</c> routes, so page counts come from
	/// <c>/posts/count.json</c> rather than the HTML listing.
	/// </summary>
	public async ValueTask<E621Paginator?> GetPaginatorAsync(string[] tags, int pageLimit, CancellationToken? token = null) {
		string tag = BuildSearchTags(ModuleType, tags);
		string url = $"https://{GetApiHost()}/posts/count.json?tags={Uri.EscapeDataString(tag)}";
		HttpResult<string> result = await ReadURLAsync(url, token: token);
		result.EnsureSuccess();

		if (string.IsNullOrWhiteSpace(result.Content)) {
			throw new InvalidOperationException("Empty response from /posts/count.json");
		}

		JObject obj = JObject.Parse(result.Content);
		if (obj["count"] is not JToken countToken || !int.TryParse(countToken.ToString(), out int count)) {
			throw new InvalidOperationException("Unexpected /posts/count.json payload (missing count)");
		}

		return new E621Paginator {
			MaxPage = ToMaxPage(count, pageLimit),
			UncappedMaxPage = ToUncappedMaxPage(count, pageLimit),
			IsKnown = true,
			TotalCount = Math.Max(0, count),
		};
	}

	internal static int ToUncappedMaxPage(int count, int pageLimit) {
		if (count <= 0 || pageLimit <= 0) {
			return 0;
		}

		return (int)Math.Ceiling(count / (double)pageLimit);
	}

	internal static int ToMaxPage(int count, int pageLimit) =>
		Math.Min(ToUncappedMaxPage(count, pageLimit), MaxNumberedPages);

	public static CursorPaginationDirection ClassifyCursorPagination(IEnumerable<string>? tags) {
		CursorPaginationDirection direction = CursorPaginationDirection.IdDescending;
		if (tags == null) {
			return direction;
		}

		foreach (string entry in tags) {
			if (string.IsNullOrWhiteSpace(entry)) {
				continue;
			}
			foreach (string rawToken in entry.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
				if (rawToken.StartsWith('-')) {
					continue;
				}
				if (!rawToken.StartsWith("order:", StringComparison.OrdinalIgnoreCase)) {
					continue;
				}

				string orderValue = rawToken[6..];
				if (string.Equals(orderValue, "id_desc", StringComparison.OrdinalIgnoreCase)
					|| string.Equals(orderValue, "new", StringComparison.OrdinalIgnoreCase)) {
					direction = CursorPaginationDirection.IdDescending;
				} else if (string.Equals(orderValue, "id", StringComparison.OrdinalIgnoreCase)
					|| string.Equals(orderValue, "id_asc", StringComparison.OrdinalIgnoreCase)) {
					direction = CursorPaginationDirection.IdAscending;
				} else {
					direction = CursorPaginationDirection.Unsupported;
				}
			}
		}

		return direction;
	}

	public static bool IsValidPageCursor(string? cursor) {
		if (string.IsNullOrWhiteSpace(cursor)) {
			return false;
		}

		ReadOnlySpan<char> trimmed = cursor.AsSpan().Trim();
		if (trimmed.Length is < 2 or > 11) {
			return false;
		}

		char prefix = trimmed[0];
		if (prefix is not ('b' or 'B' or 'a' or 'A')) {
			return false;
		}

		return int.TryParse(trimmed[1..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int id) && id > 0;
	}

	public static string FormatPageQueryValue(int page, string? pageCursor) {
		if (IsValidPageCursor(pageCursor)) {
			return pageCursor!.Trim().ToLowerInvariant();
		}

		int safePage = Math.Clamp(page <= 0 ? 1 : page, 1, MaxNumberedPages);
		return safePage.ToString(System.Globalization.CultureInfo.InvariantCulture);
	}

	public static string? BuildNextPageCursor(CursorPaginationDirection direction, IReadOnlyList<E621Post>? rawPosts) =>
		BuildDirectionalPageCursor(direction, rawPosts, forward: true);

	public static string? BuildPreviousPageCursor(CursorPaginationDirection direction, IReadOnlyList<E621Post>? rawPosts) =>
		BuildDirectionalPageCursor(direction, rawPosts, forward: false);

	private static string? BuildDirectionalPageCursor(CursorPaginationDirection direction, IReadOnlyList<E621Post>? rawPosts, bool forward) {
		if (direction == CursorPaginationDirection.Unsupported || rawPosts == null || rawPosts.Count == 0) {
			return null;
		}

		int minId = int.MaxValue;
		int maxId = 0;
		bool anyValid = false;

		for (int i = 0; i < rawPosts.Count; i++) {
			int id = rawPosts[i]?.ID ?? 0;
			if (id <= 0) {
				continue;
			}
			anyValid = true;
			if (id < minId) {
				minId = id;
			}
			if (id > maxId) {
				maxId = id;
			}
		}

		if (!anyValid) {
			return null;
		}

		return (direction, forward) switch {
			(CursorPaginationDirection.IdDescending, true) => $"b{minId}",
			(CursorPaginationDirection.IdDescending, false) => $"a{maxId}",
			(CursorPaginationDirection.IdAscending, true) => $"a{maxId}",
			(CursorPaginationDirection.IdAscending, false) => $"b{minId}",
			_ => null,
		};
	}

	#endregion


	/// <summary>Space-separated query; callers escape it once, so tags with + &amp; # % survive.</summary>
	internal static string JoinTags(IEnumerable<string>? tags) =>
		tags == null ? string.Empty : string.Join(" ", tags.Select(t => t.Trim()).Where(t => t.Length > 0));

	internal static string BuildSearchTags(ModuleType moduleType, IEnumerable<string>? tags) {
		string joined = JoinTags(tags);
		if (moduleType != ModuleType.E926) {
			return joined;
		}

		string[] tokens = joined.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		bool hasSafeRating = tokens.Any(t =>
			string.Equals(t, "rating:s", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(t, "rating:safe", StringComparison.OrdinalIgnoreCase));
		if (hasSafeRating) {
			return joined;
		}

		return joined.Length == 0 ? "rating:s" : $"{joined} rating:s";
	}

	/// <summary>
	/// Handles both bare JSON arrays and e621ng's object-wrapped empty index responses (e.g. <c>{"comments":[]}</c>).
	/// </summary>
	internal T[] DeserializeArray<T>(string? json, string wrapperPropertyName) {
		if (string.IsNullOrWhiteSpace(json)) {
			return [];
		}

		try {
			JToken token = JToken.Parse(json);
			JArray? array = token as JArray;
			if (array == null && token is JObject obj && obj[wrapperPropertyName] is JArray wrapped) {
				array = wrapped;
			}
			if (array == null) {
				return [];
			}

			JsonSerializer serializer = JsonSerializer.Create(new JsonSerializerSettings {
				NullValueHandling = NullValueHandling.Ignore,
				Error = JsonDeserializeErrorHandler,
			});
			return array.ToObject<T[]>(serializer) ?? [];
		} catch (JsonException ex) {
			Log.Warn(ex, "JSON array parse error for {Wrapper}", wrapperPropertyName);
			return [];
		}
	}

	private T? JsonDeserialize<T>(string? json) {
		if (json is null) {
			return default;
		}
		T? t = JsonConvert.DeserializeObject<T?>(json, new JsonSerializerSettings() {
			NullValueHandling = NullValueHandling.Ignore,
			Error = JsonDeserializeErrorHandler,
		});
		return t;
	}

	private void JsonDeserializeErrorHandler(object? sender, ErrorEventArgs e) {
		Log.Warn(e.ErrorContext.Error, "JSON deserialize error at {Path}", e.ErrorContext.Path);
		e.ErrorContext.Handled = true;
	}
}

public enum CursorPaginationDirection {
	Unsupported = 0,
	IdDescending = 1,
	IdAscending = 2,
}

public class E621PostParameters {
	public int Page { get; set; } = 1;
	public string? PageCursor { get; set; }
	public string[] Tags { get; set; } = [""];
	public int PageLimit { get; set; } = E621API.DefaultPageLimit;

	internal int RawFetchedCount { get; set; }
	internal string? ResolvedNextCursor { get; set; }
	internal string? ResolvedPreviousCursor { get; set; }
}

internal sealed class E621TagAliasRecord {
	[JsonProperty("antecedent_name")]
	public string? AntecedentName { get; set; }

	[JsonProperty("consequent_name")]
	public string? ConsequentName { get; set; }

	[JsonProperty("status")]
	public string? Status { get; set; }
}
