using AobaCore.Services;
using AobaCore.ThumbnailGeneration;

using Flurl;

using HeyRed.Mime;

using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;


using System.Diagnostics.CodeAnalysis;

namespace AobaCore.Models;

[BsonIgnoreExtraElements]
public class Media
{
	[BsonId]
	public ObjectId LegacyId { get; set; }

	public ObjectId MediaId { get; set; }
	public string Filename { get; set; }
	public MediaType MediaType { get; set; }
	public string Ext { get; set; }
	public int ViewCount { get; set; }
	public ObjectId Owner { get; set; }
	public DateTime UploadDate { get; set; }
	public string[] Tags { get; set; } = [];
	[Obsolete("Use s3 instead")]
	public Dictionary<ThumbnailSize, ObjectId> Thumbnails { get; set; } = [];
	public MediaClass Class { get; set; }
	public CdnData? Cdn { get; set; }
	public MediaMetadata? Metadata { get; set; }

	public static readonly Dictionary<string, MediaType> KnownTypes = new()
		{
			{ ".jpg", MediaType.Image },
			{ ".jpeg", MediaType.Image },
			{ ".jxr", MediaType.Image },
			{ ".avif", MediaType.Image },
			{ ".png", MediaType.Image },
			{ ".apng", MediaType.Image },
			{ ".webp", MediaType.Image },
			{ ".qoi", MediaType.Image },
			{ ".ico", MediaType.Image },
			{ ".gif", MediaType.Image },
			{ ".mp3", MediaType.Audio },
			{ ".ogg", MediaType.Audio },
			{ ".wav", MediaType.Audio },
			{ ".aac", MediaType.Audio },
			{ ".flac", MediaType.Audio },
			{ ".alac", MediaType.Audio },
			{ ".mp4", MediaType.Video },
			{ ".m4v", MediaType.Video },
			{ ".webm", MediaType.Video },
			{ ".mov", MediaType.Video },
			{ ".avi", MediaType.Video },
			{ ".mkv", MediaType.Video },
			{ ".txt", MediaType.Text },
			{ ".log", MediaType.Text },
			{ ".css", MediaType.Code },
			{ ".cs", MediaType.Code },
			{ ".cpp", MediaType.Code },
			{ ".lua", MediaType.Code },
			{ ".js", MediaType.Code },
			{ ".htm", MediaType.Code },
			{ ".html", MediaType.Code },
			{ ".cshtml", MediaType.Code },
			{ ".xml", MediaType.Code },
			{ ".json", MediaType.Code },
			{ ".py", MediaType.Code },
			{ ".rs", MediaType.Code },
			{ ".zed", MediaType.Code },
			{ ".ts", MediaType.Code },
			{ ".astro", MediaType.Code },
		};

	[BsonConstructor]
	private Media()
	{
		Filename = string.Empty;
		Ext = string.Empty;
	}

	public Media(ObjectId fileId, string filename, ObjectId owner)
	{
		MediaType = GetMediaType(filename);
		Ext = Path.GetExtension(filename);
		Filename = filename;
		MediaId = fileId;
		Owner = owner;
		LegacyId = fileId;
		UploadDate = DateTime.UtcNow;
		Tags = DeriveTags(filename);
	}

	public string GetMediaUrl(HostInfo host)
	{
		return host.Host.AppendPathSegments("m", MediaId);
	}

	public string GetRawMediaUrl(HostInfo host)
	{
		if (Cdn != null)
			return host.CdnHost.AppendPathSegment(Cdn.Url);
		return this switch
		{
			Media { MediaType: MediaType.Raw or MediaType.Text or MediaType.Code } => host.Host.AppendPathSegments("m", MediaId, Uri.EscapeDataString(Filename)),
			_ => host.Host.AppendPathSegments("m", MediaId)
		};
	}

	public string GetS3Filename()
	{
		return $"{MediaId}{Ext}";
	}

	public string GetMimeType()
	{
		return MimeTypesMap.GetMimeType(Ext);
	}

	public string? GetThumbnailUrl(ThumbnailSize size, HostInfo host)
	{
		if (Cdn != null)
		{
			if (Cdn.ThumbnailUrls.TryGetValue(size, out var thumb))
			{
				return host.CdnHost.AppendPathSegments(thumb);
			}
		}
		return null;
	}

	public bool TryGetThumbnailUrl(ThumbnailSize size, HostInfo host, [NotNullWhen(true)] out string? thumbUrl)
	{
		if (Cdn != null && Cdn.ThumbnailUrls.TryGetValue(size, out var thumb))
		{
			thumbUrl = host.CdnHost.AppendPathSegments(thumb);
			return true;
		}
		thumbUrl = null;
		return false;
	}

	public static MediaType GetMediaType(string filename)
	{
		string ext = Path.GetExtension(filename);
		if (KnownTypes.TryGetValue(ext, out MediaType mType))
			return mType;
		else
			return MediaType.Raw;
	}

	public static string[] DeriveTags(string filename)
	{
		return filename.Split('_')
			.SelectMany(v => v.Split('-'))
			.SelectMany(v => v.Split(' '))
			.SelectMany(v => v.Split('.'))
			.Where(t => !string.IsNullOrWhiteSpace(t))
			.ToArray();
	}
}

public class CdnData
{
	public required string Url { get; set; }
	public Dictionary<ThumbnailSize, string> ThumbnailUrls { get; set; } = [];
	public Dictionary<ThumbnailSize, ThumbnailEntry> Thumbnails { get; set; } = [];
}

public record ThumbnailEntry
{
	public required string Url { get; set; }
	public required Size Resolution { get; set; }
}

public enum MediaType
{
	Image,
	Audio,
	Video,
	Text,
	Code,
	Raw
}

public enum MediaClass
{
	Standard,
	NSFW,
	Secret
}

public class MediaMetadata
{
	public Size? Dimensions { get; set; }
	public long FileSize { get; set; }
	public long? Duration { get; set; }
	public bool? Hdr { get; set; }
	public int? AudioBitrate { get; set; }
	public int?	VideoBitrate { get; set; }
}