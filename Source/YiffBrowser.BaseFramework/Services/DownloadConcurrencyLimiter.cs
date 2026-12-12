namespace YiffBrowser.BaseFramework.Services;

/// <summary>Bounded download slots whose limit can change while items are queued.</summary>
internal sealed class DownloadConcurrencyLimiter(int limit, int absoluteMax = 10) {
	private readonly object sync = new();
	private readonly LinkedList<TaskCompletionSource> waiters = [];
	private readonly int absoluteMax = Math.Max(1, absoluteMax);
	private int limit = Math.Clamp(limit, 1, Math.Max(1, absoluteMax));
	private int occupied;

	public void SetLimit(int value) {
		lock (sync) {
			limit = Math.Clamp(value, 1, absoluteMax);
			ReleaseWaiters();
		}
	}

	public async Task WaitAsync(CancellationToken token) {
		TaskCompletionSource? waiter = null;
		lock (sync) {
			if (occupied < limit) {
				occupied++;
				return;
			}

			waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			waiters.AddLast(waiter);
		}

		using (token.Register(() => CancelWaiter(waiter))) {
			await waiter.Task.ConfigureAwait(false);
		}
	}

	public void Release() {
		lock (sync) {
			if (occupied > 0) {
				occupied--;
			}

			ReleaseWaiters();
		}
	}

	private void CancelWaiter(TaskCompletionSource waiter) {
		lock (sync) {
			waiters.Remove(waiter);
		}

		waiter.TrySetCanceled();
	}

	private void ReleaseWaiters() {
		while (occupied < limit && waiters.First != null) {
			TaskCompletionSource next = waiters.First.Value;
			waiters.RemoveFirst();
			if (next.TrySetResult()) {
				occupied++;
			}
		}
	}
}
