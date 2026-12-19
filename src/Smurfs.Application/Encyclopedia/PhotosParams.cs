using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Supplies paging, file path and title filtering, and ordering for a photo query.
/// </summary>
public sealed class PhotosParams : PagingParams
{
    /// <summary>
    /// Gets or sets the case-insensitive file path substring.
    /// </summary>
    public string? FilePath { get; set; }

    /// <summary>
    /// Gets or sets the case-insensitive title substring.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the order, either filePath or created.
    /// </summary>
    public string Sorting { get; set; } = "filePath";

    /// <summary>
    /// Gets or sets the instant at which the photo versions must have been recorded. Defaults to the current instant.
    /// </summary>
    public DateTimeOffset? KnownAt { get; set; }
}
