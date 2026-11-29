using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Reads Encyclopedia profiles independently of write sessions.
/// </summary>
public interface IPersonReadService
{
    /// <summary>
    /// Reads a filtered and ordered page of people with their selected versions.
    /// </summary>
    Task<PagedList<PersonDto>> GetPageAsync(
        int pageNumber, int pageSize, CancellationToken cancellationToken,
        string? name = null, bool newestFirst = false, bool includeNickname = true);

    /// <summary>
    /// Finds the selected profile for a person, or returns null if it is unavailable.
    /// </summary>
    Task<PersonDto?> FindAsync(Guid id, CancellationToken cancellationToken);
}
