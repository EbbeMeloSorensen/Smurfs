namespace Smurfs.Domain.Encyclopedia;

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

    public Guid Id { get; private set; } = Guid.NewGuid();

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets when this person was deleted in UTC, or null while active.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }
}
