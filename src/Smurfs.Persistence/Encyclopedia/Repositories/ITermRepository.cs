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
    /// Marks the term deleted without committing staged changes. Returns false for an unknown term.
    /// Repeated deletion preserves the first deletion timestamp.
    /// </summary>
    Task<bool> SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken);
}
