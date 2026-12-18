using Microsoft.AspNetCore.Mvc;
using Smurfs.Application.Encyclopedia;

namespace Smurfs.API.Controllers;

/// <summary>
/// Exposes Encyclopedia place operations over HTTP.
/// </summary>
public sealed class PlacesController : BaseApiController
{
    /// <summary>
    /// Returns a page of places visible at the requested knowledge instant.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PlaceDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> GetPlaces(
        [FromQuery] PlacesParams parameters,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListPlaces.Query(parameters), cancellationToken);
        return HandlePagedResult(result);
    }

    /// <summary>
    /// Returns the place version visible at the requested knowledge instant.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<PlaceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlaceDto>> GetPlace(
        Guid id, [FromQuery] DateTimeOffset? knownAt, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new PlaceDetails.Query(id, knownAt), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : NotFound();
    }

    /// <summary>
    /// Soft deletes an Encyclopedia place while preserving its versions.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new DeletePlace.Command(id), cancellationToken);
        return result.IsSuccess ? NoContent() : NotFound();
    }

    /// <summary>
    /// Creates a place with its first recorded version and returns its stable identifier.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<CreatedPlace>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreatedPlace>> Create(
        [FromBody] CreatePlace.Command command,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(command, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(GetPlace), new { id = result.Value }, new CreatedPlace(result.Value))
            : BadRequest(result.Error);
    }

    /// <summary>
    /// Records a replacement name and coordinates for an existing place.
    /// </summary>
    [HttpPost("{id:guid}/versions")]
    [ProducesResponseType<UpdatePlace.CreatedPlaceVersion>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UpdatePlace.CreatedPlaceVersion>> CreateVersion(Guid id,
        [FromBody] UpdatePlace.PlaceRequest content, CancellationToken cancellationToken)
    {
        var outcome = await Mediator.Send(new UpdatePlace.Command(id, content), cancellationToken);
        if (outcome.Version is { } version)
        {
            return StatusCode(StatusCodes.Status201Created, version);
        }

        if (outcome.MissingPlace)
        {
            return NotFound();
        }

        return outcome.Conflict ? Conflict(outcome.Error) : BadRequest(outcome.Error);
    }

    /// <summary>
    /// Identifies the place created by the request.
    /// </summary>
    /// <param name="Id">
    /// The new place's identifier.
    /// </param>
    public sealed record CreatedPlace(Guid Id);
}
