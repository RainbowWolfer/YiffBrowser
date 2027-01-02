using System.IO;
using Xunit;
using YiffBrowser.BaseFramework.Logging;

namespace YiffBrowser.E621.Tests;

public class AppLogServiceTests {
	[Theory]
	[InlineData("Plain message", null, "Plain message")]
	[InlineData("Opened {Module} window", new object?[] { "E926" }, "Opened E926 window")]
	[InlineData("Startup in {ElapsedMs} ms for {App}", new object?[] { 123, "Yiff Browser" }, "Startup in 123 ms for Yiff Browser")]
	[InlineData("Positional {1} before {0}", new object?[] { "first", "second" }, "Positional second before first")]
	[InlineData("Value {Amount:F2} and {{escaped}}", new object?[] { 3.5 }, "Value 3.50 and {escaped}")]
	[InlineData("Null arg: {Val}", new object?[] { null }, "Null arg: null")]
	[InlineData("Missing arg: {A} {B}", new object?[] { "onlyA" }, "Missing arg: onlyA {B}")]
	[InlineData("Unclosed {brace", new object?[] { "x" }, "Unclosed {brace")]
	public void FormatMessage_HandlesNamedPositionalEscapedAndMalformedTemplates(
		string template,
		object?[]? args,
		string expected) {
		Assert.Equal(expected, AppLogService.FormatMessage(template, args));
	}

	[Fact]
	public void UninitializedStaticEntry_NeverThrows() {
		IAppLog log = AppLogService.Get<AppLogServiceTests>();
		log.Info("Safe before startup");
		log.Warn("Safe with {Arg}", 42);
		log.Flush();
	}

	[Fact]
	public void RoutesInfoWarnToAppLogOnly_AndErrorFatalToBothAppAndErrorLogs() {
		string tempDir = Path.Combine(Path.GetTempPath(), $"YiffBrowser_LogTest_{Guid.NewGuid():N}");
		try {
			using AppLogService service = new(tempDir, registerAsGlobal: false);
			IAppLog cat = service.For("TestModule");

			cat.Info("Info line {Code}", 200);
			cat.Warn("Warn line {Code}", 429);
			cat.Error(new InvalidOperationException("boom"), "Error line {Id}", 99);
			cat.Fatal("Fatal line");

			service.Shutdown();

			string appContent = File.ReadAllText(Path.Combine(tempDir, "app.log"));
			string errorContent = File.ReadAllText(Path.Combine(tempDir, "error.log"));

			Assert.Contains("[INF] [TestModule] Info line 200", appContent);
			Assert.Contains("[WRN] [TestModule] Warn line 429", appContent);
			Assert.Contains("[ERR] [TestModule] Error line 99", appContent);
			Assert.Contains("InvalidOperationException: boom", appContent);
			Assert.Contains("[FTL] [TestModule] Fatal line", appContent);

			Assert.DoesNotContain("Info line 200", errorContent);
			Assert.DoesNotContain("Warn line 429", errorContent);
			Assert.Contains("[ERR] [TestModule] Error line 99", errorContent);
			Assert.Contains("InvalidOperationException: boom", errorContent);
			Assert.Contains("[FTL] [TestModule] Fatal line", errorContent);

			// Verify file handles are completely released after Shutdown()
			File.Delete(Path.Combine(tempDir, "app.log"));
			File.Delete(Path.Combine(tempDir, "error.log"));
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public void StartupRolloverAndRetention_ArchivesYesterdayAndPrunesExpiredLogs() {
		string tempDir = Path.Combine(Path.GetTempPath(), $"YiffBrowser_LogRollTest_{Guid.NewGuid():N}");
		Directory.CreateDirectory(tempDir);
		try {
			DateTime yesterday = DateTime.Now.AddDays(-1);
			string yesterdayStamp = DateOnly.FromDateTime(yesterday).ToString("yyyyMMdd");

			string staleAppLog = Path.Combine(tempDir, "app.log");
			File.WriteAllText(staleAppLog, "old yesterday log");
			File.SetLastWriteTime(staleAppLog, yesterday);

			string expiredAppArchive = Path.Combine(tempDir, $"app_{DateOnly.FromDateTime(DateTime.Now.AddDays(-40)):yyyyMMdd}.log");
			string recentAppArchive = Path.Combine(tempDir, $"app_{DateOnly.FromDateTime(DateTime.Now.AddDays(-5)):yyyyMMdd}.log");
			string expiredErrorArchive = Path.Combine(tempDir, $"error_{DateOnly.FromDateTime(DateTime.Now.AddDays(-100)):yyyyMMdd}.log");
			string keptErrorArchive = Path.Combine(tempDir, $"error_{DateOnly.FromDateTime(DateTime.Now.AddDays(-50)):yyyyMMdd}.log");

			File.WriteAllText(expiredAppArchive, "old");
			File.WriteAllText(recentAppArchive, "recent");
			File.WriteAllText(expiredErrorArchive, "old err");
			File.WriteAllText(keptErrorArchive, "kept err");

			using AppLogService service = new(tempDir, registerAsGlobal: false);
			service.Info("Fresh today line");
			service.Error("Fresh today error");
			service.Shutdown();

			Assert.True(File.Exists(Path.Combine(tempDir, $"app_{yesterdayStamp}.log")));
			Assert.False(File.Exists(expiredAppArchive));
			Assert.True(File.Exists(recentAppArchive));
			Assert.False(File.Exists(expiredErrorArchive));
			Assert.True(File.Exists(keptErrorArchive));
			Assert.Contains("Fresh today line", File.ReadAllText(Path.Combine(tempDir, "app.log")));
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public void ConcurrentWrites_AllEntriesPersistedWithoutLoss() {
		string tempDir = Path.Combine(Path.GetTempPath(), $"YiffBrowser_LogConcTest_{Guid.NewGuid():N}");
		try {
			using AppLogService service = new(tempDir, registerAsGlobal: false);
			IAppLog log = service.For("Concurrent");

			Parallel.For(0, 200, i => {
				log.Info("Entry #{Index}", i);
			});

			service.Shutdown();

			string[] lines = File.ReadAllLines(Path.Combine(tempDir, "app.log"));
			Assert.Equal(200, lines.Length);
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public void NoNLogReferences_InAnyCsprojOrSourceFile() {
		DirectoryInfo? dir = new(AppContext.BaseDirectory);
		while (dir != null && !File.Exists(Path.Combine(dir.FullName, "YiffBrowser.slnx"))) {
			dir = dir.Parent;
		}
		Assert.NotNull(dir);
		string sourceRoot = Path.Combine(dir!.FullName, "Source");
		List<string> violations = [];

		foreach (string file in Directory.EnumerateFiles(sourceRoot, "*.*", SearchOption.AllDirectories)) {
			if (file.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase)
				|| file.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase)
				|| file.Contains("_wpftmp.csproj", StringComparison.OrdinalIgnoreCase)
				|| Path.GetFileName(file).Equals("AppLogServiceTests.cs", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			string ext = Path.GetExtension(file);
			if (!ext.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
				&& !ext.Equals(".cs", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			string content = File.ReadAllText(file);
			if (System.Text.RegularExpressions.Regex.IsMatch(content, @"\bNLog\b")) {
				violations.Add(Path.GetRelativePath(dir.FullName, file));
			}
		}

		Assert.True(violations.Count == 0, "Found remaining NLog references:\n" + string.Join("\n", violations));
	}
}
