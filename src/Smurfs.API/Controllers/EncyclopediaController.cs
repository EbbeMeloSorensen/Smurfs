using Microsoft.AspNetCore.Mvc;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.API.Controllers;

/// <summary>
/// Exposes operations scoped to the Encyclopedia data model.
/// </summary>
public sealed class EncyclopediaController : BaseApiController
{
    /// <summary>
    /// Permanently clears Encyclopedia people, relationships, their versions, and import references.
    /// </summary>
    [HttpDelete]
    [ProducesResponseType<EncyclopediaClearResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<EncyclopediaClearResult>> Clear(CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ClearEncyclopedia.Command(), cancellationToken);
        return Ok(result);
    }
}
