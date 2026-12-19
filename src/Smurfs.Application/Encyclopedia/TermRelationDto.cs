namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Identifies a relationship and its assertion at the requested knowledge instant.
/// </summary>
public sealed record TermRelationDto(
    Guid Id, Guid ArchiveId, Guid SubjectTermId, Guid ObjectTermId,
    string Description, string SubjectName, string ObjectName);
