    namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Records one directional relationship assertion over valid and recording time.
/// </summary>
public sealed class PersonRelationVersion
{
    private PersonRelationVersion()
    {
    }

    /// <summary>
    /// Creates an assertion for the supplied relationship identity.
    /// </summary>
    public PersonRelationVersion(PersonRelation relation)
    {
        ArgumentNullException.ThrowIfNull(relation);

        Relation = relation;
        RelationId = relation.Id;
    }

    /// <summary>
    /// Restores a relation version with its original archive ID and recording end.
    /// </summary>
    public PersonRelationVersion(PersonRelation relation, Guid archiveId, DateTimeOffset supersededAt) : this(relation)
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
    public PersonRelation Relation { get; private set; } = null!;

    /// <summary>
    /// Gets the subject person identifier.
    /// </summary>
    public required Guid SubjectPersonId { get; init; }

    /// <summary>
    /// Gets the person the wording is about.
    /// </summary>
    public Person SubjectPerson { get; private set; } = null!;

    /// <summary>
    /// Gets the object person identifier.
    /// </summary>
    public required Guid ObjectPersonId { get; init; }

    /// <summary>
    /// Gets the person to whom the subject is related.
    /// </summary>
    public Person ObjectPerson { get; private set; } = null!;

    /// <summary>
    /// Gets the wording read from subject to object.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// Gets the inclusive valid start, or null when unknown.
    /// </summary>
    public DateOnly? ValidFrom { get; init; }

    /// <summary>
    /// Gets the exclusive valid end, null when unknown, or the maximum date for an open end.
    /// </summary>
    public DateOnly? ValidTo { get; init; }

    /// <summary>
    /// Gets the UTC instant from which this assertion was recorded.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the exclusive recording end, with the maximum timestamp for a current assertion.
    /// </summary>
    public DateTimeOffset SupersededAt { get; private set; } = DateTimeOffset.MaxValue;
}
