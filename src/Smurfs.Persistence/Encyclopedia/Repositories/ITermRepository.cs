using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Manages Encyclopedia terms and their recorded versions.
/// </summary>
public interface ITermRepository
{
    /// <summary>
    /// Stages a new term and its initial version for the next unit of work commit.
    /// </summary>
    Task AddAsync(TermVersion initialVersion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the term exists and has not been deleted.
    /// </summary>
    Task<bool> IsActiveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the current version and its term, or null for a missing or deleted term.
    /// </summary>
    Task<TermVersion?> FindLatestVersionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically commits a successor if the term is active, the expected version is current
    /// and the new recording instant is later than the previous one.
    /// </summary>
    Task<bool> ReplaceVersionAsync(Guid expectedArchiveId, TermVersion replacement, CancellationToken cancellationToken);

    /// <summary>
    /// Commits a relationship and its first assertion if both participants are active.
    /// </summary>
    Task<bool> TryCreateRelationAsync(TermRelationVersion initialVersion, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the current assertion for an active relationship.
    /// </summary>
    Task<TermRelationVersion?> FindCurrentRelationAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Supersedes the expected assertion and commits the replacement in one transaction.
    /// </summary>
    Task<bool> ReplaceRelationAsync(Guid expectedArchiveId, TermRelationVersion replacement,
        CancellationToken cancellationToken);

    /// <summary>
    /// Atomically soft-deletes the term and its active current relations, and returns whether the term exists.
    /// </summary>
    /// <remarks>
    /// A repeated delete preserves the original timestamp. This operation does not commit staged changes.
    /// </remarks>
    Task<bool> SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Soft-deletes a relationship and preserves its recorded assertions.
    /// </summary>
    Task<bool> SoftDeleteRelationAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken);
}
