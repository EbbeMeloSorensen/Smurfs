using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Restricts photo versions by recorded date category and inclusive camera-local calendar bounds.
/// </summary>
public sealed record PhotoCaptureFilter(string Kind, DateOnly? From, DateOnly? To, bool Definite);

/// <summary>
/// Reads photos independently of write sessions.
/// </summary>
public interface IPhotoReadService
{
    /// <summary>
    /// Returns one page of photos visible at the knowledge instant, filtered by file path, title and local capture dates and
    /// ordered by file path or by descending creation time, with photo ID as the tie-breaker.
    /// </summary>
    Task<PagedList<PhotoDto>> GetAsOfPageAsync(DateTimeOffset knownAt, int pageNumber, int pageSize,
        CancellationToken cancellationToken, string? filePath = null, string? title = null, bool newestFirst = false,
        PhotoCaptureFilter? capture = null, bool pendingRelocation = false);

    /// <summary>
    /// Finds the version visible at the supplied instant, defaulting to now, or null if unavailable.
    /// </summary>
    Task<PhotoDto?> FindAsync(Guid id, CancellationToken cancellationToken, DateTimeOffset? knownAt = null);
}
