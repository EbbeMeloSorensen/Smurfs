namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Records a photoâ€™s file path and description over a transaction-time interval.
/// </summary>
public class PhotoVersion
{
    private DateTime? _dateTaken;

    private DatePrecision? _capturePrecision;

    private DateOnly? _earliestCaptureDate;

    private DateOnly? _latestCaptureDate;

    private int? _nominalYear;

    private int? _nominalMonth;

    private int? _nominalDay;

    private PhotoVersion()
    {
    }

    /// <summary>
    /// Creates a photo version with a new archive ID for the supplied photo.
    /// </summary>
    public PhotoVersion(Photo photo) : this(photo, null)
    {
    }

    /// <summary>
    /// Creates a photo version with a new archive ID and an optional managed image asset.
    /// </summary>
    public PhotoVersion(Photo photo, PhotoAsset? photoAsset)
    {
        ArgumentNullException.ThrowIfNull(photo);

        Photo = photo;
        PhotoId = photo.Id;
        PhotoAsset = photoAsset;
        PhotoAssetId = photoAsset?.Id;
    }

    /// <summary>
    /// Restores a photo version with its original archive ID and recording end.
    /// </summary>
    public PhotoVersion(Photo photo, Guid archiveId, DateTimeOffset supersededAt) : this(photo, archiveId, supersededAt, null)
    {
    }

    /// <summary>
    /// Restores a photo version with its original archive ID, recording end and optional managed asset.
    /// </summary>
    public PhotoVersion(Photo photo, Guid archiveId, DateTimeOffset supersededAt, PhotoAsset? photoAsset)
        : this(photo, photoAsset)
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
    /// Gets the stable identifier of the managed image asset, if one is linked.
    /// </summary>
    public Guid? PhotoAssetId { get; private set; }

    /// <summary>
    /// Gets the managed image asset shared by versions that refer to the same original file.
    /// </summary>
    public PhotoAsset? PhotoAsset { get; private set; }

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
    /// Gets the title of the photograph.
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Gets the description, if supplied.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets the category assigned to the photograph.
    /// </summary>
    public string? Category { get; init; }

    /// <summary>
    /// Gets the source from which the photograph was obtained.
    /// </summary>
    public string? Source { get; init; }

    /// <summary>
    /// Gets the name of the photographer.
    /// </summary>
    public string? Photographer { get; init; }

    /// <summary>
    /// Gets the copyright notice for the photograph.
    /// </summary>
    public string? Copyright { get; init; }

    /// <summary>
    /// Gets the local date and time of capture, with the UTC offset stored separately.
    /// </summary>
    public DateTime? DateTaken
    {
        get => _dateTaken;
        init
        {
            if (value != null && _capturePrecision != null)
            {
                throw new ArgumentException("Supply either a local timestamp or a calendar date.");
            }

            _dateTaken = value;
        }
    }

    /// <summary>
    /// Gets the accepted calendar date, deriving an exact day from a local camera timestamp when available.
    /// Set this instead of DateTaken when no time of day is known.
    /// </summary>
    public UncertainDate? CaptureDate
    {
        get => _capturePrecision is { } precision
            ? UncertainDate.FromParts(precision, _earliestCaptureDate, _latestCaptureDate, _nominalYear, _nominalMonth, _nominalDay)
            : DateTaken is { } timestamp ? UncertainDate.FromDate(DateOnly.FromDateTime(timestamp)) : null;
        init
        {
            if (value != null && DateTaken != null)
            {
                throw new ArgumentException("Supply either a local timestamp or a calendar date.");
            }

            _capturePrecision = value?.Precision;
            _earliestCaptureDate = value?.EarliestDate;
            _latestCaptureDate = value?.LatestDate;
            _nominalYear = value?.NominalYear;
            _nominalMonth = value?.NominalMonth;
            _nominalDay = value?.NominalDay;
        }
    }

    /// <summary>
    /// Gets the local clock reading only when a timestamp was supplied.
    /// </summary>
    public TimeOnly? TimeTaken => DateTaken is { } timestamp ? TimeOnly.FromDateTime(timestamp) : null;

    /// <summary>
    /// Gets the evidence for the accepted date or the reason it is unknown.
    /// </summary>
    public string? DateTakenEvidence { get; init; }

    /// <summary>
    /// Gets the desired descriptive folder for this version independently of the managed asset location.
    /// </summary>
    public string? DesiredSubfolder { get; init; }

    /// <summary>
    /// Gets the offset from UTC at capture, or null if unknown.
    /// </summary>
    public TimeSpan? UtcOffset { get; init; }

    /// <summary>
    /// Gets the capture latitude in decimal degrees, positive north.
    /// </summary>
    public double? Latitude { get; init; }

    /// <summary>
    /// Gets the capture longitude in decimal degrees, positive east.
    /// </summary>
    public double? Longitude { get; init; }

    /// <summary>
    /// Gets the capture altitude in metres above sea level.
    /// </summary>
    public double? Altitude { get; init; }

    /// <summary>
    /// Gets the stored image width in pixels before applying orientation.
    /// </summary>
    public int? Width { get; init; }

    /// <summary>
    /// Gets the stored image height in pixels before applying orientation.
    /// </summary>
    public int? Height { get; init; }

    /// <summary>
    /// Gets the EXIF orientation code (1 through 8).
    /// </summary>
    public int? Orientation { get; init; }

    /// <summary>
    /// Gets the size of the image file in bytes.
    /// </summary>
    public long? FileSize { get; init; }

    /// <summary>
    /// Gets the image file format, such as JPEG or PNG.
    /// </summary>
    public string? FileType { get; init; }

    /// <summary>
    /// Gets the manufacturer of the camera.
    /// </summary>
    public string? CameraMake { get; init; }

    /// <summary>
    /// Gets the model of the camera.
    /// </summary>
    public string? CameraModel { get; init; }

    /// <summary>
    /// Gets the hexadecimal SHA-256 hash of the file contents.
    /// </summary>
    public string? FileHash { get; init; }
}
