using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.API.Controllers;

/// <summary>
/// Exposes operations scoped to the Encyclopedia data model.
/// </summary>
public sealed class EncyclopediaController : BaseApiController
{
    /// <summary>
    /// Reports current Encyclopedia business-rule violations without changing the dataset.
    /// </summary>
    [HttpGet("check")]
    [ProducesResponseType<CheckEncyclopedia.DataCheckReport>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CheckEncyclopedia.DataCheckReport>> Check(CancellationToken cancellationToken)
    {
        return Ok(await Mediator.Send(new CheckEncyclopedia.Query(), cancellationToken));
    }

    /// <summary>
    /// Downloads a native snapshot of all Encyclopedia people, relations, and their versions.
    /// </summary>
    [HttpGet("export")]
    [Produces("application/json")]
    [ProducesResponseType<EncyclopediaExport>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<EncyclopediaExport>> Export(
        [FromServices] IPersonReadService readService, [FromServices] IOptions<JsonOptions> jsonOptions,
        CancellationToken cancellationToken)
    {
        var snapshot = await readService.ExportAsync(cancellationToken);
        Response.Headers.ContentDisposition = "attachment; filename=encyclopedia.json";
        var options = new JsonSerializerOptions(jsonOptions.Value.JsonSerializerOptions) { WriteIndented = true };
        return new JsonResult(snapshot, options);
    }

    /// <summary>
    /// Previews or restores a native snapshot into an empty Encyclopedia.
    /// </summary>
    [HttpPost("import")]
    [ProducesResponseType<ImportEncyclopedia.NativeImportReport>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ImportEncyclopedia.NativeImportReport>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ImportEncyclopedia.NativeImportReport>> Import(
        [FromBody] JsonElement body, [FromServices] IOptions<JsonOptions> jsonOptions,
        CancellationToken cancellationToken, [FromQuery] bool dryRun = true)
    {
        var options = new JsonSerializerOptions(jsonOptions.Value.JsonSerializerOptions)
        {
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        EncyclopediaExport? snapshot;
        try
        {
            snapshot = body.Deserialize<EncyclopediaExport>(options);
        }
        catch (JsonException exception)
        {
            ModelState.AddModelError(exception.Path ?? "$", exception.Message);
            return ValidationProblem(ModelState);
        }

        if (snapshot is null)
        {
            ModelState.AddModelError("$", "A native Encyclopedia snapshot is required.");
            return ValidationProblem(ModelState);
        }

        var report = await Mediator.Send(new ImportEncyclopedia.Command(snapshot, dryRun), cancellationToken);
        if (report.Issues.Count > 0)
        {
            return BadRequest(report);
        }

        return report.TargetNotEmpty ? Conflict(report) : Ok(report);
    }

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
