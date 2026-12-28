using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smurfs.Application.Encyclopedia;

namespace Smurfs.API.Controllers;

/// <summary>
/// Registers verified local originals and resolves previous attempts by operation ID.
/// </summary>
[Authorize]
[RequirePhotoRepository(false)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public sealed class PhotoRegistrationsController : BaseApiController
{
    /// <summary>
    /// Commits a registration once or returns the prior result for an identical retry.
    /// </summary>
    [HttpPost]
    [RequirePhotoRepository]
    [ProducesResponseType<PhotoRegistration>(StatusCodes.Status201Created)]
    [ProducesResponseType<PhotoRegistration>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PhotoRegistration>> Register(
        [FromBody] RegisterPhoto.Command command, CancellationToken cancellationToken)
    {
        var outcome = await Mediator.Send(command, cancellationToken);
        if (outcome.Registration is not { } result)
        {
            return outcome.Conflict ? Conflict(outcome.Error) : BadRequest(outcome.Error);
        }

        return outcome.Replayed ? Ok(result) : CreatedAtAction(nameof(Get), new { operationId = result.OperationId }, result);
    }

    /// <summary>
    /// Checks the committed result after an interrupted request without registering again.
    /// </summary>
    [HttpGet("{operationId:guid}")]
    [ProducesResponseType<PhotoRegistration>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PhotoRegistration>> Get(Guid operationId, CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty)
        {
            return BadRequest();
        }

        var result = await Mediator.Send(new RegisterPhoto.Lookup(operationId), cancellationToken);
        return result == null ? NotFound() : Ok(result);
    }
}
