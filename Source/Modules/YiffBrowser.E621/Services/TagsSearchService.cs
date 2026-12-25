using DevExpress.Mvvm;
using RW.Common.Helpers;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Localization;
using YiffBrowser.BaseFramework.Logging;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;
using YiffBrowser.E621.Views.Subs;
using YiffBrowser.Strings;

namespace YiffBrowser.E621.Services;

internal class TagsSearchService : BindableBase {
	private static IAppLog Log => field ??= AppLogService.Instance.For(nameof(TagsSearchService));

	public E621API? Api { get; set; }


	private CancellationTokenSource? cts = null;

	public bool InternalChange { get; set; }

	private bool ignoreTextCallbacks;

	public string? Word { get; set; }
	public string[] CurrentTags {
		get => field ?? [];
		set;
	}

	public string SearchText {
		get => GetProperty(() => SearchText) ?? string.Empty;
		set {
			SetProperty(() => SearchText, value);
			OnSearchTextChanged();
		}
	}

	public ObservableCollection<SearchTagItem> AutoCompletes { get; } = [];

	public SearchTagItem? SelectedItem {
		get => GetProperty(() => SelectedItem);
		set => SetProperty(() => SelectedItem, value);
	}

	public int SearchTextSelectionStart {
		get => GetProperty(() => SearchTextSelectionStart);
		set => SetProperty(() => SearchTextSelectionStart, value);
	}

	public string AlternativeHintText {
		get => GetProperty(() => AlternativeHintText);
		set => SetProperty(() => AlternativeHintText, value);
	}

	private string? matchedPostSearchId;

	public bool IsLoading {
		get => GetProperty(() => IsLoading);
		set => SetProperty(() => IsLoading, value);
	}

	public SortBy SortBy {
		get => GetProperty(() => SortBy);
		set {
			SetProperty(() => SortBy, value);
			if (!updatingMeta) {
				ReplaceMeta("order:", value.GetMeta());
			}
		}
	}

	public E621FileType? FileType {
		get => GetProperty(() => FileType);
		set {
			SetProperty(() => FileType, value);
			if (!updatingMeta) {
				ReplaceMeta("type:", value.GetMeta());
			}
		}
	}

	public SearchRating Rating {
		get => GetProperty(() => Rating);
		set {
			SetProperty(() => Rating, value);
			if (!updatingMeta) {
				ReplaceMeta("rating:", value.GetMeta());
			}
		}
	}

	public bool InPool {
		get => GetProperty(() => InPool);
		set => SetFlag(() => InPool, value, "inpool:", "inpool:true");
	}

	public bool IsChildPost {
		get => GetProperty(() => IsChildPost);
		set => SetFlag(() => IsChildPost, value, "parent:", "parent:any");
	}

	public bool IsParentPost {
		get => GetProperty(() => IsParentPost);
		set => SetFlag(() => IsParentPost, value, "child:", "child:any");
	}

	public MetaCompare ScoreCompare {
		get => GetProperty(() => ScoreCompare);
		set {
			SetProperty(() => ScoreCompare, value);
			WriteCount("score:", value, ScoreFrom, ScoreTo);
		}
	}

	public int ScoreFrom {
		get => GetProperty(() => ScoreFrom);
		set {
			SetProperty(() => ScoreFrom, value);
			WriteCount("score:", ScoreCompare, value, ScoreTo);
		}
	}

	public int ScoreTo {
		get => GetProperty(() => ScoreTo);
		set {
			SetProperty(() => ScoreTo, value);
			WriteCount("score:", ScoreCompare, ScoreFrom, value);
		}
	}

	public MetaCompare FavCompare {
		get => GetProperty(() => FavCompare);
		set {
			SetProperty(() => FavCompare, value);
			WriteCount("favcount:", value, FavFrom, FavTo);
		}
	}

	public int FavFrom {
		get => GetProperty(() => FavFrom);
		set {
			SetProperty(() => FavFrom, value);
			WriteCount("favcount:", FavCompare, value, FavTo);
		}
	}

	public int FavTo {
		get => GetProperty(() => FavTo);
		set {
			SetProperty(() => FavTo, value);
			WriteCount("favcount:", FavCompare, FavFrom, value);
		}
	}

	private bool updatingMeta = false;

	public TagsSearchService() {
		updatingMeta = true;
		try {
			SortBy = SortBy.Default;
			FileType = null;
			Rating = SearchRating.All;
			ScoreCompare = MetaCompare.None;
			FavCompare = MetaCompare.None;
			ScoreFrom = 20;
			ScoreTo = 100;
			FavFrom = 20;
			FavTo = 100;
		} finally {
			updatingMeta = false;
		}

		WeakEventManager<ILocalizationService, LanguageChangedEventArgs>.AddHandler(
			LocalizationService.Instance,
			nameof(ILocalizationService.LanguageChanged),
			OnLanguageChanged);
	}

	private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) {
		if (!string.IsNullOrEmpty(matchedPostSearchId)) {
			AlternativeHintText = LocalizationService.Instance.Format(
				LocKeys.E621_Search_PressEnterToOpenPost,
				matchedPostSearchId);
		}
	}

	private void SetFlag<T>(System.Linq.Expressions.Expression<Func<T>> expression, T value, string root, string token) {
		SetProperty(expression, value);
		if (updatingMeta) {
			return;
		}
		if (value is true) {
			ReplaceMeta(root, token);
		} else {
			RemoveMeta(root);
		}
	}

	private void WriteCount(string root, MetaCompare compare, int from, int to) {
		if (updatingMeta) {
			return;
		}
		ReplaceMeta(root, CountTag.Format(root, compare, from, to));
	}

	private void OnSearchTextChanged() {
		if (ignoreTextCallbacks) {
			return;
		}

		if (InternalChange) {
			InternalChange = false;
			return;
		}

		if (SearchText.IsBlank()) {
			Word = null;
		}

		PostSearch postSearchResult = GetPostSearchResult(SearchText, out string? resultPostID);

		if (postSearchResult != PostSearch.None && resultPostID.IsNotBlank()) {
			matchedPostSearchId = resultPostID;
			AlternativeHintText = LocalizationService.Instance.Format(
				LocKeys.E621_Search_PressEnterToOpenPost,
				resultPostID);
		} else {
			matchedPostSearchId = null;
			AlternativeHintText = string.Empty;
			Word = GetCurrentWord();
			Suggest(Word);

			CalculateCurrentTags();
		}

		UpdateMetaProperties();
	}


	private DelegateCommand? clearCommand;
	public ICommand ClearCommand => clearCommand ??= new DelegateCommand(Clear);
	public void Clear() => SearchText = string.Empty;

	public void OnSearchTextSelectionChanged() {
		if (ignoreTextCallbacks) {
			return;
		}

		if (Word == null || SearchText.Length == 0) {
			return;
		}

		if (InternalChange) {
			InternalChange = false;
			return;
		}

		//only if word changes
		string current = GetCurrentWord();
		if (current != Word) {
			Word = current;
			Suggest(current);
		}

		CalculateCurrentTags();
	}

	public void CancelLoading() {
		if (cts is { } oldCts) {
			cts = null;
			oldCts.Cancel();
			oldCts.Dispose();
		}
		IsLoading = false;
	}

	private void Suggest(string word) {
		if (QueriesTags(word)) {
			_ = LoadAutoSuggestionAsync(word);
			return;
		}

		CancelLoading();
		ShowCompletes(E621MetaCompletions.Match(word));
	}

	private static bool QueriesTags(string word) {
		string body = word.Trim().TrimStart('-');
		return body.Length > 2 && !body.Contains(':');
	}

	private void ShowCompletes(IEnumerable<E621AutoComplete> items) {
		AutoCompletes.Clear();
		foreach (E621AutoComplete item in items) {
			AutoCompletes.Add(new SearchTagItem(item));
		}
	}

	private async Task LoadAutoSuggestionAsync(string tag) {
		if (Api is null) {
			ShowCompletes(E621MetaCompletions.Match(tag));
			return;
		}

		CancelLoading();
		CancellationTokenSource _cts = new();
		cts = _cts;

		E621AutoComplete[] meta = E621MetaCompletions.Match(tag);
		ShowCompletes(meta);

		try {
			await Task.Delay(500, _cts.Token);
		} catch (OperationCanceledException) {
			if (ReferenceEquals(cts, _cts)) {
				IsLoading = false;
			}
			return;
		}

		IsLoading = true;

		string trimmed = tag.Trim();
		bool negated = trimmed.StartsWith('-');
		string query = negated ? trimmed.TrimStart('-') : trimmed;

		E621AutoComplete[] completes;
		try {
			completes = await Api.GetE621AutoCompleteAsync(query, _cts.Token);
		} catch (OperationCanceledException) {
			if (ReferenceEquals(cts, _cts)) {
				IsLoading = false;
			}
			return;
		} catch (Exception ex) {
			Log.Warn(ex, "Tag autocomplete failed for {Tag}", tag);
			completes = [];
		}

		if (_cts.IsCancellationRequested || !ReferenceEquals(cts, _cts)) {
			return;
		}

		if (negated) {
			completes = [.. completes.Select(c => new E621AutoComplete {
				Id = c.Id,
				Name = c.Name.IsNotBlank() ? "-" + c.Name : c.Name,
				PostCount = c.PostCount,
				Category = c.Category,
				AntecedentName = c.AntecedentName,
			})];
		}

		ShowCompletes(meta.Concat(completes));

		IsLoading = false;
	}

	public void CalculateCurrentTags() {
		List<string> tags = [];
		foreach (string item in SearchText.Trim().Split(' ').Where(s => s.IsNotBlank()).ToList()) {
			tags.Add(item.ToLower());
		}
		CurrentTags = [.. tags];
	}

	public string GetCurrentWord() => GetCurrentWord(out int _);

	public string GetCurrentWord(out int index) {
		index = 0;
		string text = SearchText ?? string.Empty;
		int caret = SearchTextSelectionStart;
		if (caret < 0 || caret > text.Length) {
			return string.Empty;
		}

		if ((caret >= text.Length || char.IsWhiteSpace(text[caret])) && (caret == 0 || char.IsWhiteSpace(text[caret - 1]))) {
			return string.Empty;
		}

		int wordStart = caret;
		while (wordStart > 0 && !char.IsWhiteSpace(text[wordStart - 1])) {
			wordStart--;
		}

		int wordEnd = caret;
		while (wordEnd < text.Length && !char.IsWhiteSpace(text[wordEnd])) {
			wordEnd++;
		}

		index = wordEnd;
		return text[wordStart..wordEnd];
	}


	public PostSearch GetPostSearchResult(string text, out string? resultPostID) {
		resultPostID = null;

		// Only a lone token is a post reference; "wolf 2020" is a tag search with a year tag.
		string[] split = text.Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
		if (split.Length != 1) {
			return PostSearch.None;
		}

		string item = split[0];
		if (item.Length >= 2 && item.OnlyContainDigits()) {
			resultPostID = item;
			return PostSearch.PostID;
		}

		if (TryReadPostIdFromUrl(item, out string? urlId)) {
			resultPostID = urlId;
			return PostSearch.URL;
		}

		return PostSearch.None;
	}

	private static readonly string[] KnownHosts = ["e621.net", "e926.net", "e6ai.net"];

	private static bool TryReadPostIdFromUrl(string item, out string? postId) {
		postId = null;
		string candidate = item.Contains("://", StringComparison.Ordinal) ? item : $"https://{item}";
		if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri)) {
			return false;
		}

		string host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
		if (!KnownHosts.Contains(host, StringComparer.OrdinalIgnoreCase)) {
			return false;
		}

		string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (segments.Length != 2 || !segments[0].Equals("posts", StringComparison.OrdinalIgnoreCase)) {
			return false;
		}

		string id = segments[1];
		if (id.Length >= 1 && id.OnlyContainDigits()) {
			postId = id;
			return true;
		}

		return false;
	}

	public string GetSearchText() {
		string text = SearchText.Trim().ToLower();
		text = text.ReplaceLineEndings(" ");
		return text;
	}

	public string[] GetSearchTags() {
		string text = GetSearchText();
		if (GetPostSearchResult(text, out string? postId) != PostSearch.None && postId.IsNotBlank()) {
			return [$"id:{postId}"];
		}

		string[] array = [.. text.Split(' ').Where(s => s.IsNotBlank())];
		if (array.IsEmpty()) {
			array = [""];
		}

		return array;
	}

	public void PrefillTags(string[]? tags) {
		string text = tags is { Length: > 0 }
			? string.Join(" ", tags.Where(tag => tag.IsNotBlank()))
			: string.Empty;
		ignoreTextCallbacks = true;
		try {
			SearchText = text;
			PutSelectionAtTheEnd();
			CalculateCurrentTags();
			UpdateMetaProperties();
		} finally {
			ignoreTextCallbacks = false;
		}
	}

	public void PutSelectionAtTheEnd() => SearchTextSelectionStart = SearchText.Length;

	public void ReplaceCurrentWord(string tag) {
		string text = SearchText ?? string.Empty;
		int caret = Math.Clamp(SearchTextSelectionStart, 0, text.Length);

		int wordStart = caret;
		while (wordStart > 0 && !char.IsWhiteSpace(text[wordStart - 1])) {
			wordStart--;
		}

		int wordEnd = caret;
		while (wordEnd < text.Length && !char.IsWhiteSpace(text[wordEnd])) {
			wordEnd++;
		}

		string newText = text[..wordStart] + tag + text[wordEnd..];
		int newCaret = wordStart + tag.Length;

		ignoreTextCallbacks = true;
		try {
			SearchText = newText;
			SearchTextSelectionStart = newCaret;
			CalculateCurrentTags();
			UpdateMetaProperties();
		} finally {
			ignoreTextCallbacks = false;
		}

		Word = tag;
	}

	private string? FindMeta(string root) {
		string[] parts = (SearchText ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
		return parts.FirstOrDefault(part => part.StartsWith(root, StringComparison.OrdinalIgnoreCase));
	}

	private void ReplaceMeta(string root, string target) {
		if (updatingMeta) {
			return;
		}

		ignoreTextCallbacks = true;
		try {
			string[] parts = (SearchText ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
			int matchIndex = Array.FindIndex(parts, part => part.StartsWith(root, StringComparison.OrdinalIgnoreCase));

			string updated;
			if (target.IsBlank()) {
				if (matchIndex < 0) {
					return;
				}
				updated = string.Join(' ', parts.Where((_, idx) => idx != matchIndex));
			} else if (matchIndex >= 0) {
				parts[matchIndex] = target;
				updated = string.Join(' ', parts);
			} else {
				updated = parts.Length == 0 ? target : string.Join(' ', parts) + " " + target;
			}

			SearchText = updated;
			PutSelectionAtTheEnd();
			CalculateCurrentTags();
		} finally {
			ignoreTextCallbacks = false;
		}
	}

	private void RemoveMeta(string root) => ReplaceMeta(root, "");

	private void UpdateMetaProperties() {
		updatingMeta = true;
		try {
			SortBy = CurrentTags.GetSortBy();
			FileType = CurrentTags.GetFileType();
			Rating = CurrentTags.GetSearchRating();
			InPool = CurrentTags.Contains("inpool:true");
			IsChildPost = CurrentTags.Contains("parent:any");
			IsParentPost = CurrentTags.Contains("child:any");
			ApplyCount("score:", CurrentTags, compare => ScoreCompare = compare, value => ScoreFrom = value, value => ScoreTo = value);
			ApplyCount("favcount:", CurrentTags, compare => FavCompare = compare, value => FavFrom = value, value => FavTo = value);
		} finally {
			updatingMeta = false;
		}
	}

	private static void ApplyCount(string root, IEnumerable<string> tags, Action<MetaCompare> setCompare, Action<int> setFrom, Action<int> setTo) {
		foreach (string tag in tags) {
			if (!CountTag.TryParse(tag, root, out MetaCompare compare, out int from, out int to)) {
				continue;
			}
			setCompare(compare);
			setFrom(from);
			if (compare == MetaCompare.Range) {
				setTo(to);
			}
			return;
		}
		setCompare(MetaCompare.None);
	}

}
