namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Records a directed relationship between terms over transaction time.
/// </summary>
public sealed class TermRelationVersion
{
    private TermRelationVersion()
    {
    }

    /// <summary>
    /// Creates an assertion for the supplied relationship identity.
    /// </summary>
    public TermRelationVersion(TermRelation relation)
    {
        ArgumentNullException.ThrowIfNull(relation);

        Relation = relation;
        RelationId = relation.Id;
    }

    /// <summary>
    /// Restores a relation version with its original archive ID and recording end.
    /// </summary>
    public TermRelationVersion(TermRelation relation, Guid archiveId, DateTimeOffset supersededAt) : this(relation)
    {
        ArchiveId = archiveId;
        SupersededAt = supersededAt;
    }

    /// <summary>
    /// Gets the unique version identifier.
    /// </summary>
    public Guid ArchiveId { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the stable identifier of the relationship.
    /// </summary>
    public Guid RelationId { get; private set; }

    /// <summary>
    /// Gets the relationship identity for this assertion.
    /// </summary>
    public TermRelation Relation { get; private set; } = null!;

    /// <summary>
    /// Gets the subject term identifier.
    /// </summary>
    public required Guid SubjectTermId { get; init; }

    /// <summary>
    /// Gets the term the wording is about.
    /// </summary>
    public Term SubjectTerm { get; private set; } = null!;

    /// <summary>
    /// Gets the object term identifier.
    /// </summary>
    public required Guid ObjectTermId { get; init; }

    /// <summary>
    /// Gets the term to which the subject is related.
    /// </summary>
    public Term ObjectTerm { get; private set; } = null!;

    /// <summary>
    /// Gets the wording read from subject to object.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// Gets the UTC instant from which this assertion was recorded.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the exclusive recording end, with the maximum timestamp for a current assertion.
    /// </summary>
    public DateTimeOffset SupersededAt { get; private set; } = DateTimeOffset.MaxValue;
}
