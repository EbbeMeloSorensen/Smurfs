namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Identifies a relationship and its assertion at the requested valid and recording times.
/// </summary>
public sealed record PersonRelationDto(
    Guid Id, Guid ArchiveId, Guid SubjectPersonId, Guid ObjectPersonId,
    string Description, DateOnly? ValidFrom, DateOnly? ValidTo, string? SubjectName = null, string? ObjectName = null);
