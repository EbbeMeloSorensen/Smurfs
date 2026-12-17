namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Identifies an Encyclopedia place across its recorded profile versions.
/// </summary>
public class Place
{
    /// <summary>
    /// Creates a place identity with a generated ID.
    /// </summary>
    public Place()
    {
    }

    /// <summary>
    /// Restores a place identity and its original deletion timestamp.
    /// </summary>
    public Place(Guid id, DateTimeOffset? deletedAt)
    {
        Id = id;
        DeletedAt = deletedAt;
    }

    /// <summary>
    /// Gets the stable place identifier shared by all profile versions.
    /// </summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the creation timestamp of the place identity, which can come from an imported source.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets when this place was deleted in UTC, or null while active.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }
}
