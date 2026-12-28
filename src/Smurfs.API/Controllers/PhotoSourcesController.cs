using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.API.Controllers;

/// <summary>
/// Manages catalog collection identities without receiving workstation folders.
/// </summary>
[Authorize]
[RequirePhotoRepository(false)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PhotoSourcesController : BaseApiController
{
    /// <summary>
    /// Returns recorded paths and current managed originals for read-only cleanup assessment.
    /// </summary>
    [HttpGet("{sourceId:guid}/manifest")]
    public async Task<ActionResult<IReadOnlyList<CleanupOriginal>>> Manifest(Guid sourceId, CancellationToken cancellationToken)
    {
        if (sourceId == Guid.Empty)
        {
            return BadRequest();
        }

        return Ok(await Mediator.Send(new CleanupManifest(sourceId), cancellationToken));
    }

    /// <summary>
    /// Lists named source collections.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PhotoCollection>>> List(CancellationToken cancellationToken) =>
        Ok(await Mediator.Send(new ListPhotoCollections(), cancellationToken));

    /// <summary>
    /// Renames an existing collection conditionally, preserving its ID.
    /// </summary>
    [HttpPost("rename")]
    [RequirePhotoRepository]
    public async Task<ActionResult<PhotoCollection>> Rename(RenamePhotoCollection command, CancellationToken token)
    {
        if (command.Id == Guid.Empty || !PhotoCollections.ValidName(command.ExpectedName) || !PhotoCollections.ValidName(command.NewName))
        {
            return BadRequest();
        }

        var result = await Mediator.Send(command, token);
        return result == null ? Conflict() : Ok(result);
    }

    /// <summary>
    /// Returns an existing collection or creates a unique name and stable identity.
    /// </summary>
    [HttpPost]
    [RequirePhotoRepository]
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
