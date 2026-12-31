using YiffBrowser.BaseFramework.Models;
using YiffBrowser.BaseFramework.Services;

namespace YiffBrowser.BaseFramework.Interfaces;

public interface IDownloadable {
	string DownloadUrl { get; }
	string TargetFileName { get; }
	string? PreviewUrl { get; }

	/// <summary>Optional subdirectory under the destination folder (e.g. grouping by tags/authors).</summary>
	string? SubDirectory => null;

	/// <summary>Site host used by the download-folder index (e.g. e621.net).</summary>
	string? IndexSite => null;

	/// <summary>Stable item id for the download-folder index (e.g. post id).</summary>
	string? IndexItemId => null;

	/// <summary>Optional content hash for the download-folder index.</summary>
	string? IndexMd5 => null;

	/// <summary>Optional offline post metadata snapshot persisted into <c>.yiffbrowser/index.db</c>.</summary>
	DownloadedPostSnapshot? IndexMetadata => null;

	/// <summary>Optional disk/memory media cache key allowing instant completion without re-downloading.</summary>
	MediaCacheKey? CacheKey => null;

	/// <summary>Optional expected full byte length (0 when unknown).</summary>
	long ExpectedFileSize => 0;

	/// <summary>Optional UTF-8 text content written to a matching <c>.txt</c> sidecar file alongside the downloaded media.</summary>
	string? SidecarTextContent => null;
}
