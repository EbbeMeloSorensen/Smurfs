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

    /// <summary>
    /// Gets or sets the date on which profiles must apply. Defaults to the current UTC date.
    /// </summary>
    public DateOnly? ValidOn { get; set; }

    /// <summary>
    /// Gets or sets the instant at which the profiles must have been recorded. Defaults to the current instant.
    /// </summary>
    public DateTimeOffset? KnownAt { get; set; }

    /// <summary>
    /// Gets or sets whether to include people whose lifespan ended by the valid date. Defaults to false.
    /// </summary>
    public bool IncludeDead { get; set; }
}
