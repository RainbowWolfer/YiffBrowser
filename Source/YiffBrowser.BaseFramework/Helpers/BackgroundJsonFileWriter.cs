using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace YiffBrowser.BaseFramework.Helpers;

/// <summary>
/// Coalesces and writes serialized JSON payloads to disk atomically on a background worker,
/// while guaranteeing strict ordering with synchronous shutdown flushes.
/// </summary>
public static class BackgroundJsonFileWriter {
	private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
	private static readonly ConcurrentDictionary<string, PathWriteState> States = new(StringComparer.OrdinalIgnoreCase);

	private sealed class PathWriteState(string fullPath) {
		public string FullPath { get; } = fullPath;
		public Lock QueueLock { get; } = new();
		public SemaphoreSlim IoGate { get; } = new(1, 1);
		public string? PendingContent;
		public bool WorkerRunning;
		public TaskCompletionSource<bool>? IdleTcs;
	}

	private static PathWriteState GetState(string filePath) {
		string fullPath = Path.GetFullPath(filePath);
		return States.GetOrAdd(fullPath, static path => new PathWriteState(path));
	}

	/// <summary>
	/// Enqueues an atomic write on the thread pool. Repeated calls for the same path
	/// before the previous write finishes are coalesced so only the latest snapshot is written.
	/// </summary>
	public static void EnqueueWrite(string filePath, string content) {
		if (string.IsNullOrWhiteSpace(filePath) || content == null) {
			return;
		}

		PathWriteState state = GetState(filePath);
		bool shouldStartWorker;
		lock (state.QueueLock) {
			state.PendingContent = content;
			if (!state.WorkerRunning) {
				state.WorkerRunning = true;
				state.IdleTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
				shouldStartWorker = true;
			} else {
				shouldStartWorker = false;
			}
		}

		if (shouldStartWorker) {
			_ = Task.Run(() => DrainLoop(state));
		}
	}

	/// <summary>
	/// Discards any older queued snapshot for <paramref name="filePath"/>, waits for any in-flight
	/// background write to complete, and writes <paramref name="content"/> atomically on the calling thread.
	/// </summary>
	public static void WriteSynchronously(string filePath, string content) {
		if (string.IsNullOrWhiteSpace(filePath) || content == null) {
			return;
		}

		PathWriteState state = GetState(filePath);
		lock (state.QueueLock) {
			state.PendingContent = null;
		}

		state.IoGate.Wait();
		try {
			WriteAtomic(state.FullPath, content);
		} finally {
			state.IoGate.Release();
		}
	}

	/// <summary>Waits until all queued background writes for <paramref name="filePath"/> have finished.</summary>
	public static Task WaitForIdleAsync(string filePath, CancellationToken cancellationToken = default) {
		if (string.IsNullOrWhiteSpace(filePath)) {
			return Task.CompletedTask;
		}

		string fullPath = Path.GetFullPath(filePath);
		if (!States.TryGetValue(fullPath, out PathWriteState? state)) {
			return Task.CompletedTask;
		}

		Task? waitTask;
		lock (state.QueueLock) {
			waitTask = state.WorkerRunning ? state.IdleTcs?.Task : null;
		}

		return waitTask == null ? Task.CompletedTask : waitTask.WaitAsync(cancellationToken);
	}

	private static void DrainLoop(PathWriteState state) {
		while (true) {
			string? nextContent;
			lock (state.QueueLock) {
				nextContent = state.PendingContent;
				state.PendingContent = null;
				if (nextContent == null) {
					state.WorkerRunning = false;
					state.IdleTcs?.TrySetResult(true);
					return;
				}
			}

			state.IoGate.Wait();
			try {
				WriteAtomic(state.FullPath, nextContent);
			} catch {
				// Best-effort background persistence; ignore transient IO failures.
			} finally {
				state.IoGate.Release();
			}
		}
	}

	private static void WriteAtomic(string fullPath, string content) {
		string? directory = Path.GetDirectoryName(fullPath);
		if (!string.IsNullOrWhiteSpace(directory)) {
			Directory.CreateDirectory(directory);
		}

		string tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
		try {
			File.WriteAllText(tempPath, content, Utf8NoBom);
			File.Move(tempPath, fullPath, overwrite: true);
		} catch {
			try {
				if (File.Exists(tempPath)) {
					File.Delete(tempPath);
				}
			} catch {
				// Ignore cleanup failures.
			}
			throw;
		}
	}
}
