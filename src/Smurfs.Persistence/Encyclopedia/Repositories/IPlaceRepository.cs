using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Manages Encyclopedia places and their recorded versions.
/// </summary>
public interface IPlaceRepository
{
    /// <summary>
    /// Stages a new place and its initial version for the next unit of work commit.
    /// </summary>
    Task AddAsync(PlaceVersion initialVersion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the place exists and has not been deleted.
    /// </summary>
    Task<bool> IsActiveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the current version and its place, or null for a missing or deleted place.
    /// </summary>
    Task<PlaceVersion?> FindLatestVersionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically commits a successor if the place is active, the expected version is current
    /// and the new recording instant is later than the previous one.
    /// </summary>
    Task<bool> ReplaceVersionAsync(Guid expectedArchiveId, PlaceVersion replacement, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the place deleted without committing staged changes. Returns false for an unknown place.
    /// Repeated deletion preserves the first deletion timestamp.
    /// </summary>
    Task<bool> SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken);
}
