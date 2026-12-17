namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Identifies an Encyclopedia person across their recorded profile versions.
/// </summary>
public class Person
{
    /// <summary>
    /// Creates a person identity with a generated ID.
    /// </summary>
    public Person()
    {
    }

    /// <summary>
    /// Restores a person identity and its original deletion timestamp.
    /// </summary>
    public Person(Guid id, DateTimeOffset? deletedAt)
    {
        Id = id;
        DeletedAt = deletedAt;
    }

    /// <summary>
    /// Gets the stable person identifier shared by all profile versions.
    /// </summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the creation timestamp of the person identity, which can come from an imported source.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets when this person was deleted in UTC, or null while active.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }
}
