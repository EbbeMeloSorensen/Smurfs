using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Supplies paging, metadata and capture date filtering, and ordering for a photo query.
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
    /// Gets or sets the inclusive lower local capture day.
    /// </summary>
    public DateOnly? CaptureFrom { get; set; }

    /// <summary>
    /// Gets or sets the inclusive upper local capture day.
    /// </summary>
    public DateOnly? CaptureTo { get; set; }

    /// <summary>
    /// Gets or sets whether overlap (possible) or containment (definite) is required.
    /// </summary>
    public string CaptureMatch { get; set; } = "possible";

    /// <summary>
    /// Gets or sets the capture category, defaulting to all photos.
    /// </summary>
    public string CaptureKind { get; set; } = "any";

    /// <summary>
    /// Limits current results to managed photos outside the accepted folder.
    /// </summary>
    public bool PendingRelocation { get; set; }

    /// <summary>
    /// Gets or sets the order, either filePath or created.
    /// </summary>
    public string Sorting { get; set; } = "filePath";

    /// <summary>
    /// Gets or sets the instant at which the photo versions must have been recorded. Defaults to the current instant.
    /// </summary>
    public DateTimeOffset? KnownAt { get; set; }
}
