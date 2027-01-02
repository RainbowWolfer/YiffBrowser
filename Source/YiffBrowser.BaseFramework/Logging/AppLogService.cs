using RW.Base.WPF.DependencyInjections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Channels;

namespace YiffBrowser.BaseFramework.Logging;

public enum AppLogLevel {
	Debug = 0,
	Info = 1,
	Warn = 2,
	Error = 3,
	Fatal = 4,
}

public interface IAppLog : ISingletonDependency {
	string LogDirectory { get; }

	IAppLog For(string category);
	IAppLog For(Type type);
	IAppLog For<T>();

	void Debug(string message);
	void Debug(string message, params object?[] args);

	void Info(string message);
	void Info(string message, params object?[] args);

	void Warn(string message);
	void Warn(string message, params object?[] args);
	void Warn(Exception exception, string message);
	void Warn(Exception exception, string message, params object?[] args);

	void Error(string message);
	void Error(string message, params object?[] args);
	void Error(Exception exception, string message);
	void Error(Exception exception, string message, params object?[] args);

	void Fatal(string message);
	void Fatal(string message, params object?[] args);
	void Fatal(Exception exception, string message);
	void Fatal(Exception exception, string message, params object?[] args);

	void Flush();
	void Shutdown();
}

/// <summary>
/// Lightweight, zero-dependency asynchronous application logger tailored for YiffBrowser.
/// Writes non-blocking batched lines via a single-reader Channel to daily rolling log files
/// (app.log: 30-day Info..Fatal, error.log: 90-day Error..Fatal), with synchronous flush on Fatal/Shutdown
/// and safe no-op fallback before initialization or in headless unit tests.
/// </summary>
public sealed class AppLogService : IAppLog, INoDependency, IDisposable {
	private const string DefaultCategory = "YiffBrowser";
	private const int AppLogRetentionDays = 30;
	private const int ErrorLogRetentionDays = 90;
	private const long MaxSingleFileBytes = 20L * 1024 * 1024;
	private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

	private static volatile LogSink? activeSink;
	private static readonly CategoryLogger RootInstance = new(DefaultCategory, ownedSink: null);

	/// <summary>
	/// Global logger entry point. Always non-null and safe to call before initialization or in unit tests.
	/// </summary>
	public static IAppLog Instance => RootInstance;

	public static IAppLog Get(string category) => RootInstance.For(category);
	public static IAppLog Get(Type type) => RootInstance.For(type);
	public static IAppLog Get<T>() => RootInstance.For<T>();

	private readonly LogSink sink;
	private readonly CategoryLogger rootLogger;

	public string LogDirectory => sink.LogDirectory;

	public AppLogService(AppFolderConfig appFolderConfig)
		: this(appFolderConfig.LoggingFolder, registerAsGlobal: true) { }

	internal AppLogService(string logDirectory, bool registerAsGlobal) {
		ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);
		sink = new LogSink(logDirectory);
		rootLogger = new CategoryLogger(DefaultCategory, ownedSink: registerAsGlobal ? null : sink);
		if (registerAsGlobal) {
			activeSink = sink;
		}
	}

	public IAppLog For(string category) => rootLogger.For(category);
	public IAppLog For(Type type) => rootLogger.For(type);
	public IAppLog For<T>() => rootLogger.For<T>();

	public void Debug(string message) => rootLogger.Debug(message);
	public void Debug(string message, params object?[] args) => rootLogger.Debug(message, args);

	public void Info(string message) => rootLogger.Info(message);
	public void Info(string message, params object?[] args) => rootLogger.Info(message, args);

	public void Warn(string message) => rootLogger.Warn(message);
	public void Warn(string message, params object?[] args) => rootLogger.Warn(message, args);
	public void Warn(Exception exception, string message) => rootLogger.Warn(exception, message);
	public void Warn(Exception exception, string message, params object?[] args) => rootLogger.Warn(exception, message, args);

	public void Error(string message) => rootLogger.Error(message);
	public void Error(string message, params object?[] args) => rootLogger.Error(message, args);
	public void Error(Exception exception, string message) => rootLogger.Error(exception, message);
	public void Error(Exception exception, string message, params object?[] args) => rootLogger.Error(exception, message, args);

	public void Fatal(string message) => rootLogger.Fatal(message);
	public void Fatal(string message, params object?[] args) => rootLogger.Fatal(message, args);
	public void Fatal(Exception exception, string message) => rootLogger.Fatal(exception, message);
	public void Fatal(Exception exception, string message, params object?[] args) => rootLogger.Fatal(exception, message, args);

	public void Flush() => sink.Flush();

	public void Shutdown() {
		if (ReferenceEquals(activeSink, sink)) {
			activeSink = null;
		}
		sink.Shutdown();
	}

	public void Dispose() => Shutdown();

	/// <summary>
	/// Formats structured templates supporting named placeholders (<c>{Module}</c>, <c>{ElapsedMs:F1}</c>),
	/// positional placeholders (<c>{0}</c>, <c>{1:N0}</c>), and escaped braces (<c>{{</c>, <c>}}</c>).
	/// Never throws on malformed templates or mismatched argument counts.
	/// </summary>
	internal static string FormatMessage(string? template, object?[]? args) {
		if (string.IsNullOrEmpty(template)) {
			return string.Empty;
		}
		if (args is null || args.Length == 0 || !template.Contains('{')) {
			return template;
		}

		StringBuilder sb = new(template.Length + (args.Length * 16));
		int nextSequentialIndex = 0;
		int i = 0;
		int len = template.Length;

		while (i < len) {
			char c = template[i];
			if (c == '{') {
				if (i + 1 < len && template[i + 1] == '{') {
					sb.Append('{');
					i += 2;
					continue;
				}

				int close = template.IndexOf('}', i + 1);
				if (close < 0) {
					sb.Append(template, i, len - i);
					break;
				}

				ReadOnlySpan<char> token = template.AsSpan(i + 1, close - i - 1);
				int colonIdx = token.IndexOf(':');
				ReadOnlySpan<char> namePart = colonIdx >= 0 ? token[..colonIdx] : token;
				ReadOnlySpan<char> formatPart = colonIdx >= 0 ? token[(colonIdx + 1)..] : ReadOnlySpan<char>.Empty;

				if (!namePart.IsEmpty && (namePart[0] == '@' || namePart[0] == '$')) {
					namePart = namePart[1..];
				}

				int argIndex;
				if (!namePart.IsEmpty && int.TryParse(namePart, NumberStyles.None, CultureInfo.InvariantCulture, out int parsedIndex)) {
					argIndex = parsedIndex;
				} else {
					argIndex = nextSequentialIndex++;
				}

				if ((uint)argIndex < (uint)args.Length) {
					AppendFormattedValue(sb, args[argIndex], formatPart);
				} else {
					sb.Append(template, i, close - i + 1);
				}

				i = close + 1;
				continue;
			}

			if (c == '}' && i + 1 < len && template[i + 1] == '}') {
				sb.Append('}');
				i += 2;
				continue;
			}

			sb.Append(c);
			i++;
		}

		return sb.ToString();
	}

	private static void AppendFormattedValue(StringBuilder sb, object? value, ReadOnlySpan<char> format) {
		if (value is null) {
			sb.Append("null");
			return;
		}

		if (!format.IsEmpty && value is IFormattable formattable) {
			try {
				sb.Append(formattable.ToString(format.ToString(), CultureInfo.InvariantCulture));
				return;
			} catch {
			}
		}

		if (value is IFormattable invariantFormattable) {
			sb.Append(invariantFormattable.ToString(null, CultureInfo.InvariantCulture));
			return;
		}

		sb.Append(value);
	}

	private static string NormalizeCategory(string category) {
		if (string.IsNullOrWhiteSpace(category)) {
			return DefaultCategory;
		}
		return category.Trim();
	}

	private static string ShortTypeName(Type type) => type.Name;

	private static string FormatLevelTag(AppLogLevel level) => level switch {
		AppLogLevel.Debug => "DBG",
		AppLogLevel.Info => "INF",
		AppLogLevel.Warn => "WRN",
		AppLogLevel.Error => "ERR",
		AppLogLevel.Fatal => "FTL",
		_ => "INF",
	};

	private sealed class CategoryLogger(string category, LogSink? ownedSink) : IAppLog {
		private readonly string category = NormalizeCategory(category);
		private readonly LogSink? ownedSink = ownedSink;

		private LogSink? CurrentSink => ownedSink ?? activeSink;

		public string LogDirectory => CurrentSink?.LogDirectory ?? string.Empty;

		public IAppLog For(string category) => new CategoryLogger(category, ownedSink);
		public IAppLog For(Type type) => new CategoryLogger(ShortTypeName(type), ownedSink);
		public IAppLog For<T>() => new CategoryLogger(ShortTypeName(typeof(T)), ownedSink);

		public void Debug(string message) => Emit(AppLogLevel.Debug, null, message, null);
		public void Debug(string message, params object?[] args) => Emit(AppLogLevel.Debug, null, message, args);

		public void Info(string message) => Emit(AppLogLevel.Info, null, message, null);
		public void Info(string message, params object?[] args) => Emit(AppLogLevel.Info, null, message, args);

		public void Warn(string message) => Emit(AppLogLevel.Warn, null, message, null);
		public void Warn(string message, params object?[] args) => Emit(AppLogLevel.Warn, null, message, args);
		public void Warn(Exception exception, string message) => Emit(AppLogLevel.Warn, exception, message, null);
		public void Warn(Exception exception, string message, params object?[] args) => Emit(AppLogLevel.Warn, exception, message, args);

		public void Error(string message) => Emit(AppLogLevel.Error, null, message, null);
		public void Error(string message, params object?[] args) => Emit(AppLogLevel.Error, null, message, args);
		public void Error(Exception exception, string message) => Emit(AppLogLevel.Error, exception, message, null);
		public void Error(Exception exception, string message, params object?[] args) => Emit(AppLogLevel.Error, exception, message, args);

		public void Fatal(string message) => Emit(AppLogLevel.Fatal, null, message, null);
		public void Fatal(string message, params object?[] args) => Emit(AppLogLevel.Fatal, null, message, args);
		public void Fatal(Exception exception, string message) => Emit(AppLogLevel.Fatal, exception, message, null);
		public void Fatal(Exception exception, string message, params object?[] args) => Emit(AppLogLevel.Fatal, exception, message, args);

		public void Flush() => CurrentSink?.Flush();

		public void Shutdown() {
			LogSink? target = CurrentSink;
			if (target is null) {
				return;
			}
			if (ReferenceEquals(activeSink, target)) {
				activeSink = null;
			}
			target.Shutdown();
		}

		private void Emit(AppLogLevel level, Exception? exception, string message, object?[]? args) {
			LogSink? sink = CurrentSink;
			bool attached = Debugger.IsAttached;

			// Debug level is only emitted when a debugger is attached (zero disk spam in normal runs).
			if (level == AppLogLevel.Debug && !attached) {
				return;
			}

			if (sink is null && !attached) {
				return;
			}

			DateTime now = DateTime.Now;
			string formatted = FormatMessage(message, args);

			if (attached) {
				string line = FormatLine(now, level, category, formatted, exception);
				Debugger.Log((int)level, category, line + Environment.NewLine);
			}

			if (sink is not null && level >= AppLogLevel.Info) {
				sink.Enqueue(new LogEntry(now, level, category, formatted, exception));
				if (level == AppLogLevel.Fatal) {
					sink.Flush();
				}
			}
		}
	}

	private static string FormatLine(DateTime timestamp, AppLogLevel level, string category, string message, Exception? exception) {
		string header = string.Create(
			CultureInfo.InvariantCulture,
			$"{timestamp:yyyy-MM-dd HH:mm:ss.fff} [{FormatLevelTag(level)}] [{category}] {message}");

		if (exception is null) {
			return header;
		}

		return $"{header}{Environment.NewLine}{exception}";
	}

	private readonly record struct LogEntry(
		DateTime Timestamp,
		AppLogLevel Level,
		string Category,
		string Message,
		Exception? Exception);

	private readonly record struct QueueItem(LogEntry Entry, ManualResetEventSlim? FlushSignal);

	private sealed class LogSink {
		private readonly Channel<QueueItem> channel;
		private readonly Task writerTask;
		private readonly RollingFileChannel appLog;
		private readonly RollingFileChannel errorLog;
		private volatile bool isShutDown;

		public string LogDirectory { get; }

		public LogSink(string directory) {
			LogDirectory = directory;
			Directory.CreateDirectory(directory);

			appLog = new RollingFileChannel(directory, "app", AppLogRetentionDays);
			errorLog = new RollingFileChannel(directory, "error", ErrorLogRetentionDays);

			channel = Channel.CreateUnbounded<QueueItem>(new UnboundedChannelOptions {
				SingleReader = true,
				SingleWriter = false,
				AllowSynchronousContinuations = false,
			});

			writerTask = Task.Run(WriterLoopAsync);
		}

		public void Enqueue(LogEntry entry) {
			if (isShutDown) {
				return;
			}
			_ = channel.Writer.TryWrite(new QueueItem(entry, null));
		}

		public void Flush() {
			if (isShutDown) {
				return;
			}

			using ManualResetEventSlim signal = new(initialState: false);
			if (channel.Writer.TryWrite(new QueueItem(default, signal))) {
				_ = signal.Wait(TimeSpan.FromSeconds(2));
			}
		}

		public void Shutdown() {
			if (isShutDown) {
				return;
			}
			isShutDown = true;

			channel.Writer.TryComplete();
			try {
				_ = writerTask.Wait(TimeSpan.FromSeconds(2));
			} catch {
			}
			appLog.Close();
			errorLog.Close();
		}

		private async Task WriterLoopAsync() {
			try {
				while (await channel.Reader.WaitToReadAsync().ConfigureAwait(false)) {
					bool wroteApp = false;
					bool wroteError = false;

					while (channel.Reader.TryRead(out QueueItem item)) {
						if (item.FlushSignal is { } signal) {
							if (wroteApp) {
								appLog.Flush();
								wroteApp = false;
							}
							if (wroteError) {
								errorLog.Flush();
								wroteError = false;
							}
							try {
								signal.Set();
							} catch (ObjectDisposedException) {
							}
							continue;
						}

						LogEntry entry = item.Entry;
						string line = FormatLine(entry.Timestamp, entry.Level, entry.Category, entry.Message, entry.Exception);
						DateOnly entryDate = DateOnly.FromDateTime(entry.Timestamp);

						appLog.WriteLine(entryDate, line);
						wroteApp = true;

						if (entry.Level >= AppLogLevel.Error) {
							errorLog.WriteLine(entryDate, line);
							wroteError = true;
						}
					}

					if (wroteApp) {
						appLog.Flush();
					}
					if (wroteError) {
						errorLog.Flush();
					}
				}
			} catch {
			} finally {
				appLog.Close();
				errorLog.Close();
			}
		}
	}

	private sealed class RollingFileChannel {
		private readonly string directory;
		private readonly string baseName;
		private readonly int retentionDays;
		private readonly string activeFilePath;

		private StreamWriter? writer;
		private DateOnly activeDate;
		private bool initialized;

		public RollingFileChannel(string directory, string baseName, int retentionDays) {
			this.directory = directory;
			this.baseName = baseName;
			this.retentionDays = retentionDays;
			activeFilePath = Path.Combine(directory, $"{baseName}.log");
		}

		public void WriteLine(DateOnly entryDate, string line) {
			try {
				EnsureOpen(entryDate);
				if (writer is null) {
					return;
				}

				writer.WriteLine(line);

				if (writer.BaseStream.Length >= MaxSingleFileBytes) {
					writer.Flush();
					Close();
					ArchiveActiveFile(entryDate);
					OpenWriter(entryDate);
				}
			} catch {
				Close();
			}
		}

		public void Flush() {
			try {
				writer?.Flush();
			} catch {
			}
		}

		public void Close() {
			if (writer is null) {
				return;
			}
			try {
				writer.Flush();
				writer.Dispose();
			} catch {
			} finally {
				writer = null;
			}
		}

		private void EnsureOpen(DateOnly today) {
			if (!initialized) {
				initialized = true;
				RolloverStaleStartupFile(today);
				PruneExpiredArchives(today);
			}

			if (writer is not null && activeDate == today) {
				return;
			}

			if (writer is not null && activeDate != today) {
				Close();
				ArchiveActiveFile(activeDate);
				PruneExpiredArchives(today);
			}

			OpenWriter(today);
		}

		private void RolloverStaleStartupFile(DateOnly today) {
			try {
				if (!File.Exists(activeFilePath)) {
					return;
				}
				DateOnly fileDate = DateOnly.FromDateTime(File.GetLastWriteTime(activeFilePath));
				if (fileDate < today) {
					ArchiveActiveFile(fileDate);
				}
			} catch {
			}
		}

		private void OpenWriter(DateOnly date) {
			Directory.CreateDirectory(directory);
			FileStream stream = new(activeFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, bufferSize: 4096);
			writer = new StreamWriter(stream, Utf8NoBom) { AutoFlush = false };
			activeDate = date;
		}

		private void ArchiveActiveFile(DateOnly archiveDate) {
			try {
				if (!File.Exists(activeFilePath)) {
					return;
				}

				string dateStamp = archiveDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
				string targetPath = Path.Combine(directory, $"{baseName}_{dateStamp}.log");
				if (!File.Exists(targetPath)) {
					File.Move(activeFilePath, targetPath);
					return;
				}

				for (int seq = 1; seq <= 99; seq++) {
					string indexed = Path.Combine(directory, $"{baseName}_{dateStamp}_{seq}.log");
					if (!File.Exists(indexed)) {
						File.Move(activeFilePath, indexed);
						return;
					}
				}
			} catch {
			}
		}

		private void PruneExpiredArchives(DateOnly today) {
			try {
				if (!Directory.Exists(directory)) {
					return;
				}

				DateOnly cutoff = today.AddDays(-retentionDays);
				string prefix = $"{baseName}_";
				foreach (string file in Directory.EnumerateFiles(directory, $"{prefix}*.log", SearchOption.TopDirectoryOnly)) {
					string fileName = Path.GetFileNameWithoutExtension(file);
					if (fileName.Length < prefix.Length + 8) {
						continue;
					}

					ReadOnlySpan<char> stampSpan = fileName.AsSpan(prefix.Length, 8);
					if (DateOnly.TryParseExact(stampSpan, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly archiveDate)
						&& archiveDate < cutoff) {
						try {
							File.Delete(file);
						} catch {
						}
					}
				}
			} catch {
			}
		}
	}
}
