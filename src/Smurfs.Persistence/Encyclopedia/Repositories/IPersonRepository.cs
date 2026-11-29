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

    /// <summary>
    /// Reads fingerprints for the supplied records from one import source.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> GetImportFingerprintsAsync(
        string source, IEnumerable<Guid> sourceIds, CancellationToken cancellationToken);

    /// <summary>
    /// Stages the person, initial version, and source identity for the same commit.
    /// </summary>
    Task AddImportedAsync(string source, Guid sourceId, string fingerprint,
        PersonVersion initialVersion, CancellationToken cancellationToken);
}
