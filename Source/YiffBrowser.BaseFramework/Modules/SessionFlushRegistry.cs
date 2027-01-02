namespace YiffBrowser.BaseFramework.Modules;

public static class SessionFlushRegistry {
	private static readonly object SyncLock = new();
	private static readonly List<Action> Callbacks = [];

	public static void Register(Action callback) {
		ArgumentNullException.ThrowIfNull(callback);
		lock (SyncLock) {
			if (!Callbacks.Contains(callback)) {
				Callbacks.Add(callback);
			}
		}
	}

	public static void Unregister(Action callback) {
		ArgumentNullException.ThrowIfNull(callback);
		lock (SyncLock) {
			Callbacks.Remove(callback);
		}
	}

	public static void FlushAll() {
		Action[] snapshot;
		lock (SyncLock) {
			snapshot = [.. Callbacks];
		}

		foreach (Action callback in snapshot) {
			try {
				callback();
			} catch {
				// Best-effort snapshot flush on exit or crash.
			}
		}
	}
}
