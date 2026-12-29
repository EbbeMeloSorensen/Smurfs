using System.Text.Json.Serialization;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Supplies the complete file path and optional metadata for a photo version.
/// </summary>
public abstract class PhotoContent
{
    private readonly EncyclopediaExport.CaptureDateRow? _captureDate;

    private readonly string? _dateTakenEvidence;

    private readonly string? _desiredSubfolder;

    /// <summary>
    /// Gets a single desired descriptive folder. Omission preserves the previous version and explicit null clears it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DesiredSubfolder
    {
        get => _desiredSubfolder;
        init
        {
            _desiredSubfolder = value;
            FolderSpecified = true;
        }
    }

    internal bool FolderSpecified { get; private init; }

    /// <summary>
    /// Gets the required file path to record without opening the file.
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
    public DateTime? DateTaken { get; init; }

    /// <summary>
    /// Gets the accepted calendar-only date in the same representation as native backups.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EncyclopediaExport.CaptureDateRow? CaptureDate
    {
        get => _captureDate;
        init
        {
            _captureDate = value;
            CaptureDateSpecified = true;
        }
    }

    /// <summary>
    /// Gets the evidence for the accepted date or the reason the date is unknown.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DateTakenEvidence
    {
        get => _dateTakenEvidence;
        init
        {
            _dateTakenEvidence = value;
            EvidenceSpecified = true;
        }
    }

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

    // Older editors omit both fields. An explicit JSON null in a correction removes the value.
    internal bool CaptureDateSpecified { get; private init; }

    internal bool EvidenceSpecified { get; private init; }

    internal string? Validate()
    {
        if (DesiredSubfolder != null && !ManagedPhotoPath.ValidSubfolder(DesiredSubfolder))
        {
            return "Supply one portable descriptive folder or null.";
        }

        if (string.IsNullOrWhiteSpace(FilePath))
        {
            return "FilePath is required.";
        }

        if (CaptureDate != null && DateTaken != null)
        {
            return "Supply either a local timestamp or a calendar date.";
        }

        try
        {
            CaptureDate?.ToDate();
        }
        catch (ArgumentException exception)
        {
            return $"Invalid capture date. {exception.Message}";
        }

        if (DateTaken is { Kind: not DateTimeKind.Unspecified })
        {
            return "Supply DateTaken as local camera time and use UtcOffset for the offset.";
        }

        if (UtcOffset is { } offset &&
            (offset < TimeSpan.FromHours(-14) || offset > TimeSpan.FromHours(14)))
        {
            return "UtcOffset must be between -14 and 14 hours.";
        }

        if (Width is <= 0 || Height is <= 0 || FileSize is < 0)
        {
            return "Image dimensions must be positive and file size cannot be negative.";
        }

        if (Orientation is < 1 or > 8)
        {
            return "EXIF orientation must be between 1 and 8.";
        }

        if (Altitude is double altitude && !double.IsFinite(altitude))
        {
            return "Altitude must be finite.";
        }

        if (FileHash is { } hash && (hash.Length != 64 || !hash.All(Uri.IsHexDigit)))
        {
            return "FileHash must contain 64 hexadecimal characters.";
        }

        return PlaceValidation.ValidateCoordinates(Latitude, Longitude);
    }

    internal UncertainDate? ResolveCalendar(PhotoVersion? previous) =>
        CaptureDateSpecified ? CaptureDate?.ToDate() : CalendarOf(previous);

    internal string? ResolveEvidence(PhotoVersion? previous) =>
        EvidenceSpecified ? DateTakenEvidence : previous?.DateTakenEvidence;

    internal bool Matches(PhotoVersion current, UncertainDate? calendar, string? evidence)
    {
        return FilePath.Trim() == current.FilePath &&
            Title == current.Title &&
            Description == current.Description &&
            Category == current.Category &&
            Source == current.Source &&
            Photographer == current.Photographer &&
            Copyright == current.Copyright &&
            DateTaken == current.DateTaken &&
            calendar == CalendarOf(current) &&
            evidence == current.DateTakenEvidence &&
            (!FolderSpecified || DesiredSubfolder == current.DesiredSubfolder) &&
            UtcOffset == current.UtcOffset &&
            Latitude == current.Latitude &&
            Longitude == current.Longitude &&
            Altitude == current.Altitude &&
            Width == current.Width &&
            Height == current.Height &&
            Orientation == current.Orientation &&
            FileSize == current.FileSize &&
            FileType == current.FileType &&
            CameraMake == current.CameraMake &&
            CameraModel == current.CameraModel &&
            FileHash == current.FileHash;
    }

    internal PhotoVersion CreateVersion(Photo photo, DateTimeOffset recordedAt, Guid? archiveId = null,
        DateTimeOffset? supersededAt = null, PhotoAsset? asset = null,
        PhotoVersion? previous = null)
    {
        return new PhotoVersion(photo, archiveId ?? Guid.NewGuid(), supersededAt ?? DateTimeOffset.MaxValue, asset)
        {
            RecordedAt = recordedAt,
            FilePath = archiveId.HasValue ? FilePath : FilePath.Trim(),
            Title = Title,
            Description = Description,
            Category = Category,
            Source = Source,
            Photographer = Photographer,
            Copyright = Copyright,
            DateTaken = DateTaken,
            CaptureDate = ResolveCalendar(previous),
            DateTakenEvidence = ResolveEvidence(previous),
            DesiredSubfolder = FolderSpecified ? DesiredSubfolder : previous?.DesiredSubfolder ??
                (archiveId == null && previous == null && asset != null ? ManagedPhotoPath.Subfolder(asset.RelativePath) : null),
            UtcOffset = UtcOffset,
            Latitude = Latitude,
            Longitude = Longitude,
            Altitude = Altitude,
            Width = Width,
            Height = Height,
            Orientation = Orientation,
            FileSize = FileSize,
            FileType = FileType,
            CameraMake = CameraMake,
            CameraModel = CameraModel,
            FileHash = FileHash
        };
    }

    private static UncertainDate? CalendarOf(PhotoVersion? version) =>
        version?.DateTaken == null ? version?.CaptureDate : null;
}
