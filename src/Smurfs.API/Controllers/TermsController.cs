using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Smurfs.Application.Encyclopedia;

namespace Smurfs.API.Controllers;

/// <summary>
/// Exposes Encyclopedia glossary operations over HTTP.
/// </summary>
public sealed class TermsController : BaseApiController
{
    /// <summary>
    /// Previews or imports legacy glossary records and their directed associations.
    /// </summary>
    [HttpPost("import")]
    [RequestSizeLimit(20 * 1024 * 1024)]
    [ProducesResponseType<ImportTerms.ImportReport>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ImportTerms.ImportReport>> Import(
        [FromBody] JsonElement body,
        [FromServices] IOptions<JsonOptions> jsonOptions,
        CancellationToken cancellationToken,
        [FromQuery] string? source,
        [FromQuery] bool dryRun = true)
    {
        try
        {
            var options = jsonOptions.Value.JsonSerializerOptions;
            var array = body.ValueKind == JsonValueKind.Array;
            var dataset = array
                ? new ImportTerms.Dataset(body.Deserialize<List<ImportTerms.SourceTerm?>>(options)!, [])
                : body.Deserialize<ImportTerms.Dataset>(options);
            if (dataset?.Records is null || dataset.RecordAssociations is null)
            {
                return BadRequest(new ProblemDetails { Title = "Supply Records and RecordAssociations arrays." });
            }

            var report = await Mediator.Send(new ImportTerms.Command(source, dryRun, dataset.Records,
                array ? null : dataset.RecordAssociations), cancellationToken);
            if (report.Conflict)
            {
                return Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "The glossary changed during import. Preview the file again."
                });
            }

            return report.Issues.Count == 0 ? Ok(report) : BadRequest(report);
        }
        catch (JsonException exception)
        {
            ModelState.AddModelError(exception.Path ?? "$", "The value does not match the legacy import format.");
            return ValidationProblem(ModelState);
        }
    }

    /// <summary>
    /// Returns a page of glossary terms visible at the requested knowledge instant.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TermDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> GetTerms(
        [FromQuery] TermsParams parameters,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListTerms.Query(parameters), cancellationToken);
        return HandlePagedResult(result);
    }

    /// <summary>
    /// Returns the term version visible at the requested knowledge instant.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<TermDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TermDto>> GetTerm(
        Guid id, [FromQuery] DateTimeOffset? knownAt, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new TermDetails.Query(id, knownAt), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : NotFound();
    }

    /// <summary>
    /// Soft deletes an Encyclopedia term while preserving its versions.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new DeleteTerm.Command(id), cancellationToken);
        return result.IsSuccess ? NoContent() : NotFound();
    }

    /// <summary>
    /// Creates a term with its first recorded version and returns its stable identifier.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<CreatedTerm>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreatedTerm>> Create(
        [FromBody] CreateTerm.Command command,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(command, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(GetTerm), new { id = result.Value }, new CreatedTerm(result.Value))
            : BadRequest(result.Error);
    }

    /// <summary>
    /// Records a new version of the content for an existing glossary term.
    /// </summary>
    [HttpPost("{id:guid}/versions")]
    [ProducesResponseType<UpdateTerm.CreatedTermVersion>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UpdateTerm.CreatedTermVersion>> CreateVersion(Guid id,
        [FromBody] UpdateTerm.TermRequest content, CancellationToken cancellationToken)
    {
        var outcome = await Mediator.Send(new UpdateTerm.Command(id, content), cancellationToken);
        if (outcome.Version is { } version)
        {
            return StatusCode(StatusCodes.Status201Created, version);
        }

        if (outcome.MissingTerm)
        {
            return NotFound();
        }

        return outcome.Conflict ? Conflict(outcome.Error) : BadRequest(outcome.Error);
    }

    /// <summary>
    /// Returns relation assertions for a term as either subject or object.
    /// </summary>
    [HttpGet("{id:guid}/relations")]
    [ProducesResponseType<IReadOnlyList<TermRelationDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetRelations(
        Guid id, [FromQuery] ListTermRelations.RelationParams parameters,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListTermRelations.Query(id, parameters), cancellationToken);
        return result is null ? NotFound() : HandlePagedResult(result);
    }

    /// <summary>
    /// Soft-deletes a relationship while preserving its historical assertions.
    /// </summary>
    [HttpDelete("relations/{relationId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteRelation(Guid relationId, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new DeleteTermRelation.Command(relationId), cancellationToken);
        return result.IsSuccess ? NoContent() : NotFound();
    }

    /// <summary>
    /// Records a revised assertion for an existing relationship.
    /// </summary>
    [HttpPost("relations/{relationId:guid}/versions")]
    [ProducesResponseType<CreateTermRelation.CreatedTermRelation>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateTermRelation.CreatedTermRelation>> ReviseRelation(Guid relationId,
        [FromBody] ReviseTermRelation.TermRelationRevision revision, CancellationToken cancellationToken)
    {
        var outcome = await Mediator.Send(new ReviseTermRelation.Command(relationId, revision), cancellationToken);
        if (outcome.Relation is { } relation)
        {
            return StatusCode(StatusCodes.Status201Created, relation);
        }

        if (outcome.Missing)
        {
            return NotFound();
        }

        return outcome.Conflict ? Conflict(outcome.Error) : BadRequest(outcome.Error);
    }

    /// <summary>
    /// Creates a relationship and its first assertion between two active terms.
    /// </summary>
    [HttpPost("relations")]
    [ProducesResponseType<CreateTermRelation.CreatedTermRelation>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreateTermRelation.CreatedTermRelation>> CreateRelation(
        [FromBody] CreateTermRelation.TermRelationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(request, cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Identifies the term created by the request.
    /// </summary>
    /// <param name="Id">
    /// The new term's identifier.
    /// </param>
    public sealed record CreatedTerm(Guid Id);
}
