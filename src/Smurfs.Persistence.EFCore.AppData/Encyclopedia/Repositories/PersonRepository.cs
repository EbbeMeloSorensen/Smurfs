using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData.Encyclopedia.EntityConfigurations;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.Repositories;

internal sealed class PersonRepository(DataContext context) : IPersonRepository
{
    public async Task AddAsync(PersonVersion initialVersion, CancellationToken cancellationToken = default)
    {
        await context.PersonVersions.AddAsync(initialVersion, cancellationToken);
    }

    public Task<bool> IsActiveAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.People.AnyAsync(person => person.Id == id && person.DeletedAt == null, cancellationToken);
    }

    public Task<PersonVersion?> FindLatestVersionAsync(Guid id, CancellationToken cancellationToken)
    {
        return LatestFirst(id).Include(version => version.Person)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> ReplaceVersionAsync(Guid expectedArchiveId, PersonVersion replacement, PersonVersion prefix,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (!await LockActivePersonAsync(replacement.PersonId, cancellationToken))
        {
            return false;
        }

        var latestArchiveId = await LatestFirst(replacement.PersonId).Select(version => version.ArchiveId)
            .FirstOrDefaultAsync(cancellationToken);
        if (latestArchiveId != expectedArchiveId)
        {
            return false;
        }

        var changed = await CurrentVersions(replacement.PersonId).Where(version => version.ArchiveId == expectedArchiveId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(version => version.SupersededAt, replacement.RecordedAt),
                cancellationToken);
        if (changed == 0)
        {
            return false;
        }

        context.PersonVersions.AddRange(prefix, replacement);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<PersonVersion>> ListCurrentVersionsAsync(Guid id,
        CancellationToken cancellationToken)
    {
        return await CurrentVersions(id).Include(version => version.Person).ToListAsync(cancellationToken);
    }

    public async Task<bool> CorrectTimelineAsync(Guid id, IReadOnlyCollection<Guid> expectedArchiveIds,
        IReadOnlyCollection<Guid> supersededArchiveIds, IReadOnlyCollection<PersonVersion> additions,
        DateTimeOffset recordedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (!await LockActivePersonAsync(id, cancellationToken))
        {
            return false;
        }

        var current = CurrentVersions(id);
        var actualArchiveIds = await current.Select(version => version.ArchiveId).ToListAsync(cancellationToken);
        if (!expectedArchiveIds.ToHashSet().SetEquals(actualArchiveIds))
        {
            return false;
        }

        if (supersededArchiveIds.Count > 0)
        {
            await current.Where(version => supersededArchiveIds.Contains(version.ArchiveId))
                .ExecuteUpdateAsync(setters => setters.SetProperty(version => version.SupersededAt, recordedAt),
                    cancellationToken);
        }

        context.PersonVersions.AddRange(additions);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> AreActiveAsync(Guid subjectPersonId, Guid objectPersonId, CancellationToken cancellationToken)
    {
        return await context.People.CountAsync(person => person.DeletedAt == null &&
            (person.Id == subjectPersonId || person.Id == objectPersonId), cancellationToken) == 2;
    }

    public async Task<bool> TryCreateRelationAsync(PersonRelationVersion initialVersion, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (!await LockRelationParticipantsAsync(initialVersion, cancellationToken))
        {
            return false;
        }

        context.PersonRelationVersions.Add(initialVersion);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<PersonRelationVersion?> FindCurrentRelationAsync(Guid id, CancellationToken cancellationToken)
    {
        return context.PersonRelationVersions.Include(version => version.Relation)
            .SingleOrDefaultAsync(version => version.RelationId == id && version.Relation.DeletedAt == null &&
                version.SupersededAt == DateTimeOffset.MaxValue, cancellationToken);
    }

    public async Task<bool> ReplaceRelationAsync(Guid expectedArchiveId, PersonRelationVersion replacement,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (!await LockRelationParticipantsAsync(replacement, cancellationToken))
        {
            return false;
        }

        var activeRelation = await context.PersonRelations
            .Where(relation => relation.Id == replacement.RelationId && relation.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(relation => relation.DeletedAt, relation => relation.DeletedAt),
                cancellationToken);
        if (activeRelation == 0)
        {
            return false;
        }

        var changed = await context.PersonRelationVersions.Where(version => version.ArchiveId == expectedArchiveId &&
                version.RelationId == replacement.RelationId && version.SupersededAt == DateTimeOffset.MaxValue &&
                context.PersonRelations.Any(relation => relation.Id == replacement.RelationId && relation.DeletedAt == null))
            .ExecuteUpdateAsync(setters => setters.SetProperty(version => version.SupersededAt, replacement.RecordedAt),
                cancellationToken);
        if (changed != 1)
        {
            return false;
        }

        context.PersonRelationVersions.Add(replacement);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var people = context.People.Where(person => person.Id == id);
        var updated = await people.Where(person => person.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeletedAt, deletedAt), cancellationToken);
        if (updated == 0)
        {
            return await people.AnyAsync(cancellationToken);
        }

        var relationIds = context.PersonRelationVersions
            .Where(version => version.SupersededAt == DateTimeOffset.MaxValue &&
                (version.SubjectPersonId == id || version.ObjectPersonId == id))
            .Select(version => version.RelationId);
        await context.PersonRelations.Where(relation => relation.DeletedAt == null && relationIds.Contains(relation.Id))
            .ExecuteUpdateAsync(setters => setters.SetProperty(relation => relation.DeletedAt, deletedAt), cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SoftDeleteRelationAsync(Guid id, DateTimeOffset deletedAt,
        CancellationToken cancellationToken)
    {
        var relations = context.PersonRelations.Where(relation => relation.Id == id);
        var updated = await relations.Where(relation => relation.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(relation => relation.DeletedAt, deletedAt), cancellationToken);
        return updated > 0 || await relations.AnyAsync(cancellationToken);
    }

    public async Task<EncyclopediaClearResult> ClearAsync(CancellationToken cancellationToken,
        DataScope scope = DataScope.People)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var result = new EncyclopediaClearResult(0, 0, 0, 0, 0);
        if (scope is DataScope.People or DataScope.Entire)
        {
            var relationVersions = await context.PersonRelationVersions.ExecuteDeleteAsync(cancellationToken);
            var relations = await context.PersonRelations.ExecuteDeleteAsync(cancellationToken);
            var references = await context.Set<PersonImportReference>().ExecuteDeleteAsync(cancellationToken);
            var versions = await context.PersonVersions.ExecuteDeleteAsync(cancellationToken);
            var people = await context.People.ExecuteDeleteAsync(cancellationToken);
            result = new EncyclopediaClearResult(people, versions, references, relations, relationVersions);
        }

        if (scope is DataScope.Glossary or DataScope.Entire)
        {
            var relationVersions = await context.TermRelationVersions.ExecuteDeleteAsync(cancellationToken);
            var relations = await context.TermRelations.ExecuteDeleteAsync(cancellationToken);
            var versions = await context.TermVersions.ExecuteDeleteAsync(cancellationToken);
            var terms = await context.Terms.ExecuteDeleteAsync(cancellationToken);
            result = result with
            {
                Terms = terms,
                TermVersions = versions,
                TermRelations = relations,
                TermRelationVersions = relationVersions
            };
        }

        if (scope is DataScope.Places or DataScope.Entire)
        {
            var versions = await context.PlaceVersions.ExecuteDeleteAsync(cancellationToken);
            var places = await context.Places.ExecuteDeleteAsync(cancellationToken);
            result = result with { Places = places, PlaceVersions = versions };
        }

        if (scope is DataScope.Photos or DataScope.Entire)
        {
            if (!context.Database.IsSqlite())
            {
                await LockPhotoCatalogAsync(cancellationToken);
            }

            var bulkReceipts = await context.Set<PhotoBulkReceipt>().ExecuteDeleteAsync(cancellationToken);
            var receipts = await context.Set<PhotoRegistrationReceipt>().ExecuteDeleteAsync(cancellationToken);
            var versions = await context.PhotoVersions.ExecuteDeleteAsync(cancellationToken);
            var photos = await context.Photos.ExecuteDeleteAsync(cancellationToken);
            var sources = await context.PhotoImportSources.ExecuteDeleteAsync(cancellationToken);
            var assets = await context.PhotoAssets.ExecuteDeleteAsync(cancellationToken);
            var collections = await context.Set<PhotoSourceCollection>().ExecuteDeleteAsync(cancellationToken);
            var repositories = await context.Set<PhotoRepositoryIdentity>().ExecuteDeleteAsync(cancellationToken);
            result = result with
            {
                Photos = photos,
                PhotoVersions = versions,
                PhotoAssets = assets,
                PhotoImportSources = sources,
                PhotoRepositories = repositories,
                PhotoSourceCollections = collections,
                PhotoRegistrationReceipts = receipts,
                PhotoBulkReceipts = bulkReceipts
            };
        }

        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, PersonImportStatus>> GetImportStatusesAsync(
        string source, IEnumerable<Guid> sourceIds, CancellationToken cancellationToken)
    {
        var statuses = new Dictionary<Guid, PersonImportStatus>();
        foreach (var ids in sourceIds.Chunk(500))
        {
            var matches = await context.Set<PersonImportReference>().AsNoTracking()
                .Where(reference => reference.Source == source && ids.Contains(reference.SourceId))
                .Join(context.People, reference => reference.PersonId, person => person.Id,
                    (reference, person) => new { reference.SourceId, reference.Fingerprint, reference.PersonId, IsDeleted = person.DeletedAt != null })
                .ToListAsync(cancellationToken);
            foreach (var match in matches)
            {
                statuses.Add(match.SourceId, new PersonImportStatus(match.Fingerprint, match.IsDeleted, match.PersonId));
            }
        }

        return statuses;
    }

    public async Task<IReadOnlySet<Guid>> GetImportedRelationIdsAsync(
        IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var existing = new HashSet<Guid>();
        foreach (var batch in ids.Chunk(500))
        {
            existing.UnionWith(await context.PersonRelations.Where(relation => batch.Contains(relation.Id))
                .Select(relation => relation.Id).ToListAsync(cancellationToken));
        }

        return existing;
    }

    public void AddImportedRelation(PersonRelationVersion initialVersion)
    {
        context.PersonRelationVersions.Add(initialVersion);
    }

    public async Task AddImportedAsync(string source, Guid sourceId, string fingerprint,
        PersonVersion initialVersion, CancellationToken cancellationToken)
    {
        await AddAsync(initialVersion, cancellationToken);
        context.Add(new PersonImportReference(source, sourceId, initialVersion.PersonId, fingerprint));
    }

    public async Task<bool> TryRestoreAsync(EncyclopediaRestore rows, bool dryRun, CancellationToken cancellationToken)
    {
        var sqlite = context.Database.IsSqlite();
        var isolation = sqlite ? System.Data.IsolationLevel.Serializable :
            dryRun ? System.Data.IsolationLevel.RepeatableRead : System.Data.IsolationLevel.ReadCommitted;
        await using var transaction = await context.Database.BeginTransactionAsync(isolation, cancellationToken);
        var people = rows.Scope is DataScope.People or DataScope.Entire;
        var includePlaces = rows.Scope is DataScope.Places or DataScope.Entire;
        var includePhotos = rows.Scope is DataScope.Photos or DataScope.Entire;
        var glossary = rows.Scope is DataScope.Glossary or DataScope.Entire;
        if (!sqlite && !dryRun)
        {
            // Lock all selected tables before checking emptiness or inserting any collection.
            if (people)
            {
                await context.Database.ExecuteSqlRawAsync(
                    """
                    LOCK TABLE "People", "PersonVersions", "PersonRelations", "PersonRelationVersions", "PersonImportReferences"
                    IN SHARE ROW EXCLUSIVE MODE
                    """, cancellationToken);
            }

            if (glossary)
            {
                await context.Database.ExecuteSqlRawAsync(
                    """LOCK TABLE "Terms", "TermVersions", "TermRelations", "TermRelationVersions" IN SHARE ROW EXCLUSIVE MODE""", cancellationToken);
            }

            if (includePlaces)
            {
                await context.Database.ExecuteSqlRawAsync(
                    """LOCK TABLE "Places", "PlaceVersions" IN SHARE ROW EXCLUSIVE MODE""", cancellationToken);
            }

            if (includePhotos)
            {
                await LockPhotoCatalogAsync(cancellationToken);
            }
        }

        if (people && (await context.People.AnyAsync(cancellationToken) ||
            await context.PersonVersions.AnyAsync(cancellationToken) ||
            await context.PersonRelations.AnyAsync(cancellationToken) ||
            await context.PersonRelationVersions.AnyAsync(cancellationToken) ||
            await context.Set<PersonImportReference>().AnyAsync(cancellationToken)))
        {
            return false;
        }

        if (glossary && (await context.Terms.AnyAsync(cancellationToken) ||
            await context.TermVersions.AnyAsync(cancellationToken) || await context.TermRelations.AnyAsync(cancellationToken) ||
            await context.TermRelationVersions.AnyAsync(cancellationToken)))
        {
            return false;
        }

        if (includePlaces && (await context.Places.AnyAsync(cancellationToken) ||
            await context.PlaceVersions.AnyAsync(cancellationToken)))
        {
            return false;
        }

        if (includePhotos && (await context.Photos.AnyAsync(cancellationToken) ||
            await context.PhotoVersions.AnyAsync(cancellationToken) ||
            await context.PhotoAssets.AnyAsync(cancellationToken) ||
            await context.PhotoImportSources.AnyAsync(cancellationToken) ||
            await context.Set<PhotoRepositoryIdentity>().AnyAsync(cancellationToken) ||
            await context.Set<PhotoSourceCollection>().AnyAsync(cancellationToken) ||
            await context.Set<PhotoBulkReceipt>().AnyAsync(cancellationToken) ||
            await context.Set<PhotoRegistrationReceipt>().AnyAsync(cancellationToken)))
        {
            return false;
        }

        if (!dryRun)
        {
            if (people)
            {
                context.People.AddRange(rows.People);
                context.PersonRelations.AddRange(rows.PersonRelations);
                context.PersonVersions.AddRange(rows.PersonVersions);
                context.PersonRelationVersions.AddRange(rows.PersonRelationVersions);
            }

            if (glossary)
            {
                context.Terms.AddRange(rows.Terms);
                context.TermVersions.AddRange(rows.TermVersions);
                context.TermRelations.AddRange(rows.TermRelations);
                context.TermRelationVersions.AddRange(rows.TermRelationVersions);
            }

            if (includePlaces)
            {
                context.Places.AddRange(rows.Places);
                context.PlaceVersions.AddRange(rows.PlaceVersions);
            }

            if (includePhotos)
            {
                context.Photos.AddRange(rows.Photos);
                context.PhotoAssets.AddRange(rows.PhotoAssets);
                context.PhotoImportSources.AddRange(rows.PhotoImportSources);
                context.PhotoVersions.AddRange(rows.PhotoVersions);
                context.AddRange(rows.PhotoSourceCollections);
                context.AddRange(rows.PhotoRegistrationReceipts);
                context.AddRange(rows.PhotoBulkReceipts);
                if (rows.PhotoRepository != null)
                {
                    context.Add(rows.PhotoRepository);
                }
            }

            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private Task LockPhotoCatalogAsync(CancellationToken token) =>
        context.Database.ExecuteSqlRawAsync(
            """
            LOCK TABLE "Photos", "PhotoVersions", "PhotoAssets", "PhotoImportSources",
                "PhotoRepositories", "PhotoSourceCollections", "PhotoRegistrationReceipts", "PhotoBulkReceipts" IN SHARE ROW EXCLUSIVE MODE
            """, token);

    private IQueryable<PersonVersion> CurrentVersions(Guid id)
    {
        return context.PersonVersions.Where(version => version.PersonId == id && version.Person.DeletedAt == null &&
            version.SupersededAt == DateTimeOffset.MaxValue);
    }

    private IOrderedQueryable<PersonVersion> LatestFirst(Guid id)
    {
        return CurrentVersions(id).OrderByDescending(version => version.ValidFrom)
            .ThenByDescending(version => version.ArchiveId);
    }

    private async Task<bool> LockRelationParticipantsAsync(PersonRelationVersion version, CancellationToken cancellationToken)
    {
        foreach (var participant in new[] { version.SubjectPersonId, version.ObjectPersonId }.Order())
        {
            if (!await LockActivePersonAsync(participant, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<bool> LockActivePersonAsync(Guid id, CancellationToken cancellationToken)
    {
        // Acquire the identity's write lock before checking or changing its timeline.
        return await context.People.Where(person => person.Id == id && person.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeletedAt, person => person.DeletedAt),
                cancellationToken) == 1;
    }
}
