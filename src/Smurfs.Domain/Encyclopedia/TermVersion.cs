namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Records a termâ€™s name and description over a transaction-time interval.
/// </summary>
public class TermVersion
{
    private TermVersion()
    {
    }

    /// <summary>
    /// Creates a term version with a new archive ID for the supplied term.
    /// </summary>
    public TermVersion(Term term)
    {
        ArgumentNullException.ThrowIfNull(term);

        Term = term;
        TermId = term.Id;
    }

    /// <summary>
    /// Restores a term version with its original archive ID and recording end.
    /// </summary>
    public TermVersion(Term term, Guid archiveId, DateTimeOffset supersededAt) : this(term)
    {
        ArchiveId = archiveId;
        SupersededAt = supersededAt;
    }

    /// <summary>
    /// Gets the unique identifier of this recorded version.
    /// </summary>
    public Guid ArchiveId { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the stable identifier of the term described by this version.
    /// </summary>
    public Guid TermId { get; private set; }

    /// <summary>
    /// Gets the term identity associated with this version.
    /// </summary>
    public Term Term { get; private set; } = null!;

    /// <summary>
    /// Gets the inclusive recording instant from which this version was known.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the exclusive recording end, with the maximum timestamp denoting a current version.
    /// </summary>
    public DateTimeOffset SupersededAt { get; private set; } =
        DateTimeOffset.MaxValue;

    /// <summary>
    /// Gets the name recorded for this version.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the description, if supplied.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the category of the term, if supplied.
    /// </summary>
    public string? Category { get; init; }

    /// <summary>
    /// Gets the source of the term information, if supplied.
    /// </summary>
    public string? Source { get; init; }
}
