using Microsoft.AspNetCore.Mvc;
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
    public async Task<ActionResult<IReadOnlyList<PersonRelationDto>>> GetRelations(
        Guid id, [FromQuery] DateOnly? validOn, [FromQuery] DateTimeOffset? knownAt,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListPersonRelations.Query(id, validOn, knownAt), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : NotFound();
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
    /// Returns every non-superseded profile version for an active person.
    /// </summary>
    [HttpGet("{id:guid}/versions")]
    [ProducesResponseType<IReadOnlyList<PersonDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PersonDto>>> GetVersions(Guid id,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(new ListPersonVersions.Query(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : NotFound();
    }

    /// <summary>
    /// Schedules a replacement profile for an existing person.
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
    /// Previews or imports a JSON array of legacy Encyclopedia people.
    /// </summary>
    [HttpPost("import")]
    [RequestSizeLimit(20 * 1024 * 1024)]
    [ProducesResponseType<ImportPeople.Report>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ImportPeople.Report>> Import(
        [FromBody] List<ImportPeople.SourcePerson?> records,
        CancellationToken cancellationToken,
        [FromQuery] string? source,
        [FromQuery] bool dryRun = true)
    {
        try
        {
            var report = await Mediator.Send(new ImportPeople.Command(source, dryRun, records), cancellationToken);
            return report.Issues.Count == 0 ? Ok(report) : BadRequest(report);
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
