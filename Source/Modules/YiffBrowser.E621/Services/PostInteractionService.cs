using System.Collections.Concurrent;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Services;

internal static class PostInteractionService {
	private static readonly ConcurrentDictionary<string, byte> busy = new(StringComparer.Ordinal);
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(PostInteractionService));

	public static bool IsLoggedIn(ModuleType moduleType) => E621UserService.GetUserService(moduleType).LoggedInUser != null;

	public static async Task<bool> ToggleFavoriteAsync(E621Post post, ModuleType moduleType) {
		if (!IsLoggedIn(moduleType) || !TryLock($"p-fav:{post.ID}")) {
			return false;
		}

		bool previous = post.IsFavorited;
		int previousCount = post.FavCount;
		bool next = !previous;
		ApplyFavorite(post, next);

		try {
			E621API api = E621API.GetAPI(moduleType);
			HttpResult<string> result = next
				? await api.PostAddFavoriteAsync(post.ID)
				: await api.PostDeleteFavoriteAsync(post.ID);
			if (result.Result != HttpResultType.Success) {
				ApplyFavorite(post, previous, previousCount);
				Log.Warn("Favorite failed for post {PostId}: {Reason}", post.ID, result.DescribeFailure());
				return false;
			}

			if (next) {
				SessionStatsService.Instance.RecordFavorited();
			}
			return true;
		} catch (Exception ex) {
			ApplyFavorite(post, previous, previousCount);
			Log.Error(ex, "Favorite threw for post {PostId}", post.ID);
			return false;
		} finally {
			Unlock($"p-fav:{post.ID}");
		}
	}

	public static async Task<bool> VotePostAsync(E621Post post, ModuleType moduleType, int score) {
		if (score is not (1 or -1) || !IsLoggedIn(moduleType) || !TryLock($"p-vote:{post.ID}")) {
			return false;
		}

		int previousVote = post.Vote;
		ScoreSnapshot previousScore = ScoreSnapshot.Capture(post.Score);
		ApplyLocalVote(post, score);

		try {
			DataResult<E621Vote> result = await E621API.GetAPI(moduleType).VotePost(post.ID, score, no_unvote: false);
			if (result.ResultType != HttpResultType.Success || result.Data == null) {
				RestoreVote(post, previousVote, previousScore);
				Log.Warn("Vote failed for post {PostId}", post.ID);
				return false;
			}

			ApplyServerVote(post, result.Data);
			if (result.Data.OurScore != 0) {
				SessionStatsService.Instance.RecordVoted(result.Data.OurScore);
			}
			return true;
		} catch (Exception ex) {
			RestoreVote(post, previousVote, previousScore);
			Log.Error(ex, "Vote threw for post {PostId}", post.ID);
			return false;
		} finally {
			Unlock($"p-vote:{post.ID}");
		}
	}

	public static async Task<E621Vote?> VoteCommentAsync(int commentId, ModuleType moduleType, int requested) {
		if (requested is not (1 or -1) || !IsLoggedIn(moduleType) || !TryLock($"c-vote:{commentId}")) {
			return null;
		}

		try {
			DataResult<E621Vote> result = await E621API.GetAPI(moduleType).VoteComment(commentId, requested, no_unvote: false);
			return result.ResultType == HttpResultType.Success ? result.Data : null;
		} catch {
			return null;
		} finally {
			Unlock($"c-vote:{commentId}");
		}
	}

	internal static void ApplyLocalVote(E621Post post, int requested) {
		post.Score ??= new Score();
		int current = post.Vote;
		int next = current == requested ? 0 : requested;
		AdjustScore(post.Score, current, -1);
		AdjustScore(post.Score, next, 1);
		post.Vote = next;
		post.NotifyInteraction();
	}

	internal static void ApplyServerVote(E621Post post, E621Vote vote) {
		post.Score ??= new Score();
		post.Vote = vote.OurScore;
		post.Score.Up = vote.Up;
		post.Score.Down = vote.Down;
		post.Score.Total = vote.Score;
		post.NotifyInteraction();
	}

	private static void ApplyFavorite(E621Post post, bool favorited, int? count = null) {
		post.IsFavorited = favorited;
		post.FavCount = count ?? Math.Max(0, post.FavCount + (favorited ? 1 : -1));
		post.NotifyInteraction();
	}

	private static void RestoreVote(E621Post post, int vote, ScoreSnapshot snapshot) {
		post.Vote = vote;
		snapshot.Restore(post);
		post.NotifyInteraction();
	}

	private static void AdjustScore(Score score, int vote, int sign) {
		if (vote > 0) {
			score.Up += sign;
			score.Total += sign;
		} else if (vote < 0) {
			score.Down -= sign;
			score.Total -= sign;
		}
	}

	private static bool TryLock(string key) => busy.TryAdd(key, 0);

	private static void Unlock(string key) => busy.TryRemove(key, out _);

	private readonly record struct ScoreSnapshot(int Up, int Down, int Total, bool HadScore) {
		public static ScoreSnapshot Capture(Score? score) => score == null ? new ScoreSnapshot(0, 0, 0, false) : new ScoreSnapshot(score.Up, score.Down, score.Total, true);

		public void Restore(E621Post post) {
			if (!HadScore) {
				post.Score = null;
				return;
			}

			post.Score ??= new Score();
			post.Score.Up = Up;
			post.Score.Down = Down;
			post.Score.Total = Total;
		}
	}
}
