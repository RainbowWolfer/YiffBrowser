using System.IO;
using System.Security.Cryptography;
using System.Text;
using YiffBrowser.BaseFramework.Helpers;
using YiffBrowser.BaseFramework.Models;
using YiffBrowser.E621.Enums;
using YiffBrowser.E621.Models.E621;

namespace YiffBrowser.E621.Helpers;

internal static class DownloadedPostSnapshotMapper {
	public static DownloadedPostSnapshot ToSnapshot(E621Post post) {
		ArgumentNullException.ThrowIfNull(post);

		Tags? srcTags = post.Tags;
		DownloadedPostTagsSnapshot? tagsSnapshot = srcTags == null
			? null
			: new DownloadedPostTagsSnapshot {
				Artist = CopyNonEmpty(srcTags.Artist),
				Director = CopyNonEmpty(srcTags.Director),
				Contributor = CopyNonEmpty(srcTags.Contributor),
				Copyright = CopyNonEmpty(srcTags.Copyright),
				Franchise = CopyNonEmpty(srcTags.Franchise),
				Character = CopyNonEmpty(srcTags.Character),
				Species = CopyNonEmpty(srcTags.Species),
				Lore = CopyNonEmpty(srcTags.Lore),
				General = CopyNonEmpty(srcTags.General),
				Meta = CopyNonEmpty(srcTags.Meta),
			};

		return new DownloadedPostSnapshot {
			PostId = post.ID,
			Rating = FormatRatingCode(post.Rating),
			Score = post.Score?.Total ?? 0,
			FavCount = post.FavCount,
			Width = post.File?.Width ?? 0,
			Height = post.File?.Height ?? 0,
			FileSize = post.File?.Size ?? 0,
			Ext = DownloadedFileRecord.NormalizeExtension(post.File?.Ext),
			Duration = post.Duration,
			PostCreatedAt = post.CreatedAt,
			RemoteFileUrl = post.File?.URL,
			RemoteSampleUrl = post.Sample?.URL,
			RemotePreviewUrl = post.Preview?.URL,
			Description = string.IsNullOrWhiteSpace(post.Description) ? null : post.Description,
			ParentId = post.Relationships?.ParentId,
			Pools = post.Pools is { Count: > 0 } ? [.. post.Pools] : null,
			Sources = post.Sources is { Count: > 0 } ? [.. post.Sources] : null,
			Tags = tagsSnapshot,
		};
	}

	public static E621Post ToLocalE621Post(DownloadedFileRecord record, string downloadRootFolder) {
		ArgumentNullException.ThrowIfNull(record);

		string fullLocalPath = string.IsNullOrWhiteSpace(downloadRootFolder) || string.IsNullOrWhiteSpace(record.RelativePath)
			? string.Empty
			: Path.GetFullPath(Path.Combine(downloadRootFolder, record.RelativePath));

		string ext = !string.IsNullOrWhiteSpace(record.Ext)
			? DownloadedFileRecord.NormalizeExtension(record.Ext)
			: DownloadedFileRecord.NormalizeExtension(record.FileName);

		string fileUrl = !string.IsNullOrWhiteSpace(fullLocalPath)
			? new Uri(fullLocalPath).AbsoluteUri
			: (record.RemoteFileUrl ?? string.Empty);

		string? existingThumb = DownloadThumbnailHelper.TryGetExistingThumbnailPath(downloadRootFolder, record.Site, record.ItemId);
		string previewUrl;
		if (!string.IsNullOrWhiteSpace(existingThumb)) {
			previewUrl = new Uri(existingThumb).AbsoluteUri;
		} else if (!string.IsNullOrWhiteSpace(fullLocalPath) && DownloadThumbnailHelper.IsSupportedImageFile(fullLocalPath)) {
			previewUrl = new Uri(fullLocalPath).AbsoluteUri + "#thumb";
		} else if (!string.IsNullOrWhiteSpace(record.RemotePreviewUrl)) {
			previewUrl = record.RemotePreviewUrl!;
		} else if (!string.IsNullOrWhiteSpace(record.RemoteSampleUrl)) {
			previewUrl = record.RemoteSampleUrl!;
		} else {
			previewUrl = fileUrl;
		}

		int resolvedId = record.PostId > 0
			? record.PostId
			: (int.TryParse(record.ItemId, out int parsedId) && parsedId > 0
				? parsedId
				: ComputeSyntheticPostId(record.Id));

		DownloadedPostTagsSnapshot? ts = record.TagsSnapshot;
		Tags tags = new() {
			Artist = ts?.Artist is { Count: > 0 } ? [.. ts.Artist] : [],
			Director = ts?.Director is { Count: > 0 } ? [.. ts.Director] : [],
			Contributor = ts?.Contributor is { Count: > 0 } ? [.. ts.Contributor] : [],
			Copyright = ts?.Copyright is { Count: > 0 } ? [.. ts.Copyright] : [],
			Franchise = ts?.Franchise is { Count: > 0 } ? [.. ts.Franchise] : [],
			Character = ts?.Character is { Count: > 0 } ? [.. ts.Character] : [],
			Species = ts?.Species is { Count: > 0 } ? [.. ts.Species] : [],
			Lore = ts?.Lore is { Count: > 0 } ? [.. ts.Lore] : [],
			General = ts?.General is { Count: > 0 } ? [.. ts.General] : [],
			Meta = ts?.Meta is { Count: > 0 } ? [.. ts.Meta] : [],
		};

		// If no metadata snapshot exists yet, infer a folder tag when grouped into an artist/tag subfolder so basic local search works immediately.
		if (!record.HasMetadataSnapshot && !string.IsNullOrWhiteSpace(record.SubFolder)) {
			string folderLeaf = Path.GetFileName(record.SubFolder);
			if (!string.IsNullOrWhiteSpace(folderLeaf) && !folderLeaf.Contains(' ')) {
				tags.General.Add(folderLeaf.ToLowerInvariant());
			}
		}

		E621Rating rating = ParseRatingCode(record.Rating);

		return new E621Post {
			ID = resolvedId,
			CreatedAt = record.PostCreatedAt ?? record.DownloadedAt,
			UpdatedAt = record.DownloadedAt,
			Rating = rating,
			FavCount = record.FavCount,
			Description = record.Description,
			Duration = record.Duration,
			Pools = record.Pools is { Count: > 0 } ? [.. record.Pools] : [],
			Sources = record.Sources is { Count: > 0 } ? [.. record.Sources] : [],
			Relationships = record.ParentId is int pid and > 0
				? new Relationships { ParentId = pid }
				: null,
			Score = new Score {
				Up = Math.Max(0, record.Score),
				Down = Math.Min(0, record.Score),
				Total = record.Score,
			},
			File = new Models.E621.File {
				Width = record.Width,
				Height = record.Height,
				Ext = ext,
				Size = record.FileSize,
				Md5 = record.Md5,
				URL = fileUrl,
			},
			Preview = new Preview {
				Width = record.Width > 0 ? Math.Min(360, record.Width) : 360,
				Height = record.Height > 0 ? Math.Min(360, record.Height) : 360,
				URL = previewUrl,
			},
			Sample = new Sample {
				Has = true,
				Width = record.Width > 0 ? Math.Min(360, record.Width) : 360,
				Height = record.Height > 0 ? Math.Min(360, record.Height) : 360,
				URL = previewUrl,
			},
			Tags = tags,
			IsLocalLibraryPost = true,
			LocalRecordId = record.Id,
			LocalSiteHost = record.Site,
			LocalFilePath = fullLocalPath,
			LocalSubFolder = record.SubFolder,
			LocalDownloadedAt = record.DownloadedAt,
			HasOfflineMetadata = record.HasMetadataSnapshot,
			RemoteFallbackImageUrl = record.RemoteSampleUrl ?? record.RemotePreviewUrl ?? record.RemoteFileUrl,
		};
	}

	public static E621Post ToRemoteE621Post(DownloadedPostSnapshot snapshot, string? attributionLabel = null, bool isUnseen = false) {
		ArgumentNullException.ThrowIfNull(snapshot);

		DownloadedPostTagsSnapshot? ts = snapshot.Tags;
		Tags tags = new() {
			Artist = ts?.Artist is { Count: > 0 } ? [.. ts.Artist] : [],
			Director = ts?.Director is { Count: > 0 } ? [.. ts.Director] : [],
			Contributor = ts?.Contributor is { Count: > 0 } ? [.. ts.Contributor] : [],
			Copyright = ts?.Copyright is { Count: > 0 } ? [.. ts.Copyright] : [],
			Franchise = ts?.Franchise is { Count: > 0 } ? [.. ts.Franchise] : [],
			Character = ts?.Character is { Count: > 0 } ? [.. ts.Character] : [],
			Species = ts?.Species is { Count: > 0 } ? [.. ts.Species] : [],
			Lore = ts?.Lore is { Count: > 0 } ? [.. ts.Lore] : [],
			General = ts?.General is { Count: > 0 } ? [.. ts.General] : [],
			Meta = ts?.Meta is { Count: > 0 } ? [.. ts.Meta] : [],
		};

		string? fileUrl = snapshot.RemoteFileUrl ?? snapshot.RemoteSampleUrl ?? snapshot.RemotePreviewUrl;
		string? sampleUrl = snapshot.RemoteSampleUrl ?? snapshot.RemoteFileUrl ?? snapshot.RemotePreviewUrl;
		string? previewUrl = snapshot.RemotePreviewUrl ?? snapshot.RemoteSampleUrl ?? snapshot.RemoteFileUrl;
		string ext = DownloadedFileRecord.NormalizeExtension(snapshot.Ext);

		return new E621Post {
			ID = snapshot.PostId,
			CreatedAt = snapshot.PostCreatedAt,
			UpdatedAt = snapshot.PostCreatedAt,
			Rating = ParseRatingCode(snapshot.Rating),
			FavCount = snapshot.FavCount,
			Description = snapshot.Description,
			Duration = snapshot.Duration,
			Pools = snapshot.Pools is { Count: > 0 } ? [.. snapshot.Pools] : [],
			Sources = snapshot.Sources is { Count: > 0 } ? [.. snapshot.Sources] : [],
			Relationships = snapshot.ParentId is int pid and > 0
				? new Relationships { ParentId = pid }
				: null,
			Score = new Score {
				Up = Math.Max(0, snapshot.Score),
				Down = Math.Min(0, snapshot.Score),
				Total = snapshot.Score,
			},
			File = new Models.E621.File {
				Width = snapshot.Width,
				Height = snapshot.Height,
				Ext = ext,
				Size = snapshot.FileSize,
				URL = fileUrl,
			},
			Sample = new Sample {
				Has = !string.IsNullOrWhiteSpace(sampleUrl),
				Width = snapshot.Width,
				Height = snapshot.Height,
				URL = sampleUrl,
			},
			Preview = new Preview {
				Width = snapshot.Width > 0 ? Math.Min(360, snapshot.Width) : 250,
				Height = snapshot.Height > 0 ? Math.Min(360, snapshot.Height) : 250,
				URL = previewUrl,
			},
			Tags = tags,
			SubscriptionSourceLabel = attributionLabel,
			IsSubscriptionUnseen = isUnseen,
		};
	}

	/// <summary>
	/// Parses a <c>.txt</c> tag sidecar written by <c>E621PostDownloadable.BuildTagSidecarText</c>
	/// (or standard Hydrus/Danbooru one-tag-per-line sidecars) into a <see cref="DownloadedPostSnapshot"/>.
	/// </summary>
	public static DownloadedPostSnapshot? TryParseSidecarText(string? text, int postId = 0, string? ext = null, long fileSize = 0) {
		if (string.IsNullOrWhiteSpace(text)) {
			return null;
		}

		DownloadedPostTagsSnapshot tags = new() {
			Artist = [],
			Contributor = [],
			Copyright = [],
			Character = [],
			Species = [],
			Lore = [],
			General = [],
			Meta = [],
		};
		string? rating = null;
		int added = 0;

		foreach (string rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
			if (rawLine.Length == 0 || rawLine.StartsWith('#')) {
				continue;
			}

			int colon = rawLine.IndexOf(':');
			if (colon > 0 && colon < rawLine.Length - 1) {
				string prefix = rawLine[..colon].Trim().ToLowerInvariant();
				string val = rawLine[(colon + 1)..].Trim().ToLowerInvariant();
				if (val.Length == 0) {
					continue;
				}

				switch (prefix) {
					case "rating":
						rating = val[0] switch {
							'e' => "e",
							'q' => "q",
							_ => "s",
						};
						continue;
					case "artist":
					case "creator":
					case "director":
						AddUnique(tags.Artist!, val);
						added++;
						continue;
					case "contributor":
						AddUnique(tags.Contributor!, val);
						added++;
						continue;
					case "copyright":
					case "series":
					case "franchise":
						AddUnique(tags.Copyright!, val);
						added++;
						continue;
					case "character":
						AddUnique(tags.Character!, val);
						added++;
						continue;
					case "species":
						AddUnique(tags.Species!, val);
						added++;
						continue;
					case "lore":
						AddUnique(tags.Lore!, val);
						added++;
						continue;
					case "meta":
						AddUnique(tags.Meta!, val);
						added++;
						continue;
				}
			}

			AddUnique(tags.General!, rawLine.ToLowerInvariant());
			added++;
		}

		if (added == 0 && rating == null) {
			return null;
		}

		return new DownloadedPostSnapshot {
			PostId = postId,
			Rating = rating ?? "s",
			Ext = DownloadedFileRecord.NormalizeExtension(ext),
			FileSize = fileSize,
			Tags = tags,
		};
	}

	public static string FormatRatingCode(E621Rating rating) => rating switch {
		E621Rating.Explicit => "e",
		E621Rating.Questionable => "q",
		_ => "s",
	};

	public static E621Rating ParseRatingCode(string? rating) {
		if (string.IsNullOrWhiteSpace(rating)) {
			return E621Rating.Safe;
		}
		return char.ToLowerInvariant(rating.Trim()[0]) switch {
			'e' => E621Rating.Explicit,
			'q' => E621Rating.Questionable,
			_ => E621Rating.Safe,
		};
	}

	public static int ComputeSyntheticPostId(string compositeKey) {
		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(compositeKey ?? string.Empty));
		uint raw = BitConverter.ToUInt32(hash, 0);
		// Map into [1_800_000_000 .. 2_140_000_000] so synthetic IDs are positive and never collide with real e621 post IDs.
		return 1_800_000_000 + (int)(raw % 340_000_000u);
	}

	private static List<string>? CopyNonEmpty(List<string>? items) {
		if (items is not { Count: > 0 }) {
			return null;
		}

		List<string> result = [];
		foreach (string item in items) {
			if (!string.IsNullOrWhiteSpace(item)) {
				result.Add(item.Trim());
			}
		}
		return result.Count > 0 ? result : null;
	}

	private static void AddUnique(List<string> list, string item) {
		if (!list.Contains(item, StringComparer.OrdinalIgnoreCase)) {
			list.Add(item);
		}
	}
}
