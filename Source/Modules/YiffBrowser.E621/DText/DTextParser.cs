using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.DText;

public static partial class DTextParser {
	private const int MaxCacheEntries = 256;
	private const string NoDTextSentinelPrefix = "\uE000NDT";
	private const string NoDTextSentinelSuffix = "\uE001";

	private static readonly Lock CacheLock = new();
	private static readonly Dictionary<string, LinkedListNode<(string Key, DTextDocument Doc)>> CacheMap = new(StringComparer.Ordinal);
	private static readonly LinkedList<(string Key, DTextDocument Doc)> CacheOrder = new();

	private static readonly DTextDocument EmptyDocument = new(string.Empty, []);

	[GeneratedRegex(@"\[nodtext\](.*?)\[/nodtext\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
	private static partial Regex NoDTextRegex();

	[GeneratedRegex(@"\uE000NDT(?<idx>\d+)\uE001")]
	private static partial Regex NoDTextSentinelRegex();

	[GeneratedRegex(@"^\[section(?<expanded>,\s*expanded)?(?:=(?<title>[^\]]*))?\]\s*(?<rest>.*)$", RegexOptions.IgnoreCase)]
	private static partial Regex SectionOpenRegex();

	[GeneratedRegex(@"^\[/section\]\s*(?<rest>.*)$", RegexOptions.IgnoreCase)]
	private static partial Regex SectionCloseRegex();

	[GeneratedRegex(@"^\[quote(?:=(?<author>[^\]]*))?\]\s*(?<rest>.*)$", RegexOptions.IgnoreCase)]
	private static partial Regex QuoteOpenRegex();

	[GeneratedRegex(@"^\[/quote\]\s*(?<rest>.*)$", RegexOptions.IgnoreCase)]
	private static partial Regex QuoteCloseRegex();

	[GeneratedRegex(@"^\[code\]\s*(?<rest>.*)$", RegexOptions.IgnoreCase)]
	private static partial Regex CodeOpenRegex();

	[GeneratedRegex(@"^\[/code\]\s*(?<rest>.*)$", RegexOptions.IgnoreCase)]
	private static partial Regex CodeCloseRegex();

	[GeneratedRegex(@"^\[table\]\s*(?<rest>.*)$", RegexOptions.IgnoreCase)]
	private static partial Regex TableOpenRegex();

	[GeneratedRegex(@"^\[/table\]\s*(?<rest>.*)$", RegexOptions.IgnoreCase)]
	private static partial Regex TableCloseRegex();

	[GeneratedRegex(@"^[hH](?<level>[1-6])(?:#[A-Za-z0-9_\-]+)?\.\s*(?<text>.+)$")]
	private static partial Regex HeaderRegex();

	[GeneratedRegex(@"^(?:-{3,}|\[hr\])$", RegexOptions.IgnoreCase)]
	private static partial Regex HorizontalRuleRegex();

	[GeneratedRegex(@"^(?<stars>\*{1,6})\s+(?<text>.+)$")]
	private static partial Regex StarListItemRegex();

	[GeneratedRegex(@"^(?<indent>[ \t]*)-\s+(?<text>.+)$")]
	private static partial Regex DashListItemRegex();

	[GeneratedRegex(@"^>\s+(?<text>.+)$")]
	private static partial Regex AngleQuoteLineRegex();

	[GeneratedRegex(@"\[tr\](?<body>.*?)\[/tr\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
	private static partial Regex TableRowRegex();

	[GeneratedRegex(@"\[(?<tag>th|td)(?<attrs>[^\]]*)\](?<body>.*?)\[/\k<tag>\]", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
	private static partial Regex TableCellRegex();

	[GeneratedRegex(@"(?:^|\s)align=(?<val>left|center|right)", RegexOptions.IgnoreCase)]
	private static partial Regex CellAlignRegex();

	[GeneratedRegex(@"(?:^|\s)colspan=(?<val>\d+)", RegexOptions.IgnoreCase)]
	private static partial Regex CellColSpanRegex();

	[GeneratedRegex(@"^(?:thumb\s*#(?<thumbId>\d+)|(?:post\s*#|e6#)(?<postId>\d+)|pool\s*#(?<poolId>\d+)|set\s*#(?<setId>\d+)|(?<relKind>comment|topic|forum|blip|takedown|ticket|record|user)\s*#(?<relId>\d+))", RegexOptions.IgnoreCase)]
	private static partial Regex ShortcodeRegex();

	[GeneratedRegex(@"^@(?<user>[A-Za-z0-9_\-]{2,32})")]
	private static partial Regex MentionRegex();

	[GeneratedRegex(@"^""(?<label>[^""\r\n]+)"":(?:\[(?<bracketUrl>[^\]\r\n]+)\]|(?<plainUrl>(?:https?://|/)[^\s""<>]+))", RegexOptions.IgnoreCase)]
	private static partial Regex TextileLinkRegex();

	[GeneratedRegex(@"^\[url=(?<url>[^\]]+)\]", RegexOptions.IgnoreCase)]
	private static partial Regex BbCodeUrlOpenRegex();

	[GeneratedRegex(@"^\[url\]", RegexOptions.IgnoreCase)]
	private static partial Regex BbCodeUrlBareOpenRegex();

	[GeneratedRegex(@"^\[color=(?<spec>[^\]]+)\]", RegexOptions.IgnoreCase)]
	private static partial Regex ColorOpenRegex();

	[GeneratedRegex(@"^\[spoiler(?:=(?<title>[^\]]*))?\]", RegexOptions.IgnoreCase)]
	private static partial Regex SpoilerOpenRegex();

	[GeneratedRegex(@"^<(?<url>https?://[^>\s]+)>", RegexOptions.IgnoreCase)]
	private static partial Regex AngleUrlRegex();

	[GeneratedRegex(@"^(?<url>https?://[^\s<>]+)", RegexOptions.IgnoreCase)]
	private static partial Regex BareUrlRegex();

	public static DTextDocument Parse(string? rawText) {
		if (string.IsNullOrEmpty(rawText)) {
			return EmptyDocument;
		}

		lock (CacheLock) {
			if (CacheMap.TryGetValue(rawText, out LinkedListNode<(string Key, DTextDocument Doc)>? existing)) {
				CacheOrder.Remove(existing);
				CacheOrder.AddFirst(existing);
				return existing.Value.Doc;
			}
		}

		DTextDocument parsed = ParseUncached(rawText);

		lock (CacheLock) {
			if (!CacheMap.ContainsKey(rawText)) {
				if (CacheOrder.Count >= MaxCacheEntries && CacheOrder.Last is { } oldest) {
					CacheOrder.RemoveLast();
					CacheMap.Remove(oldest.Value.Key);
				}
				LinkedListNode<(string Key, DTextDocument Doc)> node = CacheOrder.AddFirst((rawText, parsed));
				CacheMap[rawText] = node;
			}
		}

		return parsed;
	}

	private static DTextDocument ParseUncached(string rawText) {
		List<string> noDTextStore = [];
		string normalized = rawText.Replace("\r\n", "\n").Replace('\r', '\n');
		normalized = NoDTextRegex().Replace(normalized, match => {
			int idx = noDTextStore.Count;
			noDTextStore.Add(match.Groups[1].Value);
			return $"{NoDTextSentinelPrefix}{idx}{NoDTextSentinelSuffix}";
		});

		string[] lines = ExpandInlineBlockTags(normalized).Split('\n');
		int index = 0;
		List<DTextBlock> blocks = ParseBlocks(lines, ref index, stopTag: null, noDTextStore);
		return new DTextDocument(rawText, blocks);
	}

	private static string ExpandInlineBlockTags(string input) {
		// Split inline block openers/closers onto their own lines so patterns like
		// "[quote]hello[/quote]" or "[section=Meta]text[/section]" parse cleanly.
		// Leave lines inside [code]...[/code] or ```...``` untouched.
		string[] rawLines = input.Split('\n');
		List<string> expanded = new(rawLines.Length);
		bool inCode = false;
		bool inFence = false;

		foreach (string rawLine in rawLines) {
			string trimmed = rawLine.Trim();
			if (inFence) {
				expanded.Add(rawLine);
				if (trimmed.StartsWith("```", StringComparison.Ordinal)) {
					inFence = false;
				}
				continue;
			}
			if (inCode) {
				int closeIdx = rawLine.IndexOf("[/code]", StringComparison.OrdinalIgnoreCase);
				if (closeIdx >= 0) {
					string before = rawLine[..closeIdx];
					string after = rawLine[(closeIdx + 7)..];
					if (before.Length > 0) {
						expanded.Add(before);
					}
					expanded.Add("[/code]");
					inCode = false;
					if (!string.IsNullOrWhiteSpace(after)) {
						expanded.Add(after);
					}
				} else {
					expanded.Add(rawLine);
				}
				continue;
			}

			if (trimmed.StartsWith("```", StringComparison.Ordinal)) {
				expanded.Add(rawLine);
				inFence = true;
				continue;
			}

			// Single-line inline [code]...[/code] mixed with surrounding prose stays inline!
			if (rawLine.Contains("[code]", StringComparison.OrdinalIgnoreCase)
				&& rawLine.Contains("[/code]", StringComparison.OrdinalIgnoreCase)
				&& !trimmed.StartsWith("[code]", StringComparison.OrdinalIgnoreCase)) {
				expanded.Add(rawLine);
				continue;
			}

			if (trimmed.StartsWith("[code]", StringComparison.OrdinalIgnoreCase)) {
				int closeIdx = rawLine.IndexOf("[/code]", StringComparison.OrdinalIgnoreCase);
				int openIdx = rawLine.IndexOf("[code]", StringComparison.OrdinalIgnoreCase);
				if (closeIdx > openIdx) {
					// Standalone single-line [code]...[/code] -> render as a code block.
					string body = rawLine[(openIdx + 6)..closeIdx];
					string after = rawLine[(closeIdx + 7)..];
					expanded.Add("[code]");
					if (body.Length > 0) {
						expanded.Add(body);
					}
					expanded.Add("[/code]");
					if (!string.IsNullOrWhiteSpace(after)) {
						expanded.Add(after);
					}
					continue;
				}
				expanded.Add(rawLine);
				inCode = true;
				continue;
			}

			// Split embedded [/section], [/quote], [/table] that appear at the end of non-tag lines
			// or right after opening tag content.
			string current = rawLine;
			if (current.Contains("[/section]", StringComparison.OrdinalIgnoreCase)
				&& !trimmed.Equals("[/section]", StringComparison.OrdinalIgnoreCase)
				&& !trimmed.StartsWith("[/section]", StringComparison.OrdinalIgnoreCase)) {
				SplitCloseTag(current, "[/section]", expanded);
				continue;
			}
			if (current.Contains("[/quote]", StringComparison.OrdinalIgnoreCase)
				&& !trimmed.Equals("[/quote]", StringComparison.OrdinalIgnoreCase)
				&& !trimmed.StartsWith("[/quote]", StringComparison.OrdinalIgnoreCase)) {
				SplitCloseTag(current, "[/quote]", expanded);
				continue;
			}
			if (current.Contains("[/table]", StringComparison.OrdinalIgnoreCase)
				&& !trimmed.Equals("[/table]", StringComparison.OrdinalIgnoreCase)
				&& !trimmed.StartsWith("[/table]", StringComparison.OrdinalIgnoreCase)) {
				SplitCloseTag(current, "[/table]", expanded);
				continue;
			}

			expanded.Add(current);
		}

		return string.Join('\n', expanded);
	}

	private static void SplitCloseTag(string line, string closeTag, List<string> output) {
		int start = 0;
		while (start < line.Length) {
			int idx = line.IndexOf(closeTag, start, StringComparison.OrdinalIgnoreCase);
			if (idx < 0) {
				string tail = line[start..];
				if (tail.Length > 0) {
					output.Add(tail);
				}
				break;
			}
			if (idx > start) {
				output.Add(line[start..idx]);
			}
			output.Add(closeTag);
			start = idx + closeTag.Length;
		}
	}

	private static List<DTextBlock> ParseBlocks(string[] lines, ref int index, string? stopTag, List<string> noDTextStore) {
		List<DTextBlock> blocks = [];
		List<string> paragraphLines = [];

		void FlushParagraph() {
			if (paragraphLines.Count == 0) {
				return;
			}
			List<DTextInline> inlines = [];
			for (int i = 0; i < paragraphLines.Count; i++) {
				if (i > 0) {
					inlines.Add(new DTextLineBreakInline());
				}
				inlines.AddRange(ParseInlines(paragraphLines[i], noDTextStore));
			}
			blocks.Add(new DTextParagraphBlock(inlines));
			paragraphLines.Clear();
		}

		while (index < lines.Length) {
			string rawLine = lines[index];
			string trimmed = rawLine.Trim();

			if (stopTag == "section") {
				Match closeMatch = SectionCloseRegex().Match(trimmed);
				if (closeMatch.Success) {
					FlushParagraph();
					string rest = closeMatch.Groups["rest"].Value;
					if (string.IsNullOrWhiteSpace(rest)) {
						index++;
					} else {
						lines[index] = rest;
					}
					return blocks;
				}
			}

			if (stopTag == "quote") {
				Match closeMatch = QuoteCloseRegex().Match(trimmed);
				if (closeMatch.Success) {
					FlushParagraph();
					string rest = closeMatch.Groups["rest"].Value;
					if (string.IsNullOrWhiteSpace(rest)) {
						index++;
					} else {
						lines[index] = rest;
					}
					return blocks;
				}
			}

			if (trimmed.Length == 0) {
				FlushParagraph();
				index++;
				continue;
			}

			// Section opener
			Match sectionOpen = SectionOpenRegex().Match(trimmed);
			if (sectionOpen.Success) {
				FlushParagraph();
				bool expanded = sectionOpen.Groups["expanded"].Success;
				string title = sectionOpen.Groups["title"].Success
					? RestoreNoDText(sectionOpen.Groups["title"].Value.Trim(), noDTextStore)
					: string.Empty;
				if (title.Length == 0) {
					title = "Section";
				}
				string rest = sectionOpen.Groups["rest"].Value;
				if (string.IsNullOrWhiteSpace(rest)) {
					index++;
				} else {
					lines[index] = rest;
				}
				List<DTextBlock> children = ParseBlocks(lines, ref index, stopTag: "section", noDTextStore);
				blocks.Add(new DTextSectionBlock(title, expanded, children));
				continue;
			}

			// Quote opener
			Match quoteOpen = QuoteOpenRegex().Match(trimmed);
			if (quoteOpen.Success) {
				FlushParagraph();
				string? author = quoteOpen.Groups["author"].Success
					? RestoreNoDText(quoteOpen.Groups["author"].Value.Trim(), noDTextStore)
					: null;
				if (string.IsNullOrWhiteSpace(author)) {
					author = null;
				}
				string rest = quoteOpen.Groups["rest"].Value;
				if (string.IsNullOrWhiteSpace(rest)) {
					index++;
				} else {
					lines[index] = rest;
				}
				List<DTextBlock> children = ParseBlocks(lines, ref index, stopTag: "quote", noDTextStore);
				blocks.Add(new DTextQuoteBlock(author, children));
				continue;
			}

			// Fenced code block ```
			if (trimmed.StartsWith("```", StringComparison.Ordinal)) {
				FlushParagraph();
				index++;
				StringBuilder sb = new();
				while (index < lines.Length) {
					if (lines[index].Trim().StartsWith("```", StringComparison.Ordinal)) {
						index++;
						break;
					}
					if (sb.Length > 0) {
						sb.Append('\n');
					}
					sb.Append(lines[index]);
					index++;
				}
				blocks.Add(new DTextCodeBlock(RestoreNoDText(sb.ToString(), noDTextStore)));
				continue;
			}

			// BBCode [code] block
			Match codeOpen = CodeOpenRegex().Match(trimmed);
			if (codeOpen.Success) {
				FlushParagraph();
				string rest = codeOpen.Groups["rest"].Value;
				StringBuilder sb = new();
				if (rest.Length > 0) {
					sb.Append(rest);
				}
				index++;
				while (index < lines.Length) {
					string codeLine = lines[index];
					Match codeClose = CodeCloseRegex().Match(codeLine.Trim());
					if (codeClose.Success) {
						string after = codeClose.Groups["rest"].Value;
						if (string.IsNullOrWhiteSpace(after)) {
							index++;
						} else {
							lines[index] = after;
						}
						break;
					}
					if (sb.Length > 0) {
						sb.Append('\n');
					}
					sb.Append(codeLine);
					index++;
				}
				blocks.Add(new DTextCodeBlock(RestoreNoDText(sb.ToString(), noDTextStore)));
				continue;
			}

			// [table] block
			Match tableOpen = TableOpenRegex().Match(trimmed);
			if (tableOpen.Success) {
				FlushParagraph();
				string rest = tableOpen.Groups["rest"].Value;
				StringBuilder tableBody = new();
				if (rest.Length > 0) {
					tableBody.Append(rest);
				}
				index++;
				while (index < lines.Length) {
					string tLine = lines[index];
					Match tableClose = TableCloseRegex().Match(tLine.Trim());
					if (tableClose.Success) {
						string after = tableClose.Groups["rest"].Value;
						if (string.IsNullOrWhiteSpace(after)) {
							index++;
						} else {
							lines[index] = after;
						}
						break;
					}
					if (tableBody.Length > 0) {
						tableBody.Append('\n');
					}
					tableBody.Append(tLine);
					index++;
				}
				DTextTableBlock? table = ParseTable(tableBody.ToString(), noDTextStore);
				if (table != null) {
					blocks.Add(table);
				}
				continue;
			}

			// Stray closing tags when not inside a matching block: consume gracefully or keep text.
			if (stopTag == null && (SectionCloseRegex().IsMatch(trimmed) || QuoteCloseRegex().IsMatch(trimmed) || TableCloseRegex().IsMatch(trimmed))) {
				FlushParagraph();
				index++;
				continue;
			}

			// Horizontal rule
			if (HorizontalRuleRegex().IsMatch(trimmed)) {
				FlushParagraph();
				blocks.Add(new DTextHorizontalRuleBlock());
				index++;
				continue;
			}

			// Header h1..h6
			Match headerMatch = HeaderRegex().Match(trimmed);
			if (headerMatch.Success) {
				FlushParagraph();
				int level = headerMatch.Groups["level"].Value[0] - '0';
				IReadOnlyList<DTextInline> headerInlines = ParseInlines(headerMatch.Groups["text"].Value, noDTextStore);
				blocks.Add(new DTextHeaderBlock(level, headerInlines));
				index++;
				continue;
			}

			// Unordered list (* or -)
			if (TryMatchListItem(rawLine, out int depth, out string itemText)) {
				FlushParagraph();
				List<DTextListItem> items = [];
				while (index < lines.Length && TryMatchListItem(lines[index], out depth, out itemText)) {
					items.Add(new DTextListItem(depth, ParseInlines(itemText, noDTextStore)));
					index++;
				}
				blocks.Add(new DTextListBlock(items));
				continue;
			}

			// Angle-bracket blockquote lines ("> text")
			if (AngleQuoteLineRegex().IsMatch(trimmed)) {
				FlushParagraph();
				List<DTextInline> quoteInlines = [];
				while (index < lines.Length) {
					Match aqMatch = AngleQuoteLineRegex().Match(lines[index].Trim());
					if (!aqMatch.Success) {
						break;
					}
					if (quoteInlines.Count > 0) {
						quoteInlines.Add(new DTextLineBreakInline());
					}
					quoteInlines.AddRange(ParseInlines(aqMatch.Groups["text"].Value, noDTextStore));
					index++;
				}
				blocks.Add(new DTextQuoteBlock(null, [new DTextParagraphBlock(quoteInlines)]));
				continue;
			}

			paragraphLines.Add(rawLine);
			index++;
		}

		FlushParagraph();
		return blocks;
	}

	private static bool TryMatchListItem(string rawLine, out int depth, out string text) {
		string trimmedLeft = rawLine.TrimStart();
		Match starMatch = StarListItemRegex().Match(trimmedLeft);
		if (starMatch.Success) {
			depth = Math.Clamp(starMatch.Groups["stars"].Length, 1, 6);
			text = starMatch.Groups["text"].Value;
			return true;
		}

		Match dashMatch = DashListItemRegex().Match(rawLine);
		if (dashMatch.Success) {
			string indentStr = dashMatch.Groups["indent"].Value;
			int spaces = 0;
			foreach (char c in indentStr) {
				spaces += c == '\t' ? 2 : 1;
			}
			depth = Math.Clamp(1 + spaces / 2, 1, 6);
			text = dashMatch.Groups["text"].Value;
			return true;
		}

		depth = 0;
		text = string.Empty;
		return false;
	}

	private static DTextTableBlock? ParseTable(string body, List<string> noDTextStore) {
		if (string.IsNullOrWhiteSpace(body)) {
			return null;
		}

		// BBCode [tr][th/td] format
		MatchCollection trMatches = TableRowRegex().Matches(body);
		if (trMatches.Count > 0) {
			List<DTextTableRow> rows = [];
			foreach (Match trMatch in trMatches) {
				string rowBody = trMatch.Groups["body"].Value;
				MatchCollection cellMatches = TableCellRegex().Matches(rowBody);
				if (cellMatches.Count == 0) {
					continue;
				}
				List<DTextTableCell> cells = [];
				bool allHeader = true;
				foreach (Match cellMatch in cellMatches) {
					bool isHeader = string.Equals(cellMatch.Groups["tag"].Value, "th", StringComparison.OrdinalIgnoreCase);
					if (!isHeader) {
						allHeader = false;
					}
					string attrs = cellMatch.Groups["attrs"].Value;
					TextAlignment align = TextAlignment.Left;
					Match alignMatch = CellAlignRegex().Match(attrs);
					if (alignMatch.Success) {
						align = alignMatch.Groups["val"].Value.ToLowerInvariant() switch {
							"center" => TextAlignment.Center,
							"right" => TextAlignment.Right,
							_ => TextAlignment.Left,
						};
					}
					int colSpan = 1;
					Match spanMatch = CellColSpanRegex().Match(attrs);
					if (spanMatch.Success && int.TryParse(spanMatch.Groups["val"].Value, out int parsedSpan) && parsedSpan > 1) {
						colSpan = Math.Min(parsedSpan, 16);
					}
					IReadOnlyList<DTextInline> cellInlines = ParseInlines(cellMatch.Groups["body"].Value.Trim(), noDTextStore);
					cells.Add(new DTextTableCell(isHeader, colSpan, align, cellInlines));
				}
				rows.Add(new DTextTableRow(allHeader, cells));
			}
			return rows.Count > 0 ? new DTextTableBlock(rows) : null;
		}

		// Pipe-delimited Markdown/DText table format
		string[] tableLines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		List<string[]> rawRows = [];
		List<TextAlignment>? alignments = null;
		int separatorRowIndex = -1;

		for (int i = 0; i < tableLines.Length; i++) {
			string line = tableLines[i];
			if (!line.Contains('|')) {
				continue;
			}
			string inner = line.Trim('|');
			string[] cols = inner.Split('|');
			if (IsPipeSeparatorRow(cols)) {
				separatorRowIndex = rawRows.Count;
				alignments = [];
				foreach (string col in cols) {
					string c = col.Trim();
					bool leftColon = c.StartsWith(':');
					bool rightColon = c.EndsWith(':');
					alignments.Add(leftColon && rightColon ? TextAlignment.Center : rightColon ? TextAlignment.Right : TextAlignment.Left);
				}
				continue;
			}
			rawRows.Add(cols);
		}

		if (rawRows.Count == 0) {
			return null;
		}

		List<DTextTableRow> pipeRows = [];
		for (int r = 0; r < rawRows.Count; r++) {
			bool isHeader = separatorRowIndex > 0 && r < separatorRowIndex;
			string[] cols = rawRows[r];
			List<DTextTableCell> cells = [];
			for (int c = 0; c < cols.Length; c++) {
				TextAlignment align = alignments != null && c < alignments.Count ? alignments[c] : TextAlignment.Left;
				cells.Add(new DTextTableCell(isHeader, 1, align, ParseInlines(cols[c].Trim(), noDTextStore)));
			}
			pipeRows.Add(new DTextTableRow(isHeader, cells));
		}
		return new DTextTableBlock(pipeRows);
	}

	private static bool IsPipeSeparatorRow(string[] cols) {
		if (cols.Length == 0) {
			return false;
		}
		foreach (string col in cols) {
			string trimmed = col.Trim();
			if (trimmed.Length == 0) {
				return false;
			}
			int dashes = 0;
			foreach (char ch in trimmed) {
				if (ch == '-') {
					dashes++;
				} else if (ch != ':') {
					return false;
				}
			}
			if (dashes < 2) {
				return false;
			}
		}
		return true;
	}

	private static IReadOnlyList<DTextInline> ParseInlines(string text, List<string> noDTextStore) {
		if (string.IsNullOrEmpty(text)) {
			return [];
		}

		List<DTextInline> root = [];
		StringBuilder literal = new();
		Stack<InlineFrame> stack = new();

		List<DTextInline> CurrentList() => stack.Count > 0 ? stack.Peek().Children : root;

		void FlushLiteral() {
			if (literal.Length == 0) {
				return;
			}
			CurrentList().Add(new DTextTextInline(literal.ToString()));
			literal.Clear();
		}

		void CloseFrame() {
			InlineFrame frame = stack.Pop();
			DTextInline built = frame.Build();
			CurrentList().Add(built);
		}

		void TryCloseTag(string tagName) {
			if (stack.Count == 0) {
				return;
			}
			bool found = false;
			foreach (InlineFrame f in stack) {
				if (string.Equals(f.TagName, tagName, StringComparison.OrdinalIgnoreCase)) {
					found = true;
					break;
				}
			}
			if (!found) {
				return;
			}
			FlushLiteral();
			while (stack.Count > 0) {
				InlineFrame popped = stack.Pop();
				CurrentList().Add(popped.Build());
				if (string.Equals(popped.TagName, tagName, StringComparison.OrdinalIgnoreCase)) {
					break;
				}
			}
		}

		int i = 0;
		int len = text.Length;

		while (i < len) {
			char ch = text[i];

			// [nodtext] sentinel
			if (ch == '\uE000') {
				Match sentinelMatch = NoDTextSentinelRegex().Match(text, i);
				if (sentinelMatch.Success && sentinelMatch.Index == i && int.TryParse(sentinelMatch.Groups["idx"].Value, out int storeIdx) && storeIdx >= 0 && storeIdx < noDTextStore.Count) {
					FlushLiteral();
					CurrentList().Add(new DTextTextInline(noDTextStore[storeIdx]));
					i += sentinelMatch.Length;
					continue;
				}
			}

			// Inline backtick code `...`
			if (ch == '`') {
				int endTick = text.IndexOf('`', i + 1);
				if (endTick > i + 1) {
					FlushLiteral();
					string code = RestoreNoDText(text[(i + 1)..endTick], noDTextStore);
					CurrentList().Add(new DTextCodeInline(code));
					i = endTick + 1;
					continue;
				}
			}

			// BBCode tags [...]
			if (ch == '[') {
				// Inline [code]...[/code]
				if (MatchPrefixIgnoreCase(text, i, "[code]")) {
					int closeIdx = text.IndexOf("[/code]", i + 6, StringComparison.OrdinalIgnoreCase);
					if (closeIdx >= 0) {
						FlushLiteral();
						string code = RestoreNoDText(text[(i + 6)..closeIdx], noDTextStore);
						CurrentList().Add(new DTextCodeInline(code));
						i = closeIdx + 7;
						continue;
					}
				}

				// Wiki link [[target]] or [[target|label]]
				if (i + 1 < len && text[i + 1] == '[') {
					int closeWiki = text.IndexOf("]]", i + 2, StringComparison.Ordinal);
					if (closeWiki > i + 2) {
						string inner = text[(i + 2)..closeWiki];
						if (!inner.Contains('[') && !inner.Contains('\n')) {
							FlushLiteral();
							CurrentList().Add(BuildWikiLink(inner, noDTextStore));
							i = closeWiki + 2;
							continue;
						}
					}
				}

				// Closing tags
				if (i + 1 < len && text[i + 1] == '/') {
					int closeBracket = text.IndexOf(']', i + 2);
					if (closeBracket > i + 2 && closeBracket - i <= 16) {
						string rawClose = text[(i + 2)..closeBracket].ToLowerInvariant();
						string canonical = rawClose == "sp" ? "spoiler" : rawClose;
						if (canonical is "b" or "i" or "u" or "s" or "sup" or "sub" or "tn" or "spoiler" or "color" or "url") {
							bool hasMatch = false;
							foreach (InlineFrame f in stack) {
								if (string.Equals(f.TagName, canonical, StringComparison.OrdinalIgnoreCase)) {
									hasMatch = true;
									break;
								}
							}
							if (hasMatch) {
								TryCloseTag(canonical);
								i = closeBracket + 1;
								continue;
							}
						}
					}
				}

				// Simple opening style tags
				if (TryMatchSimpleOpenTag(text, i, out string matchedTag, out DTextStyleKind styleKind, out int tagLen)) {
					FlushLiteral();
					stack.Push(InlineFrame.ForStyle(matchedTag, styleKind));
					i += tagLen;
					continue;
				}

				// [spoiler], [spoiler=Label], [sp]
				Match spoilerMatch = SpoilerOpenRegex().Match(text[i..]);
				if (spoilerMatch.Success) {
					FlushLiteral();
					string? title = spoilerMatch.Groups["title"].Success
						? RestoreNoDText(spoilerMatch.Groups["title"].Value.Trim(), noDTextStore)
						: null;
					stack.Push(InlineFrame.ForSpoiler(string.IsNullOrWhiteSpace(title) ? null : title));
					i += spoilerMatch.Length;
					continue;
				}
				if (MatchPrefixIgnoreCase(text, i, "[sp]")) {
					FlushLiteral();
					stack.Push(InlineFrame.ForSpoiler(null));
					i += 4;
					continue;
				}

				// [color=...]
				Match colorMatch = ColorOpenRegex().Match(text[i..]);
				if (colorMatch.Success) {
					FlushLiteral();
					string spec = colorMatch.Groups["spec"].Value.Trim();
					stack.Push(InlineFrame.ForColor(ParseColorSpec(spec)));
					i += colorMatch.Length;
					continue;
				}

				// [url=...]label[/url]
				Match urlOpenMatch = BbCodeUrlOpenRegex().Match(text[i..]);
				if (urlOpenMatch.Success) {
					string urlTarget = RestoreNoDText(urlOpenMatch.Groups["url"].Value.Trim(), noDTextStore);
					FlushLiteral();
					stack.Push(InlineFrame.ForUrl(DTextUrlClassifier.ClassifyUrl(urlTarget)));
					i += urlOpenMatch.Length;
					continue;
				}

				// [url]https://...[/url]
				Match bareBbUrl = BbCodeUrlBareOpenRegex().Match(text[i..]);
				if (bareBbUrl.Success) {
					int closeUrl = text.IndexOf("[/url]", i + bareBbUrl.Length, StringComparison.OrdinalIgnoreCase);
					if (closeUrl > i + bareBbUrl.Length) {
						string urlTarget = RestoreNoDText(text[(i + bareBbUrl.Length)..closeUrl].Trim(), noDTextStore);
						FlushLiteral();
						CurrentList().Add(new DTextLinkInline(DTextUrlClassifier.ClassifyUrl(urlTarget), [new DTextTextInline(urlTarget)]));
						i = closeUrl + 6;
						continue;
					}
				}
			}

			// Search link {{tags}} or {{tags|label}}
			if (ch == '{' && i + 1 < len && text[i + 1] == '{') {
				int closeSearch = text.IndexOf("}}", i + 2, StringComparison.Ordinal);
				if (closeSearch > i + 2) {
					string inner = text[(i + 2)..closeSearch];
					if (!inner.Contains('\n')) {
						FlushLiteral();
						CurrentList().Add(BuildSearchLink(inner, noDTextStore));
						i = closeSearch + 2;
						continue;
					}
				}
			}

			// Textile link "Label":url or "Label":[url]
			if (ch == '"') {
				Match textileMatch = TextileLinkRegex().Match(text[i..]);
				if (textileMatch.Success) {
					string label = textileMatch.Groups["label"].Value;
					string rawUrl;
					int consumedLen = textileMatch.Length;
					if (textileMatch.Groups["bracketUrl"].Success) {
						rawUrl = textileMatch.Groups["bracketUrl"].Value;
					} else {
						string rawPlain = textileMatch.Groups["plainUrl"].Value;
						rawUrl = TrimTrailingUrlPunctuation(rawPlain);
						consumedLen = textileMatch.Length - (rawPlain.Length - rawUrl.Length);
					}
					string restoredUrl = RestoreNoDText(rawUrl, noDTextStore);
					DTextLinkTarget target = DTextUrlClassifier.ClassifyUrl(restoredUrl);
					FlushLiteral();
					CurrentList().Add(new DTextLinkInline(target, ParseInlines(label, noDTextStore)));
					i += consumedLen;
					continue;
				}
			}

			// Angle-bracket URL <https://...>
			if (ch == '<') {
				Match angleMatch = AngleUrlRegex().Match(text[i..]);
				if (angleMatch.Success) {
					string restoredUrl = RestoreNoDText(angleMatch.Groups["url"].Value, noDTextStore);
					DTextLinkTarget target = DTextUrlClassifier.ClassifyUrl(restoredUrl);
					FlushLiteral();
					CurrentList().Add(new DTextLinkInline(target, [new DTextTextInline(restoredUrl)]));
					i += angleMatch.Length;
					continue;
				}
			}

			// Bare URL https://... or http://...
			if ((ch == 'h' || ch == 'H') && IsWordBoundaryBefore(text, i)) {
				Match bareMatch = BareUrlRegex().Match(text[i..]);
				if (bareMatch.Success) {
					string rawUrl = bareMatch.Groups["url"].Value;
					string trimmedUrl = TrimTrailingUrlPunctuation(rawUrl);
					if (trimmedUrl.Length > "https://".Length - 1) {
						string restoredUrl = RestoreNoDText(trimmedUrl, noDTextStore);
						DTextLinkTarget target = DTextUrlClassifier.ClassifyUrl(restoredUrl);
						FlushLiteral();
						CurrentList().Add(new DTextLinkInline(target, [new DTextTextInline(restoredUrl)]));
						i += trimmedUrl.Length;
						continue;
					}
				}
			}

			// @username mention
			if (ch == '@' && IsMentionBoundaryBefore(text, i)) {
				Match mentionMatch = MentionRegex().Match(text[i..]);
				if (mentionMatch.Success) {
					string username = mentionMatch.Groups["user"].Value;
					string relPath = $"/users?name={Uri.EscapeDataString(username)}";
					DTextLinkTarget target = new(DTextLinkKind.SiteRelativeWeb, relPath, RelativePath: relPath);
					FlushLiteral();
					CurrentList().Add(new DTextLinkInline(target, [new DTextTextInline(mentionMatch.Value)]));
					i += mentionMatch.Length;
					continue;
				}
			}

			// Shortcodes (thumb #123, post #123, e6#123, pool #123, set #123, comment #123, ...)
			if (IsWordBoundaryBefore(text, i) && ch is 't' or 'T' or 'p' or 'P' or 'e' or 'E' or 's' or 'S' or 'c' or 'C' or 'f' or 'F' or 'b' or 'B' or 'r' or 'R' or 'u' or 'U') {
				Match scMatch = ShortcodeRegex().Match(text[i..]);
				if (scMatch.Success) {
					int endPos = i + scMatch.Length;
					if (endPos >= len || !char.IsDigit(text[endPos])) {
						DTextInline? scInline = BuildShortcodeInline(scMatch);
						if (scInline != null) {
							FlushLiteral();
							CurrentList().Add(scInline);
							i = endPos;
							continue;
						}
					}
				}
			}

			literal.Append(ch);
			i++;
		}

		FlushLiteral();

		// Auto-close any unclosed inline frames cleanly so content is never lost.
		while (stack.Count > 0) {
			CloseFrame();
		}

		return root;
	}

	private static DTextInline BuildWikiLink(string inner, List<string> noDTextStore) {
		string rawTarget;
		string displayLabel;
		int pipeIdx = inner.IndexOf('|');
		if (pipeIdx >= 0) {
			rawTarget = RestoreNoDText(inner[..pipeIdx].Trim(), noDTextStore);
			string explicitLabel = RestoreNoDText(inner[(pipeIdx + 1)..].Trim(), noDTextStore);
			if (explicitLabel.Length == 0) {
				// Pipe trick: [[amaterasu_(okami)|]] -> "amaterasu"
				string cleaned = StripAnchor(rawTarget).Replace('_', ' ').Trim();
				int parenIdx = cleaned.IndexOf(" (", StringComparison.Ordinal);
				displayLabel = parenIdx > 0 ? cleaned[..parenIdx].Trim() : cleaned;
			} else {
				displayLabel = explicitLabel;
			}
		} else {
			rawTarget = RestoreNoDText(inner.Trim(), noDTextStore);
			displayLabel = StripAnchor(rawTarget).Replace('_', ' ').Trim();
		}

		string normalizedTag = DTextUrlClassifier.NormalizeTag(rawTarget);
		DTextLinkTarget target = new(
			DTextLinkKind.Wiki,
			$"/wiki_pages/{Uri.EscapeDataString(normalizedTag)}",
			Tags: normalizedTag.Length > 0 ? [normalizedTag] : null,
			RelativePath: $"/wiki_pages/{Uri.EscapeDataString(normalizedTag)}");
		return new DTextLinkInline(target, [new DTextTextInline(displayLabel.Length > 0 ? displayLabel : rawTarget)]);
	}

	private static DTextInline BuildSearchLink(string inner, List<string> noDTextStore) {
		string rawQuery;
		string displayLabel;
		int pipeIdx = inner.IndexOf('|');
		if (pipeIdx >= 0) {
			rawQuery = RestoreNoDText(inner[..pipeIdx].Trim(), noDTextStore);
			string explicitLabel = RestoreNoDText(inner[(pipeIdx + 1)..].Trim(), noDTextStore);
			displayLabel = explicitLabel.Length > 0 ? explicitLabel : rawQuery;
		} else {
			rawQuery = RestoreNoDText(inner.Trim(), noDTextStore);
			displayLabel = rawQuery;
		}

		string[] tags = rawQuery.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		string relPath = $"/posts?tags={Uri.EscapeDataString(string.Join(' ', tags))}";
		DTextLinkTarget target = new(
			DTextLinkKind.TagSearch,
			relPath,
			Tags: tags,
			RelativePath: relPath);
		return new DTextLinkInline(target, [new DTextTextInline(displayLabel)]);
	}

	private static DTextInline? BuildShortcodeInline(Match match) {
		string display = match.Value;

		if (match.Groups["thumbId"].Success && int.TryParse(match.Groups["thumbId"].Value, out int thumbId) && thumbId > 0) {
			return new DTextThumbInline(thumbId);
		}
		if (match.Groups["postId"].Success && int.TryParse(match.Groups["postId"].Value, out int postId) && postId > 0) {
			return new DTextLinkInline(new DTextLinkTarget(DTextLinkKind.Post, $"/posts/{postId}", TargetId: postId, RelativePath: $"/posts/{postId}"), [new DTextTextInline(display)]);
		}
		if (match.Groups["poolId"].Success && int.TryParse(match.Groups["poolId"].Value, out int poolId) && poolId > 0) {
			return new DTextLinkInline(new DTextLinkTarget(DTextLinkKind.Pool, $"/pools/{poolId}", TargetId: poolId, RelativePath: $"/pools/{poolId}"), [new DTextTextInline(display)]);
		}
		if (match.Groups["setId"].Success && int.TryParse(match.Groups["setId"].Value, out int setId) && setId > 0) {
			return new DTextLinkInline(new DTextLinkTarget(DTextLinkKind.Set, $"/post_sets/{setId}", TargetId: setId, RelativePath: $"/post_sets/{setId}"), [new DTextTextInline(display)]);
		}
		if (match.Groups["relKind"].Success && int.TryParse(match.Groups["relId"].Value, out int relId) && relId > 0) {
			string kind = match.Groups["relKind"].Value.ToLowerInvariant();
			string relPath = kind switch {
				"comment" => $"/comments/{relId}",
				"topic" => $"/forum_topics/{relId}",
				"forum" => $"/forum_posts/{relId}",
				"blip" => $"/blips/{relId}",
				"takedown" => $"/takedowns/{relId}",
				"ticket" => $"/tickets/{relId}",
				"record" => $"/user_feedbacks/{relId}",
				"user" => $"/users/{relId}",
				_ => string.Empty,
			};
			if (relPath.Length > 0) {
				return new DTextLinkInline(new DTextLinkTarget(DTextLinkKind.SiteRelativeWeb, relPath, TargetId: relId, RelativePath: relPath), [new DTextTextInline(display)]);
			}
		}
		return null;
	}

	private static DTextColorSpec ParseColorSpec(string spec) {
		string lower = spec.ToLowerInvariant();
		return lower switch {
			"artist" or "artists" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Artists),
			"character" or "characters" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Characters),
			"copyright" or "copyrights" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Copyrights),
			"species" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Species),
			"general" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.General),
			"meta" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Meta),
			"lore" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Lore),
			"invalid" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Invalid),
			"contributor" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Contributor),
			"director" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Director),
			"franchise" => new DTextColorSpec(DTextColorKind.TagCategory, spec, E621TagCategory.Franchise),
			_ => new DTextColorSpec(DTextColorKind.HexOrNamed, spec),
		};
	}

	private static bool TryMatchSimpleOpenTag(string text, int index, out string tagName, out DTextStyleKind styleKind, out int length) {
		if (MatchPrefixIgnoreCase(text, index, "[b]")) {
			tagName = "b";
			styleKind = DTextStyleKind.Bold;
			length = 3;
			return true;
		}
		if (MatchPrefixIgnoreCase(text, index, "[i]")) {
			tagName = "i";
			styleKind = DTextStyleKind.Italic;
			length = 3;
			return true;
		}
		if (MatchPrefixIgnoreCase(text, index, "[u]")) {
			tagName = "u";
			styleKind = DTextStyleKind.Underline;
			length = 3;
			return true;
		}
		if (MatchPrefixIgnoreCase(text, index, "[s]")) {
			tagName = "s";
			styleKind = DTextStyleKind.Strikethrough;
			length = 3;
			return true;
		}
		if (MatchPrefixIgnoreCase(text, index, "[sup]")) {
			tagName = "sup";
			styleKind = DTextStyleKind.Superscript;
			length = 5;
			return true;
		}
		if (MatchPrefixIgnoreCase(text, index, "[sub]")) {
			tagName = "sub";
			styleKind = DTextStyleKind.Subscript;
			length = 5;
			return true;
		}
		if (MatchPrefixIgnoreCase(text, index, "[tn]")) {
			tagName = "tn";
			styleKind = DTextStyleKind.TranslationNote;
			length = 4;
			return true;
		}

		tagName = string.Empty;
		styleKind = default;
		length = 0;
		return false;
	}

	private static bool MatchPrefixIgnoreCase(string text, int index, string prefix) =>
		index + prefix.Length <= text.Length
		&& string.Compare(text, index, prefix, 0, prefix.Length, StringComparison.OrdinalIgnoreCase) == 0;

	private static bool IsWordBoundaryBefore(string text, int index) {
		if (index == 0) {
			return true;
		}
		char prev = text[index - 1];
		return !char.IsLetterOrDigit(prev) && prev != '_' && prev != '/';
	}

	private static bool IsMentionBoundaryBefore(string text, int index) {
		if (index == 0) {
			return true;
		}
		char prev = text[index - 1];
		return char.IsWhiteSpace(prev) || prev is '(' or '[' or '{' or '"' or '\'' or ',' or ';' or ':';
	}

	private static string TrimTrailingUrlPunctuation(string url) {
		int end = url.Length;
		while (end > 0) {
			char last = url[end - 1];
			if (last is ',' or '.' or ';' or ':' or '!' or '?' or '\'') {
				end--;
				continue;
			}
			if (last == ')') {
				int openParens = 0;
				int closeParens = 0;
				for (int k = 0; k < end; k++) {
					if (url[k] == '(') {
						openParens++;
					} else if (url[k] == ')') {
						closeParens++;
					}
				}
				if (closeParens > openParens) {
					end--;
					continue;
				}
			}
			if (last == ']') {
				int openBrackets = 0;
				int closeBrackets = 0;
				for (int k = 0; k < end; k++) {
					if (url[k] == '[') {
						openBrackets++;
					} else if (url[k] == ']') {
						closeBrackets++;
					}
				}
				if (closeBrackets > openBrackets) {
					end--;
					continue;
				}
			}
			break;
		}
		return url[..end];
	}

	private static string StripAnchor(string target) {
		int hashIdx = target.IndexOf('#');
		return hashIdx >= 0 ? target[..hashIdx] : target;
	}

	private static string RestoreNoDText(string text, List<string> noDTextStore) {
		if (noDTextStore.Count == 0 || !text.Contains('\uE000')) {
			return text;
		}
		return NoDTextSentinelRegex().Replace(text, match => {
			if (int.TryParse(match.Groups["idx"].Value, out int idx) && idx >= 0 && idx < noDTextStore.Count) {
				return noDTextStore[idx];
			}
			return match.Value;
		});
	}

	private sealed class InlineFrame {
		public string TagName { get; }
		public List<DTextInline> Children { get; } = [];
		private readonly Func<List<DTextInline>, DTextInline> factory;

		private InlineFrame(string tagName, Func<List<DTextInline>, DTextInline> factory) {
			TagName = tagName;
			this.factory = factory;
		}

		public DTextInline Build() => factory(Children);

		public static InlineFrame ForStyle(string tagName, DTextStyleKind style) =>
			new(tagName, children => new DTextSpanInline(style, children));

		public static InlineFrame ForSpoiler(string? customTitle) =>
			new("spoiler", children => new DTextSpoilerInline(customTitle, children));

		public static InlineFrame ForColor(DTextColorSpec color) =>
			new("color", children => new DTextColorInline(color, children));

		public static InlineFrame ForUrl(DTextLinkTarget target) =>
			new("url", children => new DTextLinkInline(target, children.Count > 0 ? children : [new DTextTextInline(target.DisplayUrl)]));
	}
}
