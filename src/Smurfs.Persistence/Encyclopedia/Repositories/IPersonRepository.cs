using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Stages new Encyclopedia people with their initial versions.
/// </summary>
public interface IPersonRepository
{
    /// <summary>
    /// Stages the initial version and its new person in the current session.
    /// </summary>
    Task AddAsync(PersonVersion initialVersion, CancellationToken cancellationToken = default);
}
