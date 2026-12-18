using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Supplies paging, name filtering, and ordering for a place query.
/// </summary>
public sealed class PlacesParams : PagingParams
{
    /// <summary>
    /// Gets or sets the case-insensitive place name substring.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the order, either name or created.
    /// </summary>
    public string Sorting { get; set; } = "name";

    /// <summary>
    /// Gets or sets the instant at which the place versions must have been recorded. Defaults to the current instant.
    /// </summary>
    public DateTimeOffset? KnownAt { get; set; }
}
