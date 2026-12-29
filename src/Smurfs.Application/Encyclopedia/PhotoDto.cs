using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Describes a photo as recorded at the requested instant.
/// </summary>
public sealed class PhotoDto
{
    /// <summary>
    /// Gets the stable photo identifier.
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>
    /// Gets the UTC creation instant of the photo.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets the identifier of the selected version.
    /// </summary>
    public required Guid ArchiveId { get; init; }

    /// <summary>
    /// Gets the recording instant of the selected version.
    /// </summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>
    /// Gets the file path recorded for this version.
    /// </summary>
    public required string FilePath { get; init; }

    /// <summary>
    /// Gets the stable managed original referenced by this version, if any.
    /// </summary>
    public Guid? PhotoAssetId { get; init; }

    /// <summary>
    /// Gets the current repository location independently of the recorded path and knowledge date.
    /// </summary>
    public string? ManagedRelativePath { get; init; }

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
    /// Gets the accepted calendar-only value at the requested knowledge instant.
    /// </summary>
    public EncyclopediaExport.CaptureDateRow? CaptureDate { get; init; }

    /// <summary>
    /// Gets the placement year established by the selected version, including a historical snapshot.
    /// </summary>
    public int? ConfirmedCaptureYear => EncyclopediaExport.CaptureDateRow.ConfirmedYear(DateTaken, CaptureDate);

    /// <summary>
    /// Gets the supporting evidence recorded on this version.
    /// </summary>
    public string? DateTakenEvidence { get; init; }

    /// <summary>
    /// Gets the desired descriptive folder for this version independently of the managed asset location.
    /// </summary>
    public string? DesiredSubfolder { get; init; }

    /// <summary>
    /// Gets the managed folder implied by this version's accepted capture date and descriptive folder.
    /// </summary>
    public string? ExpectedFolder => PhotoAssetId == null ? null : ManagedPhotoPath.Folder(ConfirmedCaptureYear, DesiredSubfolder);

    /// <summary>
    /// Compares the registered directory with this version's expected folder without accessing the filesystem.
    /// </summary>
    public bool DiffersFromExpectedFolder
    {
        get
        {
            if (ManagedRelativePath == null || ExpectedFolder is not { } expected)
            {
                return false;
            }

            var path = ManagedRelativePath.Replace('\\', '/');
            var separator = path.LastIndexOf('/');
            return separator < 0 || !path.AsSpan(0, separator).Equals(expected, StringComparison.OrdinalIgnoreCase);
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
}
