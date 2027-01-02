using System.Text.Json.Serialization;

namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Reports the read status, detected format and available source evidence for one file.
/// </summary>
public sealed record PhotoMetadata(string Status, string? Format = null)
{
    /// <summary>
    /// Extraction evidence stored with this occurrence.
    /// </summary>
    public IReadOnlyList<MetadataFinding> Diagnostics { get; init; } = [];

    /// <summary>
    /// Highest extraction severity, independent of placement conflicts.
    /// </summary>
    public string Severity => Status is "unreadable" or "readError" ? "error" :
        Diagnostics.Any(x => x.Severity == "warning") ? "warning" : Diagnostics.Count > 0 ? "information" : "none";

    /// <summary>
    /// Classifies capture evidence independently of the supplied year.
    /// </summary>
    public string CaptureDateStatus => DateTaken != null ? "complete" : CaptureDate != null ? "partial" :
        OriginalDateText == null ? "missing" : "invalid";

    /// <summary>
    /// Stored pixel width before orientation.
    /// </summary>
    public int? Width { get; init; }

    /// <summary>
    /// Stored pixel height before orientation.
    /// </summary>
    public int? Height { get; init; }

    /// <summary>
    /// Camera manufacturer.
    /// </summary>
    public string? CameraMake { get; init; }

    /// <summary>
    /// Camera model.
    /// </summary>
    public string? CameraModel { get; init; }

    /// <summary>
    /// Original EXIF orientation code.
    /// </summary>
    public int? Orientation { get; init; }

    /// <summary>
    /// Local capture time without offset conversion.
    /// </summary>
    public DateTime? DateTaken { get; init; }

    /// <summary>
    /// Original capture date text, including incomplete dates.
    /// </summary>
    public string? OriginalDateText { get; init; }

    /// <summary>
    /// Calendar-only evidence from a partial original capture date.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EncyclopediaExport.CaptureDateRow? CaptureDate { get; init; }

    /// <summary>
    /// Year established by the original local timestamp or both possible calendar bounds.
    /// </summary>
    public int? CaptureYear => EncyclopediaExport.CaptureDateRow.ConfirmedYear(DateTaken, CaptureDate);

    /// <summary>
    /// Original camera offset text.
    /// </summary>
    public string? UtcOffset { get; init; }

    /// <summary>
    /// Local digitization time, independent of capture time.
    /// </summary>
    public DateTime? DateDigitized { get; init; }

    /// <summary>
    /// Signed latitude in degrees.
    /// </summary>
    public double? Latitude { get; init; }

    /// <summary>
    /// Signed longitude in degrees.
    /// </summary>
    public double? Longitude { get; init; }

    /// <summary>
    /// Altitude in metres relative to sea level.
    /// </summary>
    public double? Altitude { get; init; }
}
