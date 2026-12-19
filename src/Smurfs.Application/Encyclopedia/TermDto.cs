namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Describes a glossary term as recorded at the requested instant.
/// </summary>
public sealed class TermDto
{
    /// <summary>
    /// Gets the stable term identifier.
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>
    /// Gets the UTC creation instant of the term.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets the identifier of the selected version.
    /// </summary>
    public required Guid ArchiveId { get; init; }

    /// <summary>
    /// Gets the recording instant of the selected version.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the recorded term name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the description, if supplied.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the optional category of the term.
    /// </summary>
    public string? Category { get; init; }

    /// <summary>
    /// Gets the optional source of the term.
    /// </summary>
    public string? Source { get; init; }
}
