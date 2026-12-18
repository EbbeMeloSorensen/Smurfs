using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Reads places independently of write sessions.
/// </summary>
public interface IPlaceReadService
{
    /// <summary>
    /// Returns one page of places visible at the knowledge instant, filtered by name and
    /// ordered by name or by descending creation time, with place ID as the tie-breaker.
    /// </summary>
    Task<PagedList<PlaceDto>> GetAsOfPageAsync(DateTimeOffset knownAt, int pageNumber, int pageSize,
        CancellationToken cancellationToken, string? name = null, bool newestFirst = false);

    /// <summary>
    /// Finds the version visible at the supplied instant, defaulting to now, or null if unavailable.
    /// </summary>
    Task<PlaceDto?> FindAsync(Guid id, CancellationToken cancellationToken, DateTimeOffset? knownAt = null);
}
