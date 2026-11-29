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

    public async Task<IReadOnlyDictionary<Guid, string>> GetImportFingerprintsAsync(
        string source, IEnumerable<Guid> sourceIds, CancellationToken cancellationToken)
    {
        var fingerprints = new Dictionary<Guid, string>();
        foreach (var ids in sourceIds.Chunk(500))
        {
            var matches = await context.Set<PersonImportReference>().AsNoTracking()
                .Where(reference => reference.Source == source && ids.Contains(reference.SourceId))
                .Select(reference => new { reference.SourceId, reference.Fingerprint })
                .ToListAsync(cancellationToken);
            foreach (var match in matches)
            {
                fingerprints.Add(match.SourceId, match.Fingerprint);
            }
        }

        return fingerprints;
    }

    public async Task AddImportedAsync(string source, Guid sourceId, string fingerprint,
        PersonVersion initialVersion, CancellationToken cancellationToken)
    {
        await AddAsync(initialVersion, cancellationToken);
        context.Add(new PersonImportReference(source, sourceId, initialVersion.PersonId, fingerprint));
    }
}
