using FlyleafLib.MediaPlayer;

namespace YiffBrowser.BaseFramework.Helpers;

public static class PlayerHelper {

	public static void TogglePlayPauseEx(this Player player) {
		if (player.Status is Status.Playing) {
			player.Pause();
		} else if (player.Status is Status.Ended) {
			player.ReplayFromEdge();
		} else {
			player.Play();
		}
	}

	/// <summary>
	/// Restarts an ended player from the start (or end when reversing). Flyleaf's
	/// <see cref="Player.Play"/> ignores calls while <see cref="Status.Ended"/>, and
	/// <see cref="Player.Seek(int, bool)"/> clears <see cref="Status.Ended"/> asynchronously,
	/// so <see cref="Player.Play"/> must wait for <see cref="Player.SeekResultCompleted"/>.
	/// </summary>
	public static void ReplayFromEdge(this Player player) {
		if (player.IsDisposed || !player.CanPlay) {
			return;
		}

		void OnSeekResultCompleted(object? sender, FlyleafSeekResult result) {
			player.SeekResultCompleted -= OnSeekResultCompleted;
			if (!result.Cancelled && result.Milliseconds >= 0 && !player.IsDisposed && player.CanPlay) {
				player.Play();
			}
		}

		player.SeekResultCompleted += OnSeekResultCompleted;
		int targetMs = player.ReversePlayback
			? (int)Math.Min(int.MaxValue, Math.Max(0, player.Duration / TimeSpan.TicksPerMillisecond))
			: 0;
		player.Seek(targetMs, forward: false);
	}

}
