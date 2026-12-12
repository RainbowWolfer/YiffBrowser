using NLog;
using NLog.Config;
using NLog.Targets;
using RW.Base.WPF.DependencyInjections;
using System.IO;
using System.Text;
using YiffBrowser.BaseFramework;

namespace YiffBrowser.BaseFramework.Logging;

public interface IAppLog : ISingletonDependency {
	string LogDirectory { get; }

	IAppLog For(string category);
	IAppLog For(Type type);
	IAppLog For<T>();

	void Info(string message, params object[] args);
	void Warn(string message, params object[] args);
	void Warn(Exception exception, string message, params object[] args);
	void Error(string message, params object[] args);
	void Error(Exception exception, string message, params object[] args);
	void Fatal(string message, params object[] args);
	void Fatal(Exception exception, string message, params object[] args);

	void Shutdown();
}

public sealed class AppLogService : IAppLog, INoDependency {
	private const string LayoutText = "${longdate}|${level:uppercase=true}|${logger}|${message}${onexception:${newline}${exception:format=tostring}}";

	private static AppLogService? instance;
	private static string logDirectory = string.Empty;

	public static IAppLog Instance => instance ?? throw new InvalidOperationException("App log is not initialized.");

	private readonly Logger logger;

	public string LogDirectory => logDirectory;

	public AppLogService(AppFolderConfig appFolderConfig) {
		logDirectory = appFolderConfig.LoggingFolder;
		Directory.CreateDirectory(logDirectory);
		LogManager.Configuration = CreateConfiguration(logDirectory);
		logger = LogManager.GetLogger("YiffBrowser");
		instance = this;
	}

	private AppLogService(Logger logger) {
		this.logger = logger;
	}

	public IAppLog For(string category) {
		ArgumentException.ThrowIfNullOrWhiteSpace(category);
		return new AppLogService(LogManager.GetLogger(category));
	}

	public IAppLog For(Type type) => For(type.FullName ?? type.Name);

	public IAppLog For<T>() => For(typeof(T));

	public void Info(string message, params object[] args) => logger.Info(message, args);

	public void Warn(string message, params object[] args) => logger.Warn(message, args);

	public void Warn(Exception exception, string message, params object[] args) => logger.Warn(exception, message, args);

	public void Error(string message, params object[] args) => logger.Error(message, args);

	public void Error(Exception exception, string message, params object[] args) => logger.Error(exception, message, args);

	public void Fatal(string message, params object[] args) => logger.Fatal(message, args);

	public void Fatal(Exception exception, string message, params object[] args) => logger.Fatal(exception, message, args);

	public void Shutdown() {
		LogManager.Flush();
		LogManager.Shutdown();
	}

	private static LoggingConfiguration CreateConfiguration(string directory) {
		LoggingConfiguration config = new();
		FileTarget appFile = CreateFileTarget("appFile", Path.Combine(directory, "app.log"), maxArchiveDays: 30);
		FileTarget warnFile = CreateFileTarget("warnFile", Path.Combine(directory, "warn.log"), maxArchiveDays: 30);
		FileTarget errorFile = CreateFileTarget("errorFile", Path.Combine(directory, "error.log"), maxArchiveDays: 90);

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
