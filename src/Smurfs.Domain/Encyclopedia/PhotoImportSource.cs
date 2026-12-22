namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Records one occurrence of an image asset in a source collection at import time.
/// </summary>
public class PhotoImportSource
{
    private PhotoImportSource()
    {
    }

    /// <summary>
    /// Creates an occurrence with a generated identity for the supplied asset.
    /// </summary>
    public PhotoImportSource(PhotoAsset photoAsset)
    {
        ArgumentNullException.ThrowIfNull(photoAsset);

        PhotoAsset = photoAsset;
        PhotoAssetId = photoAsset.Id;
    }

    /// <summary>
    /// Restores an occurrence with its original identity and associated asset.
    /// </summary>
    public PhotoImportSource(PhotoAsset photoAsset, Guid id) : this(photoAsset)
    {
        Id = id;
    }

    /// <summary>
    /// Gets the stable identifier of this source occurrence.
    /// </summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the identifier of the managed asset shared by identical source files.
    /// </summary>
    public Guid PhotoAssetId { get; private set; }

    /// <summary>
    /// Gets the asset associated with this occurrence.
    /// </summary>
    public PhotoAsset PhotoAsset { get; private set; } = null!;

    /// <summary>
    /// Gets the stable identifier of the source collection, independent of its root directory.
    /// </summary>
    public required Guid SourceId { get; init; }

    /// <summary>
    /// Gets the original filename and extension before any destination collision was resolved.
    /// </summary>
    public required string OriginalFileName { get; init; }

    /// <summary>
    /// Gets the original source-relative path including the filename.
    /// </summary>
    public required string OriginalRelativePath { get; init; }

    /// <summary>
    /// Gets the UTC instant when this occurrence was first registered.
    /// </summary>
    public required DateTimeOffset ImportedAt { get; init; }

    /// <summary>
    /// Gets the optional JSON snapshot of metadata extracted at import, before descriptive corrections.
    /// </summary>
    public string? ExtractedMetadata { get; init; }
}
