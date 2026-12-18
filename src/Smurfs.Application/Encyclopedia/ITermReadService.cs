using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Reads glossary terms independently of write sessions.
/// </summary>
public interface ITermReadService
{
    /// <summary>
    /// Returns one page of terms visible at the knowledge instant, filtered by name and
    /// ordered by name or by descending creation time, with term ID as the tie-breaker.
    /// </summary>
    Task<PagedList<TermDto>> GetAsOfPageAsync(DateTimeOffset knownAt, int pageNumber, int pageSize,
        CancellationToken cancellationToken, string? name = null, bool newestFirst = false);

    /// <summary>
    /// Finds the version visible at the supplied instant, defaulting to now, or null if unavailable.
    /// </summary>
    Task<TermDto?> FindAsync(Guid id, CancellationToken cancellationToken, DateTimeOffset? knownAt = null);
}
