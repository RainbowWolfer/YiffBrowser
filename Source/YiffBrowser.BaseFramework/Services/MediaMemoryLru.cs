namespace YiffBrowser.BaseFramework.Services;

/// <summary>
/// Size-aware LRU of decoded media keys. Callers drop the actual bitmaps after
/// <see cref="ChooseEvictions"/>; this type only tracks sizes and recency.
/// </summary>
public sealed class MediaMemoryLru {
	private readonly Dictionary<string, Slot> slots = [];
	private readonly Lock gate = new();
	private readonly Func<long> clock;

	public MediaMemoryLru(long maxBytes, Func<long>? clock = null) {
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
		MaxBytes = maxBytes;
		this.clock = clock ?? (() => Environment.TickCount64);
	}

	public long MaxBytes { get; }

	public long CurrentBytes {
		get {
			lock (gate) {
				return SumBytes();
			}
		}
	}

	public int Count {
		get {
			lock (gate) {
				return slots.Count;
			}
		}
	}

	public void Upsert(string key, long bytes) {
		ArgumentException.ThrowIfNullOrEmpty(key);
		lock (gate) {
			long now = clock();
			if (slots.TryGetValue(key, out Slot? existing)) {
				existing.Bytes = Math.Max(0, bytes);
				existing.LastAccess = now;
			} else {
				slots[key] = new Slot {
					Bytes = Math.Max(0, bytes),
					LastAccess = now,
				};
			}
		}
	}

	public void Touch(string key) {
		if (key.Length == 0) {
			return;
		}

		lock (gate) {
			if (slots.TryGetValue(key, out Slot? existing)) {
				existing.LastAccess = clock();
			}
		}
	}

	public void Remove(string key) {
		lock (gate) {
			slots.Remove(key);
		}
	}

	public void Clear() {
		lock (gate) {
			slots.Clear();
		}
	}

	/// <summary>
	/// Oldest keys first, skipping those <paramref name="canEvict"/> rejects.
	/// Does not mutate the table; the caller drops payloads then <see cref="Remove"/>.
	/// </summary>
	public List<string> ChooseEvictions(Func<string, bool> canEvict) {
		ArgumentNullException.ThrowIfNull(canEvict);
		lock (gate) {
			long total = SumBytes();
			if (total <= MaxBytes) {
				return [];
			}

			List<string> result = [];
			foreach (KeyValuePair<string, Slot> pair in slots.OrderBy(static p => p.Value.LastAccess)) {
				if (total <= MaxBytes) {
					break;
				}

				if (pair.Value.Bytes <= 0 || !canEvict(pair.Key)) {
					continue;
				}

				result.Add(pair.Key);
				total -= pair.Value.Bytes;
			}

			return result;
		}
	}

	private long SumBytes() {
		long total = 0;
		foreach (Slot slot in slots.Values) {
			total += slot.Bytes;
		}

		return total;
	}

	private sealed class Slot {
		public long Bytes;
		public long LastAccess;
	}
}
