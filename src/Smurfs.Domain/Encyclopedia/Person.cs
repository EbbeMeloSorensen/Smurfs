namespace Smurfs.Domain.Encyclopedia;

public class Person
{
    public Guid Id { get; private set; } = Guid.NewGuid();

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets when this person was deleted in UTC, or null while active.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }
}
