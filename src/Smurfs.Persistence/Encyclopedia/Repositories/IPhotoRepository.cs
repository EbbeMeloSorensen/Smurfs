using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Manages Encyclopedia photos and their recorded versions.
/// </summary>
public interface IPhotoRepository
{
    /// <summary>
    /// Stages a new photo and its initial version for the next unit of work commit.
    /// </summary>
    Task AddAsync(PhotoVersion initialVersion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether the photo exists and has not been deleted.
    /// </summary>
    Task<bool> IsActiveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the current version and its photo, or null for a missing or deleted photo.
    /// </summary>
    Task<PhotoVersion?> FindLatestVersionAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically commits a successor if the photo is active, the expected version is current
    /// and the new recording instant is later than the previous one.
    /// </summary>
    Task<bool> ReplaceVersionAsync(Guid expectedArchiveId, PhotoVersion replacement, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the photo deleted without committing staged changes. Returns false for an unknown photo.
    /// Repeated deletion preserves the first deletion timestamp.
    /// </summary>
    Task<bool> SoftDeleteAsync(Guid id, DateTimeOffset deletedAt, CancellationToken cancellationToken);
}
