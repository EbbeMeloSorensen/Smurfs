using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Supplies paging, name filtering, and ordering for a people query.
/// </summary>
public sealed class PeopleParams : PagingParams
{
    /// <summary>
    /// Gets or sets the case-insensitive name or nickname substring.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets a substring of the first name followed by the surname. Takes precedence over Name.
    /// </summary>
    public string? FullName { get; set; }

    /// <summary>
    /// Gets or sets the order, either name or created.
    /// </summary>
    public string Sorting { get; set; } = "name";
}
