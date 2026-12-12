using System.Reflection.Metadata.Ecma335;
using System.Security.AccessControl;

using AobaCore.Models;
using AobaCore.ThumbnailGeneration;

using MaybeError.Errors;

using Microsoft.Extensions.Logging;

using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.GridFS;

namespace AobaCore.Services;

public class AobaService(IMongoDatabase db, S3MediaService s3, AutoTagger tagger, ILogger<AobaService> logger)
{
	private readonly IMongoCollection<Media> _media = db.GetCollection<Media>(Collections.Media);
	[Obsolete("Use s3")]
	private readonly GridFSBucket _gridFs = new(db);

	public async Task<Media?> GetMediaFromLegacyIdAsync(ObjectId id, CancellationToken cancellationToken = default)
	{
		return await _media.Find(m => m.LegacyId == id).FirstOrDefaultAsync(cancellationToken);
	}

	public async Task<Media?> GetMediaAsync(ObjectId id, CancellationToken cancellationToken = default)
	{
		return await _media.Find(m => m.MediaId == id).FirstOrDefaultAsync(cancellationToken);
	}

	public async Task<List<Media>> GetMediaAsync(IEnumerable<ObjectId> ids, CancellationToken cancellationToken = default)
	{
		return await _media.Find(m => ids.Contains(m.MediaId)).ToListAsync(cancellationToken);
	}

	public async Task<bool> MediaExistsAsync(ObjectId id, CancellationToken cancellationToken = default)
	{
		return await _media.Find(m => m.MediaId == id).AnyAsync(cancellationToken);
	}

	public async Task<PagedResult<Media>> FindMediaAsync(FilterDefinition<Media> filter, ObjectId userId, int page = 1, int pageSize = 100, CancellationToken cancellationToken = default)
	{
		var find = _media.Find(filter.WithUserFilter(userId));
		var sort = Builders<Media>.Sort.Descending(m => m.UploadDate);
		var total = await find.CountDocumentsAsync(cancellationToken);
		page -= 1;
		var items = await find.Sort(sort).Skip(page * pageSize).Limit(pageSize).ToListAsync(cancellationToken);
		return new PagedResult<Media>(items, page, pageSize, (int)total);
	}

	public async Task<PagedResult<Media>> FindMediaAsync(string? query, ObjectId userId, int page = 1, int pageSize = 100, CancellationToken cancellationToken = default)
	{
		List<FilterDefinition<Media>> filters = query?.ToLower().Split(' ').FirstOrDefault() switch
		{
			":standard" => [Builders<Media>.Filter.Eq(m => m.Class, MediaClass.Standard)],
			":nsfw" => [Builders<Media>.Filter.Eq(m => m.Class, MediaClass.NSFW)],
			":secret" => [Builders<Media>.Filter.Eq(m => m.Class, MediaClass.Secret)],
			_ => [string.IsNullOrWhiteSpace(query) ? "{}" : Builders<Media>.Filter.Text(query)]
		};
		if (userId != default)
			filters.Add(Builders<Media>.Filter.Eq(m => m.Owner, userId));
		var sort = Builders<Media>.Sort.Descending(m => m.UploadDate);
		var find = _media.Find(Builders<Media>.Filter.And(filters));
		var total = await find.CountDocumentsAsync(cancellationToken);
		page -= 1;
		var items = await find.Sort(sort).Skip(page * pageSize).Limit(pageSize).ToListAsync(cancellationToken);
		return new PagedResult<Media>(items, page, pageSize, (int)total);
	}

	public async Task<List<Media>> FindMediaWithExtAsync(string ext, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var filter = Builders<Media>.Filter.Eq(m => m.Ext, ext).WithUserFilter(userId);
		return await _media.Find(filter).ToListAsync(cancellationToken);
	}

	public async Task AddMediaAsync(Media media, CancellationToken cancellationToken = default)
	{
		var extraTags = await tagger.GetTagsAsync(media.Filename);
		media.Tags = [.. media.Tags.Concat(extraTags).Distinct()];

		await _media.InsertOneAsync(media, null, cancellationToken);
	}

	public async Task SetMediaClassAsync(ObjectId mediaId, MediaClass mediaClass, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update
			.Set(m => m.Class, mediaClass);
		await _media.UpdateOneAsync(_media.IdFilter(mediaId).WithUserFilter(userId), update, cancellationToken: cancellationToken);
	}

	public async Task SetMediaClassAsync(IEnumerable<ObjectId> mediaIds, MediaClass mediaClass, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update
			.Set(m => m.Class, mediaClass);
		await _media.UpdateManyAsync(_media.IdFilter(mediaIds).WithUserFilter(userId), update, cancellationToken: cancellationToken);
	}

	[Obsolete("Use s3")]
	public async Task AddThumbnailAsync(ObjectId mediaId, ObjectId thumbId, ThumbnailSize size, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Set(m => m.Thumbnails[size], thumbId);

		await _media.UpdateOneAsync(m => m.MediaId == mediaId, update, cancellationToken: cancellationToken);
	}

	public async Task AddS3ThumbnailAsync(ObjectId mediaId, string url, ThumbnailSize size, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Set(m => m.Cdn!.ThumbnailUrls[size], url);

		await _media.UpdateOneAsync(m => m.MediaId == mediaId, update, cancellationToken: cancellationToken);
	}

	[Obsolete("Use s3")]
	public async Task RemoveThumbnailAsync(ObjectId mediaId, ThumbnailSize size, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Unset(m => m.Thumbnails[size]);
		await _media.UpdateOneAsync(m => m.MediaId == mediaId, update, cancellationToken: cancellationToken);
	}

	public async Task RemoveS3ThumbnailAsync(ObjectId mediaId, ThumbnailSize size, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Unset(m => m.Cdn!.ThumbnailUrls[size]);
		await _media.UpdateOneAsync(m => m.MediaId == mediaId, update, cancellationToken: cancellationToken);
	}


	public async Task ClearS3ThumbnailsAsync(ObjectId mediaId, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Set(m => m.Cdn!.ThumbnailUrls, []);
		await _media.UpdateOneAsync(m => m.MediaId == mediaId, update, cancellationToken: cancellationToken);
	}


	[Obsolete("Use s3")]
	public async Task<ObjectId> GetThumbnailIdAsync(ObjectId mediaId, ThumbnailSize size, CancellationToken cancellationToken = default)
	{
		var thumb = await _media.Find(m => m.MediaId == mediaId).Project(m => m.Thumbnails[size]).FirstOrDefaultAsync(cancellationToken);
		return thumb;
	}

	public Task IncrementViewCountAsync(ObjectId mediaId, CancellationToken cancellationToken = default)
	{
		return _media.UpdateOneAsync(m => m.MediaId == mediaId, Builders<Media>.Update.Inc(m => m.ViewCount, 1), cancellationToken: cancellationToken);
	}

	public async Task SetMediaTypeAsync(ObjectId mediaId, MediaType type, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Set(m => m.MediaType, type);
		await _media.UpdateOneAsync(_media.IdFilter(mediaId).WithUserFilter(userId), update, null, cancellationToken);
	}

	public async Task SetMetaMetadataAsync(ObjectId mediaId, MediaMetadata metadata, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Set(m => m.Metadata, metadata);
		await _media.UpdateOneAsync(_media.IdFilter(mediaId), update, null, cancellationToken);

	}

	public async Task SetCdnUrlAsync(ObjectId mediaId, string url, CancellationToken cancellationToken)
	{
		var update = Builders<Media>.Update.Set(m => m.Cdn!.Url, url);
		await _media.UpdateOneAsync(m => m.MediaId == mediaId, update, null, cancellationToken);
	}

	public async Task<Maybe<Media>> UploadFileAsync(Stream data, string filename, ObjectId owner, CancellationToken cancellationToken = default)
	{
		try
		{
			var media = new Media(ObjectId.GenerateNewId(), filename, owner);
			var extraTags = await tagger.GetTagsAsync(filename);
			media.Tags = [.. media.Tags.Concat(extraTags).Distinct()];

			//var meta = await GetMetadataAsync(media.MediaType, data, media.Ext, cancellationToken);
			//if (meta.HasError)
			//	logger.LogError("Failed to read metadata\n{details}", meta.Error);
			//else
			//	media.Metadata = meta;
			data.Position = 0;
			var s3File = await s3.UploadFileAsync(media.GetS3Filename(), media.GetMimeType(), data, cancellationToken);
			if (s3File.HasError)
				return s3File.Error;
			media.Cdn = new CdnData { Url = s3File.Value };

			await AddMediaAsync(media, cancellationToken);
			return media;
		}
		catch (Exception ex)
		{
			return ex;
		}
		finally
		{
			data.Dispose();
		}
	}

	public static async Task<Maybe<MediaMetadata?>> GetMetadataAsync(MediaType type, Stream data, string ext, CancellationToken cancellationToken = default)
	{
		return type switch {
			MediaType.Raw => new MediaMetadata { FileSize = data.Length },
			_ => (await GetMetaAsync()).ValueOrDefault()
		};
		async Task<Maybe<MediaMetadata>> GetMetaAsync()
		{
			var fn = $"/tmp/{ObjectId.GenerateNewId()}{ext}";
			if(data.CanSeek)
				data.Position = 0;
			using var fs = new FileStream(fn, FileMode.Create);
			data.CopyTo(fs);
			await fs.FlushAsync(cancellationToken);
			fs.Dispose();
			try
			{
				return type switch
				{
					MediaType.Image => await Image.GetMetadataAsync(fn, cancellationToken),
					MediaType.Audio => await Audio.GetMetadataAsync(fn, cancellationToken),
					MediaType.Video => await Video.GetMetadataAsync(fn, cancellationToken),
					_ => new Error("Invalid type")
				};
			}
			catch (Exception ex) {
				return ex;
			}
			finally
			{
				File.Delete(fn);
			}
		}


	}

	[Obsolete("Use s3")]
	public async Task<MaybeEx<GridFSDownloadStream, GridFSException>> GetFileStreamAsync(ObjectId mediaId, bool seekable = false, CancellationToken cancellationToken = default)
	{
		try
		{
			return await _gridFs.OpenDownloadStreamAsync(mediaId, new GridFSDownloadOptions { Seekable = seekable }, cancellationToken);
		}
		catch (GridFSException ex)
		{
			return ex;
		}
	}

	public async Task DeleteMediaAsync(ObjectId mediaId, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		await _media.DeleteOneAsync(_media.IdFilter(mediaId).WithUserFilter(userId), cancellationToken);
	}

	[Obsolete("Use s3")]
	public async Task DeleteFileAsync(ObjectId mediaId, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			await _gridFs.DeleteAsync(mediaId, CancellationToken.None);
			await _media.DeleteOneAsync(_media.IdFilter(mediaId).WithUserFilter(userId), CancellationToken.None);
		}
		catch (GridFSFileNotFoundException)
		{
			//ignore if file was not found
		}
	}

	[Obsolete("Use s3")]
	public async Task DeleteFilesAsync(IEnumerable<ObjectId> mediaIds, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		foreach (var id in mediaIds)
		{
			try
			{
				cancellationToken.ThrowIfCancellationRequested();
				await _gridFs.DeleteAsync(id, CancellationToken.None);
				await _media.DeleteOneAsync(_media.IdFilter(mediaIds).WithUserFilter(userId), CancellationToken.None);
			}
			catch (GridFSFileNotFoundException)
			{
				//ignore if file was not found
			}
		}
	}

	public async Task AddTagsAsync(ObjectId mediaId, IEnumerable<string> tags, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.AddToSetEach(m => m.Tags, tags.Where(t => !string.IsNullOrWhiteSpace(t)));
		await _media.UpdateOneAsync(_media.IdFilter(mediaId).WithUserFilter(userId), update, null, cancellationToken);
	}

	public async Task RemoveTagsAsync(ObjectId mediaId, IEnumerable<string> tags, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.PullAll(m => m.Tags, tags.Where(t => !string.IsNullOrWhiteSpace(t)));
		await _media.UpdateOneAsync(_media.IdFilter(mediaId).WithUserFilter(userId), update, null, cancellationToken);
	}

	public async Task SetTagsAsync(ObjectId mediaId, IEnumerable<string> tags, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Set(m => m.Tags, tags.Where(t => !string.IsNullOrWhiteSpace(t)));
		await _media.UpdateOneAsync(_media.IdFilter(mediaId).WithUserFilter(userId), update, null, cancellationToken);
	}

	public async Task AddTagsAsync(IEnumerable<ObjectId> mediaIds, IEnumerable<string> tags, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.AddToSetEach(m => m.Tags, tags.Where(t => !string.IsNullOrWhiteSpace(t)));
		await _media.UpdateOneAsync(_media.IdFilter(mediaIds).WithUserFilter(userId), update, null, cancellationToken);
	}

	public async Task RemoveTagsAsync(IEnumerable<ObjectId> mediaIds, IEnumerable<string> tags, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.PullAll(m => m.Tags, tags.Where(t => !string.IsNullOrWhiteSpace(t)));
		await _media.UpdateOneAsync(_media.IdFilter(mediaIds).WithUserFilter(userId), update, null, cancellationToken);
	}

	public async Task SetTagsAsync(IEnumerable<ObjectId> mediaIds, IEnumerable<string> tags, ObjectId userId = default, CancellationToken cancellationToken = default)
	{
		var update = Builders<Media>.Update.Set(m => m.Tags, tags.Where(t => !string.IsNullOrWhiteSpace(t)));
		await _media.UpdateOneAsync(_media.IdFilter(mediaIds).WithUserFilter(userId), update, null, cancellationToken);
	}

	public async Task DeriveTagsAsync(CancellationToken cancellationToken = default)
	{
		var mediaItems = await _media.Find(Builders<Media>.Filter.Exists(m => m.Tags, false))
			.ToListAsync(cancellationToken);
		Console.WriteLine($"Derving Tag for {mediaItems.Count} items");
		foreach (var mediaItem in mediaItems)
		{
			mediaItem.Tags = Media.DeriveTags(mediaItem.Filename);
			await _media.UpdateOneAsync(m => m.MediaId == mediaItem.MediaId, Builders<Media>.Update.Set(m => m.Tags, mediaItem.Tags), null, cancellationToken);
		}
		Console.WriteLine("All Tags Derived");
	}

	public async Task<List<Media>> GetMediaWithoutMetadataAsync(int limit = 100, CancellationToken cancellationToken = default)
	{
		var filter = Builders<Media>.Filter.Exists(m => m.Metadata, false);
		return await _media.Find(filter).Limit(limit).ToListAsync(cancellationToken);
	}

	public async Task<List<TagGroup>> GetBulkTagInfoAsync(IEnumerable<ObjectId> ids, CancellationToken cancellationToken = default)
	{
		var groups = await _media.Aggregate().Match(m => ids.Contains(m.MediaId)).As<MediaTags>()
			.Unwind(m => m.Tags, new AggregateUnwindOptions<TagsUnwind>())
			.Group(id: m => m.Tags, group: g => new TagGroup
			{
				Tag = g.Key,
				Count = g.Count()
			}).ToListAsync(cancellationToken);
		return groups;
	}

	private record MediaTags(ObjectId Id, string[] Tags);
	private record TagsUnwind(ObjectId Id, string Tags);

}