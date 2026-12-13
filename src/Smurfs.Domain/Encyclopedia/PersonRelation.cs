namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Identifies a relationship across corrections to its recorded assertions.
/// </summary>
public sealed class PersonRelation
{
    /// <summary>
    /// Creates a relationship with a generated identity.
    /// </summary>
    public PersonRelation()
    {
    }

    /// <summary>
    /// Creates a relationship with a stable import identity.
    /// </summary>
    public PersonRelation(Guid id, DateTimeOffset? deletedAt = null)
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
