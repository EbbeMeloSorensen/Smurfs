using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smurfs.Application.Encyclopedia;

namespace Smurfs.API.Controllers;

/// <summary>
/// Manages catalog collection identities without receiving workstation folders.
/// </summary>
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PhotoSourcesController : BaseApiController
{
    /// <summary>
    /// Lists named source collections.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PhotoCollection>>> List(CancellationToken cancellationToken) =>
        Ok(await Mediator.Send(new ListPhotoCollections(), cancellationToken));

    /// <summary>
    /// Returns an existing collection or creates a unique name and stable identity.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<PhotoCollection>> Register([FromBody] NamePhotoCollection command,
        CancellationToken cancellationToken)
    {
        if (!PhotoCollections.ValidName(command.Name) || command.SourceId == Guid.Empty)
        {
            return BadRequest();
        }

        var result = await Mediator.Send(command, cancellationToken);
        return result == null ? Conflict() : Ok(result);
    }
}
