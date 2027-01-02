using System.Text.Json.Serialization;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// A native Encyclopedia snapshot containing one object per domain row.
/// </summary>
public sealed record EncyclopediaExport(
    [property: JsonPropertyOrder(-2)] int FormatVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? People = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.PersonVersionRow>? PersonVersions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? PersonRelations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.PersonRelationVersionRow>? PersonRelationVersions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull), JsonPropertyOrder(-1)] string? Scope = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? Terms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.TermVersionRow>? TermVersions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? Places = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.PlaceVersionRow>? PlaceVersions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? TermRelations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.TermRelationVersionRow>? TermRelationVersions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? Photos = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.PhotoVersionRow>? PhotoVersions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.PhotoAssetRow>? PhotoAssets = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.PhotoImportSourceRow>? PhotoImportSources = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PhotoRepositoryIdentity? PhotoRepository = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PhotoSourceCollection>? PhotoSourceCollections = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? UnnamedPhotoSourceIds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PhotoRegistrationReceipt>? PhotoRegistrationReceipts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PhotoBulkReceipt>? PhotoBulkReceipts = null)
{
    /// <summary>
    /// Identifies the native JSON format written for every export scope.
    /// </summary>
    public const int CurrentFormatVersion = 10;

    /// <summary>
    /// Stores inclusive calendar bounds and only the nominal components actually supplied.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record CaptureDateRow(string Precision, DateOnly? EarliestDate, DateOnly? LatestDate,
        int? NominalYear = null, int? NominalMonth = null, int? NominalDay = null)
    {
        /// <summary>
        /// Exports calendar-only evidence. Exact camera timestamps remain in DateTaken.
        /// </summary>
        public static CaptureDateRow? FromVersion(PhotoVersion version) =>
            version.DateTaken == null && version.CaptureDate is { } date ? FromDate(date) : null;

        /// <summary>
        /// Encodes the supplied calendar evidence without manufacturing a time of day.
        /// </summary>
        public static CaptureDateRow FromDate(UncertainDate date) =>
            new(date.Precision.ToString(), date.EarliestDate, date.LatestDate,
                date.NominalYear, date.NominalMonth, date.NominalDay);

        internal static int? ConfirmedYear(DateTime? localTime, CaptureDateRow? calendar) =>
            localTime is { } timestamp ? UncertainDate.FromDate(DateOnly.FromDateTime(timestamp)).ConfirmedYear
                : calendar?.ToDate().ConfirmedYear;

        internal UncertainDate ToDate()
        {
            if (Precision == null || !Enum.IsDefined(typeof(DatePrecision), Precision))
            {
                throw new ArgumentException("Supply Year, Month, Day or Range as the capture precision.");
            }

            return UncertainDate.FromParts(Enum.Parse<DatePrecision>(Precision), EarliestDate, LatestDate,
                NominalYear, NominalMonth, NominalDay);
        }
    }

    /// <summary>
    /// Preserves a managed original's identity and metadata without embedding its bytes.
    /// </summary>
    public sealed record PhotoAssetRow(Guid Id, DateTimeOffset CreatedAt, string RelativePath, string FileHash,
        long FileSize, string FileType, int? Width, int? Height, int? Orientation, string? CameraMake, string? CameraModel);

    /// <summary>
    /// Preserves one occurrence in a source collection, including its original spelling and raw metadata.
    /// </summary>
    public sealed record PhotoImportSourceRow(Guid Id, Guid PhotoAssetId, Guid SourceId, string OriginalFileName,
        string OriginalRelativePath, DateTimeOffset ImportedAt, string? ExtractedMetadata);

    /// <summary>
    /// Stores the complete metadata and original recording interval of a photo registration.
    /// </summary>
    public sealed class PhotoVersionRow : PhotoContent
    {
        /// <summary>
        /// Gets the original version identifier.
        /// </summary>
        public required Guid ArchiveId { get; init; }

        /// <summary>
        /// Gets the associated photo identifier.
        /// </summary>
        public required Guid PhotoId { get; init; }

        /// <summary>
        /// Gets the managed original referenced by this version, if any.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? PhotoAssetId { get; init; }

        /// <summary>
        /// Gets the inclusive start of this version in UTC.
        /// </summary>
        public required DateTimeOffset RecordedAt { get; init; }

        /// <summary>
        /// Gets the exclusive end of this version in UTC.
        /// </summary>
        public required DateTimeOffset SupersededAt { get; init; }

        internal string? ValidateVersion(int format)
        {
            if (format < 9 && DesiredSubfolder != null)
            {
                return "Descriptive folders require format 9.";
            }

            if (format < 8 && (CaptureDate != null || DateTakenEvidence != null))
            {
                return "Calendar dates and dating evidence require format 8.";
            }

            return Validate();
        }
    }

    /// <summary>
    /// Stores the directed assertion and its transaction-time interval.
    /// </summary>
    public sealed record TermRelationVersionRow(Guid ArchiveId, Guid RelationId, Guid SubjectTermId,
        Guid ObjectTermId, string Description, DateTimeOffset RecordedAt, DateTimeOffset SupersededAt);

    /// <summary>
    /// Stores a place version with its original archive ID, recording bounds and coordinates.
    /// </summary>
    public sealed record PlaceVersionRow(Guid ArchiveId, Guid PlaceId, DateTimeOffset RecordedAt,
        DateTimeOffset SupersededAt, string Name, double? Latitude, double? Longitude);

    /// <summary>
    /// Stores the complete content and transaction-time bounds of a glossary version.
    /// </summary>
    public sealed record TermVersionRow(Guid ArchiveId, Guid TermId, DateTimeOffset RecordedAt,
        DateTimeOffset SupersededAt, string Name, string? Description,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Category = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Source = null);

    /// <summary>
    /// Stores the lifetime of an Encyclopedia identity in recording time.
    /// </summary>
    public sealed record IdentityRow(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset? DeletedAt);

    /// <summary>
    /// Stores the scalar values and foreign key of one person profile version.
    /// </summary>
    public sealed record PersonVersionRow(
        Guid ArchiveId, Guid PersonId, DateTimeOffset RecordedAt, DateTimeOffset SupersededAt,
        DateOnly ValidFrom, DateOnly ValidTo, string? FirstName, string? Surname, string? Nickname,
        string? Category, string? Description, Gender? Gender, string? StreetAddress, string? PostalCode,
        string? City, string? Country, string? PhoneNumber, string? EmailAddress,
        DateOnly? LatestPossibleBirthDate, DateOnly? EarliestPossibleDeathDate);

    /// <summary>
    /// Stores the scalar values and foreign keys of one relation version.
    /// </summary>
    public sealed record PersonRelationVersionRow(
        Guid ArchiveId, Guid RelationId, Guid SubjectPersonId, Guid ObjectPersonId, string Description,
        DateOnly? ValidFrom, DateOnly? ValidTo, DateTimeOffset RecordedAt, DateTimeOffset SupersededAt);
}
