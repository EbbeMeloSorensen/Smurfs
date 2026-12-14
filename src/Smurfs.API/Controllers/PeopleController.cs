using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.API.Controllers;

/// <summary>
/// Exposes Encyclopedia person operations over HTTP.
/// </summary>
public sealed class PeopleController : BaseApiController
{
    /// <summary>
    /// Returns a temporal page of Encyclopedia people with any applicable profile fields.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PersonDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> GetPeople(
        [FromQuery] PeopleParams parameters,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListPeople.Query(parameters), cancellationToken);
        return HandlePagedResult(result);
    }

    /// <summary>
    /// Returns the selected Encyclopedia profile for one person.
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<PersonDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PersonDto>> GetPerson(
        Guid id, [FromQuery] DateOnly? validOn, [FromQuery] DateTimeOffset? knownAt,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new PersonDetails.Query(id, validOn, knownAt), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : NotFound();
    }

    /// <summary>
    /// Returns relation assertions for a person as either subject or object.
    /// </summary>
    [HttpGet("{id:guid}/relations")]
    [ProducesResponseType<IReadOnlyList<PersonRelationDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> GetRelations(
        Guid id, [FromQuery] ListPersonRelations.RelationParams parameters,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListPersonRelations.Query(id, parameters), cancellationToken);
        return result is null ? NotFound() : HandlePagedResult(result);
    }

    /// <summary>
    /// Soft deletes an Encyclopedia person while preserving its versions.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new DeletePerson.Command(id), cancellationToken);
        return result.IsSuccess ? NoContent() : NotFound();
    }

    /// <summary>
    /// Creates a person with an initial version and returns the new person identifier.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<CreatedPerson>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreatedPerson>> Create(
        [FromBody] CreatePerson.Command command,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(command, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(GetPerson), new { id = result.Value }, new CreatedPerson(result.Value))
            : BadRequest(result.Error);
    }

    /// <summary>
    /// Returns the profile timeline currently recorded or visible at the supplied knowledge instant.
    /// </summary>
    [HttpGet("{id:guid}/versions")]
    [ProducesResponseType<IReadOnlyList<PersonDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PersonDto>>> GetVersions(Guid id,
        [FromQuery] DateTimeOffset? knownAt, CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListPersonVersions.Query(id, knownAt), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : NotFound();
    }

    /// <summary>
    /// Records a replacement profile for an existing person.
    /// </summary>
    [HttpPost("{id:guid}/versions")]
    [ProducesResponseType<ProspectivePersonUpdate.CreatedVersion>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProspectivePersonUpdate.CreatedVersion>> CreateVersion(Guid id,
        [FromBody] ProspectivePersonUpdate.ProfileRequest profile, CancellationToken cancellationToken)
    {
        var outcome = await Mediator.Send(new ProspectivePersonUpdate.Command(id, profile), cancellationToken);
        if (outcome.Version is { } version)
        {
            return StatusCode(StatusCodes.Status201Created, version);
        }

        if (outcome.MissingPerson)
        {
            return NotFound();
        }

        return outcome.Conflict ? Conflict(outcome.Error) : BadRequest(outcome.Error);
    }

    /// <summary>
    /// Corrects a profile interval and lifespan bounds for an existing person.
    /// </summary>
    [HttpPost("{id:guid}/versions/retroactive")]
    [ProducesResponseType<ProspectivePersonUpdate.CreatedVersion>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProspectivePersonUpdate.CreatedVersion>> CorrectVersion(Guid id,
        [FromBody] RetroactivePersonUpdate.CorrectionRequest profile, CancellationToken cancellationToken)
    {
        var outcome = await Mediator.Send(new RetroactivePersonUpdate.Command(id, profile), cancellationToken);
        if (outcome.ArchiveId is { } archiveId)
        {
            return StatusCode(StatusCodes.Status201Created, new ProspectivePersonUpdate.CreatedVersion(id, archiveId));
        }

        if (outcome.MissingPerson)
        {
            return NotFound();
        }

        return outcome.Conflict ? Conflict(outcome.Error) : BadRequest(outcome.Error);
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
        var result = await Mediator.Send(new DeletePersonRelation.Command(relationId), cancellationToken);
        return result.IsSuccess ? NoContent() : NotFound();
    }

    /// <summary>
    /// Records a revised assertion for an existing relationship.
    /// </summary>
    [HttpPost("relations/{relationId:guid}/versions")]
    [ProducesResponseType<CreatePersonRelation.CreatedRelation>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreatePersonRelation.CreatedRelation>> ReviseRelation(Guid relationId,
        [FromBody] RevisePersonRelation.Revision profile, CancellationToken cancellationToken)
    {
        var outcome = await Mediator.Send(new RevisePersonRelation.Command(relationId, profile), cancellationToken);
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
    /// Creates a relationship and its first assertion between two active people.
    /// </summary>
    [HttpPost("relations")]
    [ProducesResponseType<CreatePersonRelation.CreatedRelation>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreatePersonRelation.CreatedRelation>> CreateRelation(
        [FromBody] CreatePersonRelation.Request request,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(request, cancellationToken);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : BadRequest(result.Error);
    }

    /// <summary>
    /// Previews or imports a legacy Encyclopedia dataset.
    /// </summary>
    [HttpPost("import")]
    [RequestSizeLimit(20 * 1024 * 1024)]
    [ProducesResponseType<ImportPeople.Report>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ImportPeople.Report>> Import(
        [FromBody] JsonElement body,
        [FromServices] IOptions<JsonOptions> jsonOptions,
        CancellationToken cancellationToken,
        [FromQuery] string? source,
        [FromQuery] bool dryRun = true)
    {
        try
        {
            var options = jsonOptions.Value.JsonSerializerOptions;
            var dataset = body.ValueKind == JsonValueKind.Array
                ? new ImportPeople.Dataset(body.Deserialize<List<ImportPeople.SourcePerson?>>(options)!, [])
                : body.Deserialize<ImportPeople.Dataset>(options);
            if (dataset?.People is null || dataset.PersonAssociations is null)
            {
                return BadRequest(new ProblemDetails { Title = "Supply People and PersonAssociations arrays." });
            }

            var report = await Mediator.Send(new ImportPeople.Command(source, dryRun, dataset.People,
                body.ValueKind == JsonValueKind.Array ? null : dataset.PersonAssociations), cancellationToken);
            return report.Issues.Count == 0 ? Ok(report) : BadRequest(report);
        }
        catch (JsonException exception)
        {
            ModelState.AddModelError(exception.Path ?? "$", "The value does not match the legacy import format.");
            return ValidationProblem(ModelState);
        }
        catch (PersonImportConflictException exception)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = exception.Message
            });
        }
    }

    /// <summary>
    /// Identifies the person created by the request.
    /// </summary>
    /// <param name="Id">The new person's identifier.</param>
    public sealed record CreatedPerson(Guid Id);
}
