using LiteDB;
using RW.Base.WPF.Interfaces;
using System.Diagnostics;

namespace YiffBrowser.BaseFramework.Services;

public interface IDatabaseService : IDisposable {
	ILiteDatabase Database { get; }
}

internal class DatabaseService(AppFolderConfig appFolderConfig) : IDatabaseService, IAppInitializeAsync {
	string IAppInitializeAsync.Description => "Initializing Database";
	int IPriority.Priority => IntPriority.Higher;

	private readonly object gate = new();
	private LiteDatabase? database;

	ILiteDatabase IDatabaseService.Database {
		get {
			LiteDatabase? existing = database;
			if (existing != null) {
				return existing;
			}

			lock (gate) {
				if (database != null) {
					return database;
				}

				string filePath = appFolderConfig.AppDatabaseFilePath;
				Debug.WriteLine(filePath);
				database = new LiteDatabase(filePath, new _BsonMapper());
				return database;
			}
		}
	}

	async Task IAppInitializeAsync.AppInitializeAsync(IStatusReport statusReport) => await Task.CompletedTask;

	public void Dispose() {
		lock (gate) {
			database?.Dispose();
			database = null;
		}
	}

	private class _BsonMapper : BsonMapper {

	}
}
