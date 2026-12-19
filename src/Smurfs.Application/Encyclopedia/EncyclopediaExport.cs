using System.Text.Json.Serialization;
using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// A native Encyclopedia snapshot containing one object per domain row.
/// </summary>
public sealed record EncyclopediaExport(
    int FormatVersion,
    IReadOnlyList<EncyclopediaExport.IdentityRow> People,
    IReadOnlyList<EncyclopediaExport.PersonVersionRow> PersonVersions,
    IReadOnlyList<EncyclopediaExport.IdentityRow> PersonRelations,
    IReadOnlyList<EncyclopediaExport.PersonRelationVersionRow> PersonRelationVersions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Scope = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? Terms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.TermVersionRow>? TermVersions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? Places = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.PlaceVersionRow>? PlaceVersions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.IdentityRow>? TermRelations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<EncyclopediaExport.TermRelationVersionRow>? TermRelationVersions = null)
{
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
