using System.Globalization;
using Smurfs.Domain.Encyclopedia;
using static Smurfs.Application.Encyclopedia.EncyclopediaExport;

namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Keeps the accepted local time or calendar precision separate from raw source metadata.
/// </summary>
public sealed record AcceptedPhotoCapture(DateTime? DateTaken, CaptureDateRow? CaptureDate, TimeSpan? UtcOffset, string? Evidence)
{
    /// <summary>
    /// Gets the single established local year, if any.
    /// </summary>
    public int? Year => CaptureDateRow.ConfirmedYear(DateTaken, CaptureDate);
}

/// <summary>
/// Holds current catalog knowledge and physical location for an already registered original.
/// </summary>
public sealed record RegisteredPhotoPlacement(AcceptedPhotoCapture Capture, string? Subfolder, string RelativePath);

/// <summary>
/// Explains a placement without modifying the source evidence, catalog or filesystem.
/// </summary>
public sealed record PhotoPlacementDecision(PhotoMetadata Source, AcceptedPhotoCapture Accepted, string? Subfolder,
    string? RegisteredPath, bool InvalidEmbeddedDate, bool EmbeddedYearConflict, bool CatalogYearConflict, bool CatalogFolderConflict)
{
    /// <summary>
    /// Gets the expected folder, which can differ from the actual registered location.
    /// </summary>
    public string ExpectedFolder => ManagedPhotoPath.Folder(Accepted.Year, Subfolder);

    /// <summary>
    /// Keeps a registered path fixed. For new originals, tries the filename followed by deterministic collision suffixes.
    /// </summary>
    public IEnumerable<string> Candidates(string filename, string hash) =>
        RegisteredPath != null ? [RegisteredPath] : ManagedPhotoPath.Candidates(filename, Accepted.Year, hash, Subfolder);
}

/// <summary>
/// Resolves supplied placement and dating evidence once for all files in a selection.
/// </summary>
public sealed class PhotoPlacementPolicy
{
    private readonly int? _year;

    private readonly string? _subfolder;

    private readonly string? _evidence;

    /// <summary>
    /// Uses embedded capture evidence and flat year folders.
    /// </summary>
    public static PhotoPlacementPolicy Default { get; } = new();

    /// <summary>
    /// Validates independent batch options before scanning.
    /// </summary>
    public PhotoPlacementPolicy(int? year = null, string? subfolder = null, string? dateEvidence = null)
    {
        ManagedPhotoPath.Folder(year, subfolder);
        _year = year;
        _subfolder = subfolder;
        _evidence = string.IsNullOrWhiteSpace(dateEvidence) ? null : dateEvidence.Trim();
    }

    /// <summary>
    /// Reads a four-digit calendar year without accepting signs, whitespace or localized digits.
    /// </summary>
    public static int ParseYear(string value) =>
        value is { Length: 4 } && value.All(char.IsAsciiDigit) &&
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year > 0
            ? year : throw new ArgumentException("Supply a four-digit year from 0001 to 9999.");

    /// <summary>
    /// Preserves registered knowledge. Only new photos can receive a supplied year, folder or explanation.
    /// </summary>
    public PhotoPlacementDecision Decide(PhotoMetadata source, RegisteredPhotoPlacement? registered = null)
    {
        var embedded = source.CaptureYear;
        var raw = source.OriginalDateText;
        var invalid = source.DateTaken == null && source.CaptureDate == null && !string.IsNullOrWhiteSpace(raw);
        var conflict = _year is { } supplied && (embedded != null && embedded != supplied ||
            source.CaptureDate?.EarliestDate?.Year > supplied || source.CaptureDate?.LatestDate?.Year < supplied);
        if (registered != null)
        {
            ManagedPhotoPath.Validate(registered.RelativePath);
            var acceptedYear = registered.Capture.Year;
            var catalogConflict = acceptedYear != null &&
                ((_year != null && acceptedYear != _year) || (embedded != null && acceptedYear != embedded));
            return new(source, registered.Capture, registered.Subfolder, registered.RelativePath, invalid, conflict,
                catalogConflict, _subfolder != null && !string.Equals(_subfolder, registered.Subfolder, StringComparison.OrdinalIgnoreCase));
        }

        AcceptedPhotoCapture capture;
        if (_year is { } year && embedded != year)
        {
            var evidence = "Operator supplied year " + year.ToString("D4", CultureInfo.InvariantCulture) + ".";
            if (invalid)
            {
                evidence += " Invalid EXIF DateTimeOriginal: " + raw;
            }
            else if (conflict || source.CaptureDate != null)
            {
                var original = raw ?? source.DateTaken?.ToString("O", CultureInfo.InvariantCulture) ??
                    FormattableString.Invariant($"{source.CaptureDate?.EarliestDate:yyyy-MM-dd} to {source.CaptureDate?.LatestDate:yyyy-MM-dd}");
                evidence += conflict ? " Conflicting original capture date: " + original : " Original capture date: " + original;
            }

            capture = new(null, CaptureDateRow.FromDate(UncertainDate.FromYear(year)), null, Explain(evidence));
        }
        else
        {
            var evidence = source.CaptureDate == null || raw == null ? null : "EXIF DateTimeOriginal: " + raw;
            var offset = source.UtcOffset;
            capture = new(source.DateTaken, source.CaptureDate,
                source.DateTaken != null && offset != null && TimeSpan.TryParse(offset.TrimStart('+'), CultureInfo.InvariantCulture, out var value)
                    ? value : null, Explain(evidence));
        }

        return new(source, capture, _subfolder, null, invalid, conflict, false, false);
    }

    private string? Explain(string? evidence) =>
        evidence == null ? _evidence : _evidence == null ? evidence : evidence + " " + _evidence;
}
