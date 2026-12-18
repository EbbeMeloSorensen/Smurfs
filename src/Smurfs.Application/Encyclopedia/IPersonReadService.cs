using Smurfs.Application.Core;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Reads Encyclopedia profiles and relationships independently of write sessions.
/// </summary>
public interface IPersonReadService
{
    /// <summary>
    /// Reads selected Encyclopedia domain rows from one consistent snapshot.
    /// </summary>
    Task<EncyclopediaExport> ExportAsync(CancellationToken cancellationToken, DataScope scope = DataScope.People);

    /// <summary>
    /// Reads identities and non-superseded versions from one consistent snapshot for data checks.
    /// </summary>
    Task<EncyclopediaExport> ReadCurrentSnapshotAsync(CancellationToken cancellationToken, DataScope scope = DataScope.People);

    /// <summary>
    /// Reads people at the supplied date and instant, with profile fields where a profile applies.
    /// </summary>
    Task<PagedList<PersonDto>> GetAsOfPageAsync(DateOnly validOn, DateTimeOffset knownAt,
        int pageNumber, int pageSize, bool includeDead, CancellationToken cancellationToken,
        string? name = null, bool newestFirst = false, bool includeNickname = true);

    /// <summary>
    /// Finds the selected profile for a person, or returns null if it is unavailable.
    /// </summary>
    Task<PersonDto?> FindAsync(Guid id, CancellationToken cancellationToken,
        DateOnly? validOn = null, DateTimeOffset? knownAt = null);

    /// <summary>
    /// Reads the current timeline or the versions visible at a supplied knowledge instant.
    /// </summary>
    Task<IReadOnlyList<PersonDto>?> FindVersionsAsync(Guid id, CancellationToken cancellationToken, DateTimeOffset? knownAt = null);

    /// <summary>
    /// Reads relations for either participant, or returns null if the person is absent at the knowledge instant.
    /// </summary>
    Task<PagedList<PersonRelationDto>?> FindRelationsAsync(
        Guid id, DateOnly validOn, DateTimeOffset knownAt, CancellationToken cancellationToken,
        int pageNumber = 1, int pageSize = 25);
}
