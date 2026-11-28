using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Persistence.EFCore.AppData.Encyclopedia.Repositories;

internal sealed class PersonRepository(DataContext context) : IPersonRepository
{
    public async Task AddAsync(PersonVersion initialVersion, CancellationToken cancellationToken = default)
    {
        await context.PersonVersions.AddAsync(initialVersion, cancellationToken);
    }
}
