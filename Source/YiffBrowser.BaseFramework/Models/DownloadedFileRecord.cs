using LiteDB;
using Newtonsoft.Json;
using System.IO;

namespace YiffBrowser.BaseFramework.Models;

[JsonObject]
public class DownloadedPostTagsSnapshot {
	public List<string>? Artist { get; set; }
	public List<string>? Director { get; set; }
	public List<string>? Contributor { get; set; }
	public List<string>? Copyright { get; set; }
	public List<string>? Franchise { get; set; }
	public List<string>? Character { get; set; }
	public List<string>? Species { get; set; }
	public List<string>? Lore { get; set; }
	public List<string>? General { get; set; }
	public List<string>? Meta { get; set; }

	public DownloadedPostTagsSnapshot Clone() => new() {
		Artist = CloneList(Artist),
		Director = CloneList(Director),
		Contributor = CloneList(Contributor),
		Copyright = CloneList(Copyright),
		Franchise = CloneList(Franchise),
		Character = CloneList(Character),
		Species = CloneList(Species),
		Lore = CloneList(Lore),
		General = CloneList(General),
		Meta = CloneList(Meta),
	};

	private static List<string>? CloneList(List<string>? source) =>
		source is { Count: > 0 } ? [.. source] : null;
}

[JsonObject]
public class DownloadedPostSnapshot {
	public int PostId { get; set; }
	public string? Rating { get; set; }
	public int Score { get; set; }
	public int FavCount { get; set; }
	public int Width { get; set; }
	public int Height { get; set; }
	public long FileSize { get; set; }
	public string? Ext { get; set; }
	public string? Duration { get; set; }
	public DateTime? PostCreatedAt { get; set; }
	public string? RemoteFileUrl { get; set; }
	public string? RemoteSampleUrl { get; set; }
	public string? RemotePreviewUrl { get; set; }
	public string? Description { get; set; }
	public int? ParentId { get; set; }
	public List<int>? Pools { get; set; }
	public List<string>? Sources { get; set; }
	public DownloadedPostTagsSnapshot? Tags { get; set; }
}

/// <summary>One downloaded file entry stored in {downloadRoot}/.yiffbrowser/index.db.</summary>
public class DownloadedFileRecord {
	/// <summary>Composite id: "{site}|{itemId}" for stable upserts.</summary>
	[BsonId]
	public string Id { get; set; } = string.Empty;

	public string Site { get; set; } = string.Empty;

	public string ItemId { get; set; } = string.Empty;

	public int PostId { get; set; }

	public string? Md5 { get; set; }

	public string FileName { get; set; } = string.Empty;

	/// <summary>Path relative to the download root folder.</summary>
	public string RelativePath { get; set; } = string.Empty;

	/// <summary>Normalized immediate or nested directory relative to the download root (empty string for root files).</summary>
	public string SubFolder { get; set; } = string.Empty;

	public DateTime DownloadedAt { get; set; }

	public long FileSize { get; set; }

	public int Width { get; set; }

	public int Height { get; set; }

	public string? Ext { get; set; }

	/// <summary>Compact rating code: "s", "q", or "e".</summary>
	public string? Rating { get; set; }

	public int Score { get; set; }

	public int FavCount { get; set; }

	public DateTime? PostCreatedAt { get; set; }

	public string? Duration { get; set; }

	public string? RemoteFileUrl { get; set; }

	public string? RemoteSampleUrl { get; set; }

	public string? RemotePreviewUrl { get; set; }

	public string? Description { get; set; }

	public int? ParentId { get; set; }

	public List<int>? Pools { get; set; }

	public List<string>? Sources { get; set; }

	public DownloadedPostTagsSnapshot? TagsSnapshot { get; set; }

	public bool HasMetadataSnapshot { get; set; }

	public static string MakeId(string site, string itemId) => $"{site}|{itemId}";

	public static string ResolveSubFolder(string? relativePath) {
		if (string.IsNullOrWhiteSpace(relativePath)) {
			return string.Empty;
		}

		string? dir = Path.GetDirectoryName(relativePath);
		if (string.IsNullOrWhiteSpace(dir) || dir == ".") {
			return string.Empty;
		}

		return dir
			.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
			.Trim(Path.DirectorySeparatorChar, ' ');
	}

	public static string NormalizeExtension(string? extOrFileName) {
		if (string.IsNullOrWhiteSpace(extOrFileName)) {
			return string.Empty;
		}

		string trimmed = extOrFileName.Trim();
		if (trimmed.Contains('.') && !trimmed.StartsWith('.')) {
			string fromPath = Path.GetExtension(trimmed);
			if (!string.IsNullOrWhiteSpace(fromPath)) {
				trimmed = fromPath;
			}
		}

		return trimmed.TrimStart('.').ToLowerInvariant();
	}

	public void ApplySnapshot(DownloadedPostSnapshot? snapshot, long actualFileSize = 0) {
		if (PostId <= 0 && int.TryParse(ItemId, out int parsedId) && parsedId > 0) {
			PostId = parsedId;
		}

		SubFolder = ResolveSubFolder(RelativePath);
		if (actualFileSize > 0) {
			FileSize = actualFileSize;
		}

		if (string.IsNullOrWhiteSpace(Ext) && !string.IsNullOrWhiteSpace(FileName)) {
			Ext = NormalizeExtension(Path.GetExtension(FileName));
		}

		if (snapshot == null) {
			return;
		}

		if (snapshot.PostId > 0) {
			PostId = snapshot.PostId;
		}
		if (!string.IsNullOrWhiteSpace(snapshot.Rating)) {
			Rating = snapshot.Rating.Trim().ToLowerInvariant();
		}
		Score = snapshot.Score;
		FavCount = snapshot.FavCount;
		if (snapshot.Width > 0) {
			Width = snapshot.Width;
		}
		if (snapshot.Height > 0) {
			Height = snapshot.Height;
		}
		if (FileSize <= 0 && snapshot.FileSize > 0) {
			FileSize = snapshot.FileSize;
		}
		if (!string.IsNullOrWhiteSpace(snapshot.Ext)) {
			Ext = NormalizeExtension(snapshot.Ext);
		}
		if (!string.IsNullOrWhiteSpace(snapshot.Duration)) {
			Duration = snapshot.Duration;
		}
		if (snapshot.PostCreatedAt != null) {
			PostCreatedAt = snapshot.PostCreatedAt;
		}
		if (!string.IsNullOrWhiteSpace(snapshot.RemoteFileUrl)) {
			RemoteFileUrl = snapshot.RemoteFileUrl;
		}
		if (!string.IsNullOrWhiteSpace(snapshot.RemoteSampleUrl)) {
			RemoteSampleUrl = snapshot.RemoteSampleUrl;
		}
		if (!string.IsNullOrWhiteSpace(snapshot.RemotePreviewUrl)) {
			RemotePreviewUrl = snapshot.RemotePreviewUrl;
		}
		if (snapshot.Description != null) {
			Description = snapshot.Description;
		}
		ParentId = snapshot.ParentId;
		Pools = snapshot.Pools is { Count: > 0 } ? [.. snapshot.Pools] : null;
		Sources = snapshot.Sources is { Count: > 0 } ? [.. snapshot.Sources] : null;
		if (snapshot.Tags != null) {
			TagsSnapshot = snapshot.Tags.Clone();
		}
		HasMetadataSnapshot = true;
	}

	public DownloadedFileRecord Clone() => new() {
		Id = Id,
		Site = Site,
		ItemId = ItemId,
		PostId = PostId,
		Md5 = Md5,
		FileName = FileName,
		RelativePath = RelativePath,
		SubFolder = SubFolder,
		DownloadedAt = DownloadedAt,
		FileSize = FileSize,
		Width = Width,
		Height = Height,
		Ext = Ext,
		Rating = Rating,
		Score = Score,
		FavCount = FavCount,
		PostCreatedAt = PostCreatedAt,
		Duration = Duration,
		RemoteFileUrl = RemoteFileUrl,
		RemoteSampleUrl = RemoteSampleUrl,
		RemotePreviewUrl = RemotePreviewUrl,
		Description = Description,
		ParentId = ParentId,
		Pools = Pools is { Count: > 0 } ? [.. Pools] : null,
		Sources = Sources is { Count: > 0 } ? [.. Sources] : null,
		TagsSnapshot = TagsSnapshot?.Clone(),
		HasMetadataSnapshot = HasMetadataSnapshot,
	};
}
