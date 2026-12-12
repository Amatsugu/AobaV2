using AobaCore.Models;
using AobaCore.Services;

using AobaServer.Utils;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;

using MongoDB.Bson;

namespace AobaServer.Controllers.Api;

[ApiController, Authorize(Policy = Consts.UploadAuthPolicy)]
[Route("/api/media")]
[RequestTimeout("upload")]
public class MediaApi(AobaService aoba, HostInfo hostInfo, ThumbnailRequestService requestService, ILogger<MediaApi> logger) : ControllerBase
{
	[HttpPost("upload")]
	public async Task<IActionResult> UploadAsync([FromForm] IFormFile file, CancellationToken cancellationToken)
	{
		var media = await aoba.UploadFileAsync(file.OpenReadStream(), file.FileName, User.GetId(), cancellationToken);

		if (media.HasError)
		{
			logger.LogError(media.Error.GetException(), "Failed to upload media\n{details}", media.Error.Details);
			
			return Problem(detail: media.Error.Message, statusCode: StatusCodes.Status400BadRequest);
		}
		await requestService.EnsureThumbnailAsync(media, ThumbnailSize.ResponsiveMedium, CancellationToken.None);

		return Ok(new
		{
			media = media.Value,
			url = media.Value.GetMediaUrl(hostInfo)
		});
	}
}
