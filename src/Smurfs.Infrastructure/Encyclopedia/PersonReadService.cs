using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Core;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Infrastructure.Encyclopedia;

/// <summary>
/// Projects Encyclopedia profiles and relationships from the shared AppData context without tracking.
/// </summary>
public sealed class PersonReadService(DataContext context) : IPersonReadService
{
    private static readonly Expression<Func<PersonVersion, PersonDto>> ToPerson = version => new PersonDto
    {
        Id = version.PersonId,
        CreatedAt = version.Person.CreatedAt,
        ArchiveId = version.ArchiveId,
        RecordedAt = version.RecordedAt,
        ValidFrom = version.ValidFrom,
        ValidTo = version.ValidTo,
        FirstName = version.FirstName,
        Surname = version.Surname,
        Nickname = version.Nickname,
        Category = version.Category,
        Description = version.Description,
        Gender = version.Gender,
        StreetAddress = version.StreetAddress,
        PostalCode = version.PostalCode,
        City = version.City,
        Country = version.Country,
        PhoneNumber = version.PhoneNumber,
        EmailAddress = version.EmailAddress,
        LatestPossibleBirthDate = version.LatestPossibleBirthDate,
        EarliestPossibleDeathDate = version.EarliestPossibleDeathDate
    };

    /// <inheritdoc />
    public Task<EncyclopediaExport> ExportAsync(CancellationToken cancellationToken, DataScope scope = DataScope.People) =>
        ReadSnapshotAsync(scope, currentOnly: false, cancellationToken);

    /// <inheritdoc />
    public Task<EncyclopediaExport> ReadCurrentSnapshotAsync(CancellationToken cancellationToken, DataScope scope = DataScope.People) =>
        ReadSnapshotAsync(scope, currentOnly: true, cancellationToken);

    private async Task<EncyclopediaExport> ReadSnapshotAsync(DataScope scope, bool currentOnly, CancellationToken cancellationToken)
    {
        var isolation = context.Database.IsSqlite() ? IsolationLevel.Serializable : IsolationLevel.RepeatableRead;
        await using var transaction = await context.Database.BeginTransactionAsync(isolation, cancellationToken);

        var includePeople = scope is DataScope.People or DataScope.Entire;
        var people = includePeople ? await context.People.AsNoTracking()
            .Select(person => new EncyclopediaExport.IdentityRow(person.Id, person.CreatedAt, person.DeletedAt))
            .ToListAsync(cancellationToken) : null;
        var personVersions = includePeople ? await context.PersonVersions.AsNoTracking()
            .Where(version => !currentOnly || version.SupersededAt == DateTimeOffset.MaxValue)
            .Select(version => new EncyclopediaExport.PersonVersionRow(
                version.ArchiveId, version.PersonId, version.RecordedAt, version.SupersededAt,
                version.ValidFrom, version.ValidTo, version.FirstName, version.Surname, version.Nickname,
                version.Category, version.Description, version.Gender, version.StreetAddress, version.PostalCode,
                version.City, version.Country, version.PhoneNumber, version.EmailAddress,
                version.LatestPossibleBirthDate, version.EarliestPossibleDeathDate))
            .ToListAsync(cancellationToken) : null;
        var relations = includePeople ? await context.PersonRelations.AsNoTracking()
            .Select(relation => new EncyclopediaExport.IdentityRow(relation.Id, relation.CreatedAt, relation.DeletedAt))
            .ToListAsync(cancellationToken) : null;
        var relationVersions = includePeople ? await context.PersonRelationVersions.AsNoTracking()
            .Where(version => !currentOnly || version.SupersededAt == DateTimeOffset.MaxValue)
            .Select(version => new EncyclopediaExport.PersonRelationVersionRow(
                version.ArchiveId, version.RelationId, version.SubjectPersonId, version.ObjectPersonId,
                version.Description, version.ValidFrom, version.ValidTo, version.RecordedAt, version.SupersededAt))
            .ToListAsync(cancellationToken) : null;

        var glossary = scope is DataScope.Glossary or DataScope.Entire;
        var terms = glossary ? await context.Terms.AsNoTracking()
            .Select(term => new EncyclopediaExport.IdentityRow(term.Id, term.CreatedAt, term.DeletedAt))
            .ToListAsync(cancellationToken) : null;
        var termVersions = glossary ? await context.TermVersions.AsNoTracking()
            .Where(version => !currentOnly || version.SupersededAt == DateTimeOffset.MaxValue)
            .Select(version => new EncyclopediaExport.TermVersionRow(version.ArchiveId, version.TermId,
                version.RecordedAt, version.SupersededAt, version.Name, version.Description,
                version.Category, version.Source))
            .ToListAsync(cancellationToken) : null;

        var termRelations = glossary ? await context.TermRelations.AsNoTracking()
            .Select(row => new EncyclopediaExport.IdentityRow(row.Id, row.CreatedAt, row.DeletedAt))
            .ToListAsync(cancellationToken) : null;
        var assertions = glossary ? await context.TermRelationVersions.AsNoTracking()
            .Where(row => !currentOnly || row.SupersededAt == DateTimeOffset.MaxValue)
            .Select(row => new EncyclopediaExport.TermRelationVersionRow(row.ArchiveId, row.RelationId,
                row.SubjectTermId, row.ObjectTermId, row.Description, row.RecordedAt, row.SupersededAt))
            .ToListAsync(cancellationToken) : null;

        var includePlaces = scope is DataScope.Places or DataScope.Entire;
        var places = includePlaces ? await context.Places.AsNoTracking()
            .Select(place => new EncyclopediaExport.IdentityRow(place.Id, place.CreatedAt, place.DeletedAt))
            .ToListAsync(cancellationToken) : null;
        var placeVersions = includePlaces ? await context.PlaceVersions.AsNoTracking()
            .Where(version => !currentOnly || version.SupersededAt == DateTimeOffset.MaxValue)
            .Select(version => new EncyclopediaExport.PlaceVersionRow(version.ArchiveId, version.PlaceId,
                version.RecordedAt, version.SupersededAt, version.Name, version.Latitude, version.Longitude))
            .ToListAsync(cancellationToken) : null;

        var includePhotos = scope is DataScope.Photos or DataScope.Entire;
        var photos = includePhotos ? await context.Photos.AsNoTracking()
            .Select(photo => new EncyclopediaExport.IdentityRow(photo.Id, photo.CreatedAt, photo.DeletedAt))
            .ToListAsync(cancellationToken) : null;
        var photoVersions = includePhotos ? await context.PhotoVersions.AsNoTracking()
            .Where(version => !currentOnly || version.SupersededAt == DateTimeOffset.MaxValue)
            .Select(version => new EncyclopediaExport.PhotoVersionRow
            {
                ArchiveId = version.ArchiveId,
                PhotoId = version.PhotoId,
                PhotoAssetId = version.PhotoAssetId,
                RecordedAt = version.RecordedAt,
                SupersededAt = version.SupersededAt,
                FilePath = version.FilePath,
                Title = version.Title,
                Description = version.Description,
                Category = version.Category,
                Source = version.Source,
                Photographer = version.Photographer,
                Copyright = version.Copyright,
                DateTaken = version.DateTaken,
                CaptureDate = EncyclopediaExport.CaptureDateRow.FromVersion(version),
                DateTakenEvidence = version.DateTakenEvidence,
                DesiredSubfolder = version.DesiredSubfolder,
                UtcOffset = version.UtcOffset,
                Latitude = version.Latitude,
                Longitude = version.Longitude,
                Altitude = version.Altitude,
                Width = version.Width,
                Height = version.Height,
                Orientation = version.Orientation,
                FileSize = version.FileSize,
                FileType = version.FileType,
                CameraMake = version.CameraMake,
                CameraModel = version.CameraModel,
                FileHash = version.FileHash
            }).ToListAsync(cancellationToken) : null;

        // Data checks inspect registration history only. Avoid loading raw source metadata for them.
        var includeAssets = includePhotos && !currentOnly;
        var assets = includeAssets ? await context.PhotoAssets.AsNoTracking().OrderBy(a => a.Id)
            .Select(a => new EncyclopediaExport.PhotoAssetRow(a.Id, a.CreatedAt, a.RelativePath, a.FileHash,
                a.FileSize, a.FileType, a.Width, a.Height, a.Orientation, a.CameraMake, a.CameraModel))
            .ToListAsync(cancellationToken) : null;
        var sources = includeAssets ? await context.PhotoImportSources.AsNoTracking().OrderBy(s => s.Id)
            .Select(s => new EncyclopediaExport.PhotoImportSourceRow(s.Id, s.PhotoAssetId, s.SourceId,
                s.OriginalFileName, s.OriginalRelativePath, s.ImportedAt, s.ExtractedMetadata))
            .ToListAsync(cancellationToken) : null;

        var repository = includeAssets ? await context.Set<PhotoRepositoryIdentity>().AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken) : null;
        var collections = includeAssets ? await context.Set<PhotoSourceCollection>().AsNoTracking()
            .OrderBy(row => row.Id).ToListAsync(cancellationToken) : null;
        var unnamed = sources?.Select(row => row.SourceId).Except(collections!.Select(row => row.Id)).Order().ToArray();
        var bulk = includeAssets ? await context.Set<PhotoBulkReceipt>().AsNoTracking()
            .OrderBy(row => row.OperationId).ToListAsync(cancellationToken) : null;
        var receipts = includeAssets ? await context.Set<PhotoRegistrationReceipt>().AsNoTracking()
            .OrderBy(row => row.OperationId).ToListAsync(cancellationToken) : null;

        await transaction.CommitAsync(cancellationToken);
        return new EncyclopediaExport(EncyclopediaExport.CurrentFormatVersion,
            people?.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToArray(),
            personVersions?.OrderBy(row => row.RecordedAt).ThenBy(row => row.ArchiveId).ToArray(),
            relations?.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToArray(),
            relationVersions?.OrderBy(row => row.RecordedAt).ThenBy(row => row.ArchiveId).ToArray(),
            scope.ToString(),
            terms?.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToArray(),
            termVersions?.OrderBy(row => row.RecordedAt).ThenBy(row => row.ArchiveId).ToArray(),
            places?.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToArray(),
            placeVersions?.OrderBy(row => row.RecordedAt).ThenBy(row => row.ArchiveId).ToArray(),
            termRelations?.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToArray(),
            assertions?.OrderBy(row => row.RecordedAt).ThenBy(row => row.ArchiveId).ToArray(),
            photos?.OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToArray(),
            photoVersions?.OrderBy(row => row.RecordedAt).ThenBy(row => row.ArchiveId).ToArray(), assets, sources,
            repository, collections, unnamed, receipts, bulk);
    }

    /// <inheritdoc />
    public async Task<PagedList<PersonDto>> GetAsOfPageAsync(DateOnly validOn, DateTimeOffset knownAt,
        int pageNumber, int pageSize, bool includeDead, CancellationToken cancellationToken,
        string? name = null, bool newestFirst = false, bool includeNickname = true)
    {
        var known = VersionsKnownAt(knownAt.ToUniversalTime());
        var lifespans = known.GroupBy(version => version.PersonId).Select(versions => new
        {
            PersonId = versions.Key,
            From = versions.Min(version => version.ValidFrom),
            To = versions.Max(version => version.ValidTo)
        });
        lifespans = lifespans.Where(window => window.From <= validOn);
        if (!includeDead)
        {
            lifespans = lifespans.Where(window => window.To == DateOnly.MaxValue || validOn < window.To);
        }

        var candidates = ProfileCandidates(known, validOn, includeDead);
        var selected = SelectOneVersionPerPerson(candidates, candidates);
        var matches = from window in lifespans
                      join identity in context.People.AsNoTracking() on window.PersonId equals identity.Id
                      join version in selected on window.PersonId equals version.PersonId into versions
                      from profile in versions.DefaultIfEmpty()
                      select new
                      {
                          window.PersonId,
                          identity.CreatedAt,
                          ArchiveId = (Guid?) profile.ArchiveId,
                          FullName = ((profile.FirstName ?? "") + " " + (profile.Surname ?? "")).Trim(),
                          profile.Nickname
                      };

        if (!string.IsNullOrWhiteSpace(name))
        {
            var search = name.Trim().ToLowerInvariant();
            matches = matches.Where(row => row.ArchiveId != null &&
                (row.FullName.ToLower().Contains(search) ||
                (includeNickname && (row.Nickname ?? "").ToLower().Contains(search))));
        }

        var count = await matches.CountAsync(cancellationToken);
        var offset = (pageNumber - 1L) * pageSize;
        if (offset >= count)
        {
            return new PagedList<PersonDto>([], count, pageNumber, pageSize);
        }

        var ordered = matches.OrderBy(row => row.ArchiveId == null)
            .ThenBy(row => row.FullName);
        if (newestFirst)
        {
            // SQLite stores UTC creation timestamps as sortable text.
            ordered = context.Database.IsSqlite()
                ? matches.OrderByDescending(row => row.CreatedAt.ToString())
                : matches.OrderByDescending(row => row.CreatedAt);
        }

        var page = await ordered.ThenBy(row => row.PersonId).Skip((int) offset).Take(pageSize)
            .ToListAsync(cancellationToken);
        var archiveIds = page.Select(row => row.ArchiveId).OfType<Guid>().ToArray();
        var profiles = await context.PersonVersions.AsNoTracking()
            .Where(version => archiveIds.Contains(version.ArchiveId))
            .Select(ToPerson)
            .ToDictionaryAsync(person => person.Id, cancellationToken);

        var rows = page.Select(row => profiles.GetValueOrDefault(row.PersonId) ??
            new PersonDto { Id = row.PersonId, CreatedAt = row.CreatedAt }).ToList();
        return new PagedList<PersonDto>(rows, count, pageNumber, pageSize);
    }

    /// <inheritdoc />
    public Task<PersonDto?> FindAsync(Guid id, CancellationToken cancellationToken,
        DateOnly? validOn = null, DateTimeOffset? knownAt = null)
    {
        var now = DateTimeOffset.UtcNow;
        var date = validOn ?? DateOnly.FromDateTime(now.UtcDateTime);
        return VersionsKnownAt((knownAt ?? now).ToUniversalTime())
            .Where(version => version.PersonId == id && version.ValidFrom <= date &&
                (version.ValidTo == DateOnly.MaxValue || date < version.ValidTo))
            .OrderByDescending(version => version.ValidFrom)
            .ThenByDescending(version => version.ArchiveId)
            .Select(ToPerson)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PersonDto>?> FindVersionsAsync(Guid id, CancellationToken cancellationToken,
        DateTimeOffset? knownAt = null)
    {
        var visible = knownAt is { } instant
            ? VersionsKnownAt(instant.ToUniversalTime())
            : context.PersonVersions.AsNoTracking().Where(version =>
                version.Person.DeletedAt == null && version.SupersededAt == DateTimeOffset.MaxValue);
        var versions = await visible.Where(version => version.PersonId == id)
            .OrderBy(version => version.ValidFrom)
            .ThenByDescending(version => version.ArchiveId)
            .Select(ToPerson)
            .ToListAsync(cancellationToken);

        if (versions.Count > 0)
        {
            return versions;
        }

        return knownAt is null &&
            await context.People.AnyAsync(person => person.Id == id && person.DeletedAt == null, cancellationToken)
            ? versions
            : null;
    }

    /// <inheritdoc />
    public async Task<PagedList<PersonRelationDto>?> FindRelationsAsync(
        Guid id, DateOnly validOn, DateTimeOffset knownAt, CancellationToken cancellationToken,
        int pageNumber = 1, int pageSize = 25)
    {
        knownAt = knownAt.ToUniversalTime();
        var known = VersionsKnownAt(knownAt);
        var knownPeople = known.Select(version => version.PersonId);
        if (!await knownPeople.ContainsAsync(id, cancellationToken))
        {
            return null;
        }

        var startedProfiles = known.Where(profile => profile.ValidFrom <= validOn);
        var startedPeople = startedProfiles.Select(profile => profile.PersonId);
        var profiles = ProfileCandidates(known, validOn, includeDead: true);
        var started = RelationVersionsKnownAt(knownAt)
            .Where(version => version.ValidFrom == null || version.ValidFrom <= validOn);

        // Choose the assertion before matching participants. Prefer an active interval if legacy assertions overlap.
        var matches = started.Where(version => version.ArchiveId == started
                .Where(candidate => candidate.RelationId == version.RelationId)
                .OrderByDescending(candidate => candidate.ValidTo == null ||
                    candidate.ValidTo == DateOnly.MaxValue || validOn < candidate.ValidTo)
                .ThenByDescending(candidate => candidate.ValidFrom ?? DateOnly.MinValue)
                .ThenByDescending(candidate => candidate.ArchiveId)
                .Select(candidate => candidate.ArchiveId)
                .FirstOrDefault())
            .Where(version => (version.SubjectPersonId == id || version.ObjectPersonId == id) &&
                startedPeople.Contains(version.SubjectPersonId == id ? version.ObjectPersonId : version.SubjectPersonId));
        var count = await matches.CountAsync(cancellationToken);
        var offset = (pageNumber - 1L) * pageSize;
        if (offset >= count)
        {
            return new PagedList<PersonRelationDto>([], count, pageNumber, pageSize);
        }

        var rows = await matches.OrderBy(version => version.RelationId).Skip((int) offset).Take(pageSize)
            .Select(version => new PersonRelationDto(version.RelationId, version.ArchiveId, version.SubjectPersonId,
                version.ObjectPersonId, version.Description, version.ValidFrom, version.ValidTo,
                profiles.Where(profile => profile.PersonId == version.SubjectPersonId)
                    .OrderByDescending(profile => profile.ValidFrom).ThenByDescending(profile => profile.ArchiveId)
                    .Select(profile => ((profile.FirstName ?? "") + " " + (profile.Surname ?? "")).Trim())
                    .FirstOrDefault(),
                profiles.Where(profile => profile.PersonId == version.ObjectPersonId)
                    .OrderByDescending(profile => profile.ValidFrom).ThenByDescending(profile => profile.ArchiveId)
                    .Select(profile => ((profile.FirstName ?? "") + " " + (profile.Surname ?? "")).Trim())
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);
        return new PagedList<PersonRelationDto>(rows, count, pageNumber, pageSize);
    }

    private static IQueryable<PersonVersion> ProfileCandidates(
        IQueryable<PersonVersion> known, DateOnly validOn, bool includeDead)
    {
        var applicable = known.Where(version => version.ValidFrom <= validOn &&
            (version.ValidTo == DateOnly.MaxValue || validOn < version.ValidTo));
        return includeDead
            ? known.Where(version => (version.ValidFrom <= validOn &&
                    (version.ValidTo == DateOnly.MaxValue || validOn < version.ValidTo)) ||
                (version.ValidFrom < version.ValidTo && !known.Any(other => other.PersonId == version.PersonId &&
                    (other.ValidTo == DateOnly.MaxValue || validOn < other.ValidTo))))
            : applicable;
    }

    private IQueryable<PersonVersion> VersionsKnownAt(DateTimeOffset knownAt)
    {
        var versions = context.PersonVersions.AsNoTracking();
        if (context.Database.IsSqlite())
        {
            // SQLite stores these UTC instants as sortable text and does not translate DateTimeOffset comparisons.
            var utc = FormatSqliteTimestamp(knownAt);
            return versions.Where(version =>
                version.RecordedAt.ToString().CompareTo(utc) <= 0 &&
                version.SupersededAt.ToString().CompareTo(utc) > 0 &&
                (version.Person.DeletedAt == null || version.Person.DeletedAt.Value.ToString().CompareTo(utc) > 0));
        }

        return versions.Where(version => version.RecordedAt <= knownAt &&
            version.SupersededAt > knownAt &&
            (version.Person.DeletedAt == null || version.Person.DeletedAt > knownAt));
    }

    private IQueryable<PersonRelationVersion> RelationVersionsKnownAt(DateTimeOffset knownAt)
    {
        var versions = context.PersonRelationVersions.AsNoTracking();
        if (context.Database.IsSqlite())
        {
            var utc = FormatSqliteTimestamp(knownAt);
            return versions.Where(version =>
                version.RecordedAt.ToString().CompareTo(utc) <= 0 &&
                version.SupersededAt.ToString().CompareTo(utc) > 0 &&
                (version.Relation.DeletedAt == null || version.Relation.DeletedAt.Value.ToString().CompareTo(utc) > 0));
        }

        return versions.Where(version => version.RecordedAt <= knownAt && version.SupersededAt > knownAt &&
            (version.Relation.DeletedAt == null || version.Relation.DeletedAt > knownAt));
    }

    private static string FormatSqliteTimestamp(DateTimeOffset knownAt) =>
        knownAt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture);

    private static IQueryable<PersonVersion> SelectOneVersionPerPerson(
        IQueryable<PersonVersion> versions, IQueryable<PersonVersion> candidates)
    {
        return versions.Where(version => version.ArchiveId == candidates
            .Where(candidate => candidate.PersonId == version.PersonId)
            .OrderByDescending(candidate => candidate.ValidFrom)
            .ThenByDescending(candidate => candidate.ArchiveId)
            .Select(candidate => candidate.ArchiveId)
            .FirstOrDefault());
    }

}
