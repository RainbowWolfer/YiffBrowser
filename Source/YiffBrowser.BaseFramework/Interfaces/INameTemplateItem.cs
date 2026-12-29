namespace YiffBrowser.BaseFramework.Interfaces;

public interface INameTemplateItem {
	string Site { get; }
	string Id { get; }
	string Md5 { get; }
	IEnumerable<string> Authors { get; }
	string Extension { get; }
	string Rating => string.Empty;
	int Score => 0;
	string Pool => string.Empty;
	int Width => 0;
	int Height => 0;
	DateTime? CreatedAt => null;
}
