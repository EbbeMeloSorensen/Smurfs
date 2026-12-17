namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Identifies an Encyclopedia term across its recorded profile versions.
/// </summary>
public class Term
{
    /// <summary>
    /// Creates a term identity with a generated ID.
    /// </summary>
    public Term()
    {
    }

    /// <summary>
    /// Restores a term identity and its original deletion timestamp.
    /// </summary>
    public Term(Guid id, DateTimeOffset? deletedAt)
    {
        Id = id;
        DeletedAt = deletedAt;
    }

    /// <summary>
    /// Gets the stable term identifier shared by all profile versions.
    /// </summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the creation timestamp of the term identity, which can come from an imported source.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets when this term was deleted in UTC, or null while active.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }
}
