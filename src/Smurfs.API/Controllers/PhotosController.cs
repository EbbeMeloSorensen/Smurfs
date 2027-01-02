using Microsoft.AspNetCore.Mvc;
using Smurfs.Application.Encyclopedia;

namespace Smurfs.API.Controllers;

/// <summary>
/// Exposes Encyclopedia photo operations over HTTP.
/// </summary>
public sealed class PhotosController : BaseApiController
{
    /// <summary>
    /// Lists current or historical logical folders, including the flat year groups.
    /// </summary>
    [HttpGet("folders")]
    public async Task<ActionResult<PhotoFolder[]>> Folders([FromQuery] DateTimeOffset? knownAt,
        [FromServices] IPhotoReadService service, CancellationToken token) =>
        Ok(await service.FoldersAsync(knownAt, token));

    /// <summary>
    /// Reviews explicit version-pinned edits.
    /// </summary>
    [HttpPost("bulk/preview")]
    public async Task<ActionResult> Preview(PhotoBatch batch, [FromServices] IPhotoBulkService service,
        CancellationToken token) => Respond(await service.RunAsync(batch, false, token));

    /// <summary>
    /// Applies a confirmed review atomically.
    /// </summary>
    [HttpPost("bulk/apply")]
    public async Task<ActionResult> Apply(PhotoBatch batch, [FromServices] IPhotoBulkService service,
        CancellationToken token) => Respond(await service.RunAsync(batch, true, token));

    /// <summary>
    /// Looks up a committed operation.
    /// </summary>
    [HttpGet("bulk/{operationId:guid}")]
    public async Task<ActionResult> Result(Guid operationId, [FromServices] IPhotoBulkService service,
        CancellationToken token) => await service.FindAsync(operationId, token) is { } result ? Ok(result) : NotFound();

    private ActionResult Respond(PhotoBatchResult result) =>
        result.Conflict ? Conflict(result.Error) : result.Error != null ? BadRequest(result.Error) : Ok(result);

    /// <summary>
    /// Returns a page of photos visible at the requested knowledge instant.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PhotoDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> GetPhotos(
        [FromQuery] PhotosParams parameters,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListPhotos.Query(parameters), cancellationToken);
        return HandlePagedResult(result);
    }

    /// <summary>
    /// Returns the photo version visible at the requested knowledge instant.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<PhotoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PhotoDto>> GetPhoto(
        Guid id, [FromQuery] DateTimeOffset? knownAt, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new PhotoDetails.Query(id, knownAt), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : NotFound();
    }

    /// <summary>
    /// Soft deletes an Encyclopedia photo while preserving its versions and the image file.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new DeletePhoto.Command(id), cancellationToken);
        return result.IsSuccess ? NoContent() : NotFound();
    }

    /// <summary>
    /// Creates a photo with its first recorded version and returns its stable identifier.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<CreatedPhoto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreatedPhoto>> Create(
        [FromBody] CreatePhoto.Command command,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(command, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(GetPhoto), new { id = result.Value }, new CreatedPhoto(result.Value))
            : BadRequest(result.Error);
    }

    /// <summary>
    /// Records a replacement file path and metadata for an existing photo.
    /// </summary>
    [HttpPost("{id:guid}/versions")]
    [ProducesResponseType<UpdatePhoto.CreatedPhotoVersion>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UpdatePhoto.CreatedPhotoVersion>> CreateVersion(Guid id,
        [FromBody] UpdatePhoto.PhotoRequest content, CancellationToken cancellationToken)
    {
        var outcome = await Mediator.Send(new UpdatePhoto.Command(id, content), cancellationToken);
        if (outcome.Version is { } version)
        {
            return StatusCode(StatusCodes.Status201Created, version);
        }

        if (outcome.MissingPhoto)
        {
            return NotFound();
        }

        return outcome.Conflict ? Conflict(outcome.Error) : BadRequest(outcome.Error);
    }

    /// <summary>
    /// Identifies the photo created by the request.
    /// </summary>
    /// <param name="Id">
    /// The new photo's identifier.
    /// </param>
    public sealed record CreatedPhoto(Guid Id);
}
