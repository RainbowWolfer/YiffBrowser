using FlyleafLib;

namespace YiffBrowser.BaseFramework;

public static class FlyleafEngine {
	private static readonly object Gate = new();
	private static bool started;

	public static void EnsureStarted() {
		lock (Gate) {
			if (started) {
				return;
			}

			started = true;
			Engine.Start(new EngineConfig() {
#if DEBUG
				LogOutput = ":debug",
				LogLevel = LogLevel.Debug,
				FFmpegLogLevel = Flyleaf.FFmpeg.LogLevel.Warning,
#endif

				PluginsPath = ":Plugins",
				FFmpegPath = ":FFmpeg",

				UIRefresh = true,
				UIRefreshInterval = 100
			});
		}
	}
}
