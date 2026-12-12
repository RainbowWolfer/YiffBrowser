using NLog;
using NLog.Config;
using NLog.Targets;
using System.IO;
using System.Text;

namespace YiffBrowser.BaseFramework.Logging;

public static class AppLog {
	public const string LayoutText = "${longdate}|${level:uppercase=true}|${logger}|${message}${onexception:${newline}${exception:format=tostring}}";

	public static string? LogDirectory { get; private set; }

	public static Logger For(string name) => LogManager.GetLogger(name);

	public static Logger For(Type type) => LogManager.GetLogger(type.FullName ?? type.Name);

	public static Logger For<T>() => For(typeof(T));

	public static void Initialize(string logDirectory) {
		ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);

		Directory.CreateDirectory(logDirectory);
		LogDirectory = logDirectory;
#pragma warning disable CS0618
		LogManager.LogFactory.SetCandidateConfigFilePaths([]);
#pragma warning restore CS0618
		LogManager.Configuration = CreateConfiguration(logDirectory);
	}

	public static void Shutdown() {
		LogManager.Flush();
		LogManager.Shutdown();
	}

	private static LoggingConfiguration CreateConfiguration(string logDirectory) {
		LoggingConfiguration config = new();
		FileTarget appFile = CreateFileTarget("appFile", Path.Combine(logDirectory, "app.log"), maxArchiveDays: 30);
		FileTarget warnFile = CreateFileTarget("warnFile", Path.Combine(logDirectory, "warn.log"), maxArchiveDays: 30);
		FileTarget errorFile = CreateFileTarget("errorFile", Path.Combine(logDirectory, "error.log"), maxArchiveDays: 90);

		config.AddRule(LogLevel.Info, LogLevel.Fatal, appFile);
		config.AddRule(LogLevel.Warn, LogLevel.Fatal, warnFile);
		config.AddRule(LogLevel.Error, LogLevel.Fatal, errorFile);
		config.AddRule(LogLevel.Info, LogLevel.Fatal, new DebuggerTarget("debugger") {
			Layout = LayoutText,
		});
		return config;
	}

	private static FileTarget CreateFileTarget(string name, string fileName, int maxArchiveDays) {
		return new FileTarget(name) {
			FileName = fileName,
			Layout = LayoutText,
			Encoding = Encoding.UTF8,
			KeepFileOpen = true,
			ArchiveEvery = FileArchivePeriod.Day,
			ArchiveSuffixFormat = "_{1:yyyyMMdd}",
			MaxArchiveDays = maxArchiveDays,
		};
	}
}
