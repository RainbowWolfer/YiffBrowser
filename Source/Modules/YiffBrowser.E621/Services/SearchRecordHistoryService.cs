using LiteDB;
using RW.Base.WPF.DependencyInjections;
using YiffBrowser.BaseFramework.Services;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.Database;

namespace YiffBrowser.E621.Services;

public interface ISearchRecordHistoryService {
	string GetTableName(ModuleType moduleType);

	int GetPageCount(int pageSize, ModuleType moduleType, string? searchCondition = null);

	void AddRecord(SearchTagsRecord record, ModuleType moduleType);
	int RemoveRecords(IEnumerable<long> idList, ModuleType moduleType);

	IEnumerable<SearchTagsRecord> GetPagedRecords(int page, int pageSize, ModuleType moduleType, string? searchCondition = null);
}


internal class SearchRecordHistoryService(IDatabaseService databaseService) : ISearchRecordHistoryService, ISingletonDependency {

	private readonly HashSet<string> _ensuredTables = [];

	public string GetTableName(ModuleType moduleType) => $"SearchRecordHistory_{moduleType}";

	private ILiteCollection<SearchTagsRecord> GetCollection(ModuleType moduleType) {
		string tableName = GetTableName(moduleType);
		ILiteCollection<SearchTagsRecord> collection = databaseService.Database.GetCollection<SearchTagsRecord>(tableName);

		lock (_ensuredTables) {
			if (_ensuredTables.Add(tableName)) {
				collection.EnsureIndex(x => x.Tags);
			}
		}

		return collection;
	}

	private static bool MatchesSearchCondition(SearchTagsRecord record, string[] terms) {
		if (terms.Length == 0) {
			return true;
		}
		if (record.Tags == null || record.Tags.Length == 0) {
			return false;
		}
		string joined = string.Join(' ', record.Tags);
		return terms.All(term => joined.Contains(term, StringComparison.OrdinalIgnoreCase));
	}

	private static string[] SplitTerms(string? searchCondition) =>
		string.IsNullOrWhiteSpace(searchCondition)
			? []
			: searchCondition.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

	public int GetPageCount(int pageSize, ModuleType moduleType, string? searchCondition = null) {
		if (pageSize <= 0) {
			return 0;
		}

		ILiteCollection<SearchTagsRecord> collection = GetCollection(moduleType);
		string[] terms = SplitTerms(searchCondition);
		int totalCount = terms.Length == 0
			? collection.Count()
			: collection.FindAll().Count(r => MatchesSearchCondition(r, terms));

		if (totalCount <= 0) {
			return 0;
		}

		return (int)Math.Ceiling((double)totalCount / pageSize);
	}

	public IEnumerable<SearchTagsRecord> GetPagedRecords(int page, int pageSize, ModuleType moduleType, string? searchCondition = null) {
		if (pageSize <= 0) {
			return [];
		}

		ILiteCollection<SearchTagsRecord> collection = GetCollection(moduleType);
		int currentPage = Math.Max(1, page);
		string[] terms = SplitTerms(searchCondition);

		if (terms.Length == 0) {
			return collection.Query()
				.OrderByDescending(x => x.ID)
				.Skip((currentPage - 1) * pageSize)
				.Limit(pageSize)
				.ToList();
		}

		return collection.Query()
			.OrderByDescending(x => x.ID)
			.ToEnumerable()
			.Where(r => MatchesSearchCondition(r, terms))
			.Skip((currentPage - 1) * pageSize)
			.Take(pageSize)
			.ToList();
	}

	public void AddRecord(SearchTagsRecord record, ModuleType moduleType) {
		ILiteCollection<SearchTagsRecord> collection = GetCollection(moduleType);
		_ = collection.Insert(record);
	}

	public int RemoveRecords(IEnumerable<long> idList, ModuleType moduleType) {
		if (idList == null || !idList.Any()) {
			return 0;
		}

		ILiteCollection<SearchTagsRecord> collection = GetCollection(moduleType);

		int deletedCount = collection.DeleteMany(x => idList.Contains(x.ID));

		return deletedCount;
	}
}
