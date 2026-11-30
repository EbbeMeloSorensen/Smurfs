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

    public async Task<bool> AreActiveAsync(Guid subjectPersonId, Guid objectPersonId, CancellationToken cancellationToken)
    {
        return await context.People.CountAsync(person => person.DeletedAt == null &&
            (person.Id == subjectPersonId || person.Id == objectPersonId), cancellationToken) == 2;
    }

    public async Task AddRelationAsync(PersonRelationVersion initialVersion, CancellationToken cancellationToken)
    {
        await context.PersonRelationVersions.AddAsync(initialVersion, cancellationToken);
    }

    public async Task<bool> SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken)
    {
        var people = context.People.Where(person => person.Id == id);
        var updated = await people.Where(person => person.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeletedAt, deletedAt), cancellationToken);
        return updated > 0 || await people.AnyAsync(cancellationToken);
    }

    public async Task<EncyclopediaClearResult> ClearAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var relationVersions = await context.PersonRelationVersions.ExecuteDeleteAsync(cancellationToken);
        var relations = await context.PersonRelations.ExecuteDeleteAsync(cancellationToken);
        var importReferences = await context.Set<PersonImportReference>().ExecuteDeleteAsync(cancellationToken);
        var versions = await context.PersonVersions.ExecuteDeleteAsync(cancellationToken);
        var people = await context.People.ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new EncyclopediaClearResult(people, versions, importReferences, relations, relationVersions);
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
                    (reference, person) => new { reference.SourceId, reference.Fingerprint, IsDeleted = person.DeletedAt != null })
                .ToListAsync(cancellationToken);
            foreach (var match in matches)
            {
                statuses.Add(match.SourceId, new PersonImportStatus(match.Fingerprint, match.IsDeleted));
            }
        }

        return statuses;
    }

    public async Task AddImportedAsync(string source, Guid sourceId, string fingerprint,
        PersonVersion initialVersion, CancellationToken cancellationToken)
    {
        await AddAsync(initialVersion, cancellationToken);
        context.Add(new PersonImportReference(source, sourceId, initialVersion.PersonId, fingerprint));
    }
}
