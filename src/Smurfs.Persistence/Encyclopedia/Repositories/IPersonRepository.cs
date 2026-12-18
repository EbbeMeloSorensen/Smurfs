using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Manages Encyclopedia people and their import identities.
/// </summary>
public interface IPersonRepository
{
    /// <summary>
    /// Stages the initial version and its new person in the current session.
    /// </summary>
    Task AddAsync(PersonVersion initialVersion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the person identity exists and is active.
    /// </summary>
    Task<bool> IsActiveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the non-superseded profile with the latest validity start for an active person.
    /// </summary>
    Task<PersonVersion?> FindLatestVersionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically supersedes the expected assertion and commits its replacement and preserved prefix.
    /// </summary>
    Task<bool> ReplaceVersionAsync(Guid expectedArchiveId, PersonVersion replacement, PersonVersion prefix,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lists the non-superseded profiles for an active person.
    /// </summary>
    Task<IReadOnlyList<PersonVersion>> ListCurrentVersionsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Commits a correction only if the active timeline still matches the expected archive IDs.
    /// </summary>
    Task<bool> CorrectTimelineAsync(Guid id, IReadOnlyCollection<Guid> expectedArchiveIds,
        IReadOnlyCollection<Guid> supersededArchiveIds, IReadOnlyCollection<PersonVersion> additions,
        DateTimeOffset recordedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Checks whether the two participant identities both exist and are active.
    /// </summary>
    Task<bool> AreActiveAsync(Guid subjectPersonId, Guid objectPersonId, CancellationToken cancellationToken);

    /// <summary>
    /// Commits a relationship and its first assertion if both participants are active.
    /// </summary>
    Task<bool> TryCreateRelationAsync(PersonRelationVersion initialVersion, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the current assertion for an active relationship.
    /// </summary>
    Task<PersonRelationVersion?> FindCurrentRelationAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Supersedes the expected assertion and commits the replacement in one transaction.
    /// </summary>
    Task<bool> ReplaceRelationAsync(Guid expectedArchiveId, PersonRelationVersion replacement,
        CancellationToken cancellationToken);

    /// <summary>
    /// Atomically soft-deletes the person and their active current relations, and returns whether the person exists.
    /// </summary>
    /// <remarks>
    /// A repeated delete preserves the original timestamp. This operation does not commit staged changes.
    /// </remarks>
    Task<bool> SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Soft-deletes a relationship and preserves its recorded assertions.
    /// </summary>
    Task<bool> SoftDeleteRelationAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Permanently clears the selected identities, versions and associated import references in one transaction.
    /// </summary>
    /// <remarks>
    /// Commits only the bulk deletes. Staged changes are outside this operation.
    /// </remarks>
    Task<EncyclopediaClearResult> ClearAsync(CancellationToken cancellationToken, DataScope scope = DataScope.People);

    /// <summary>
    /// Reads import status for the supplied records from one source.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PersonImportStatus>> GetImportStatusesAsync(
        string source, IEnumerable<Guid> sourceIds, CancellationToken cancellationToken);

    /// <summary>
    /// Stages the person, initial version, and source identity for the same commit.
    /// </summary>
    Task AddImportedAsync(string source, Guid sourceId, string fingerprint,
        PersonVersion initialVersion, CancellationToken cancellationToken);

    /// <summary>
    /// Finds previously imported relation identities, including soft-deleted relations.
    /// </summary>
    Task<IReadOnlySet<Guid>> GetImportedRelationIdsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Stages an initial relation version for the shared import commit.
    /// </summary>
    void AddImportedRelation(PersonRelationVersion initialVersion);

    /// <summary>
    /// Checks that the selected scope is empty and, unless previewing, restores all rows in one transaction.
    /// </summary>
    Task<bool> TryRestoreAsync(EncyclopediaRestore rows, bool dryRun, CancellationToken cancellationToken);
}
