namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Identifies a relationship between terms without a valid-time interval.
/// </summary>
public sealed class TermRelation
{
    /// <summary>
    /// Creates a relationship with a generated identity.
    /// </summary>
    public TermRelation()
    {
    }

    /// <summary>
    /// Creates a relationship with a stable import identity.
    /// </summary>
    public TermRelation(Guid id, DateTimeOffset? deletedAt = null)
    {
        Id = id;
        DeletedAt = deletedAt;
    }

    /// <summary>
    /// Gets the stable relationship identifier.
    /// </summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the UTC instant at which the relationship was first recorded.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets the UTC soft-deletion instant, or null for an active relationship.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }
}
