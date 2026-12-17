namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Records a placeÃƒÂ¢Ã¢â€šÂ¬Ã¢â€žÂ¢s name and optional coordinates over a transaction-time interval.
/// </summary>
public class PlaceVersion
{
    private PlaceVersion()
    {
    }

    /// <summary>
    /// Creates a place version with a new archive ID for the supplied place.
    /// </summary>
    public PlaceVersion(Place place)
    {
        ArgumentNullException.ThrowIfNull(place);

        Place = place;
        PlaceId = place.Id;
    }

    /// <summary>
    /// Restores a place version with its original archive ID and recording end.
    /// </summary>
    public PlaceVersion(Place place, Guid archiveId, DateTimeOffset supersededAt) : this(place)
    {
        ArchiveId = archiveId;
        SupersededAt = supersededAt;
    }

    /// <summary>
    /// Gets the unique identifier of this recorded version.
    /// </summary>
    public Guid ArchiveId { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the stable identifier of the place described by this version.
    /// </summary>
    public Guid PlaceId { get; private set; }

    /// <summary>
    /// Gets the place identity associated with this version.
    /// </summary>
    public Place Place { get; private set; } = null!;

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
    /// Gets the name recorded for this version.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets the latitude of the place, if known.
    /// </summary>
    public double? Latitude { get; init; }

    /// <summary>
    /// Gets the longitude of the place, if known.
    /// </summary>
    public double? Longitude { get; init; }
}
