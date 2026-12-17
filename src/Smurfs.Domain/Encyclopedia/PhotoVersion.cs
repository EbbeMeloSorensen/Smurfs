namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Records a photoâ€™s file path and description over a transaction-time interval.
/// </summary>
public class PhotoVersion
{
    private PhotoVersion()
    {
    }

    /// <summary>
    /// Creates a photo version with a new archive ID for the supplied photo.
    /// </summary>
    public PhotoVersion(Photo photo)
    {
        ArgumentNullException.ThrowIfNull(photo);

        Photo = photo;
        PhotoId = photo.Id;
    }

    /// <summary>
    /// Restores a photo version with its original archive ID and recording end.
    /// </summary>
    public PhotoVersion(Photo photo, Guid archiveId, DateTimeOffset supersededAt) : this(photo)
    {
        ArchiveId = archiveId;
        SupersededAt = supersededAt;
    }

    /// <summary>
    /// Gets the unique identifier of this recorded version.
    /// </summary>
    public Guid ArchiveId { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the stable identifier of the photo described by this version.
    /// </summary>
    public Guid PhotoId { get; private set; }

    /// <summary>
    /// Gets the photo identity associated with this version.
    /// </summary>
    public Photo Photo { get; private set; } = null!;

    /// <summary>
    /// Gets the inclusive recording instant from which this version was known.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the exclusive recording end, with the maximum timestamp denoting a current version.
    /// </summary>
    public DateTimeOffset SupersededAt { get; private set; } =
        DateTimeOffset.MaxValue;

    /// <summary>
    /// Gets the file path recorded for this version.
    /// </summary>
    public required string FilePath { get; init; }

    /// <summary>
    /// Gets the description, if supplied.
    /// </summary>
    public string? Description { get; init; }
}
