namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Identifies an Encyclopedia photo across its recorded profile versions.
/// </summary>
public class Photo
{
    /// <summary>
    /// Creates a photo identity with a generated ID.
    /// </summary>
    public Photo()
    {
    }

    /// <summary>
    /// Restores a photo identity and its original deletion timestamp.
    /// </summary>
    public Photo(Guid id, DateTimeOffset? deletedAt)
    {
        Id = id;
        DeletedAt = deletedAt;
    }

    /// <summary>
    /// Gets the stable photo identifier shared by all profile versions.
    /// </summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the creation timestamp of the photo identity, which can come from an imported source.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets when this photo was deleted in UTC, or null while active.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; private set; }
}
