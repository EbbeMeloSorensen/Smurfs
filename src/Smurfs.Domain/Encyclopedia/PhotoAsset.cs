namespace Smurfs.Domain.Encyclopedia;

/// <summary>
/// Identifies one immutable image file independently of its location and source occurrences.
/// </summary>
public class PhotoAsset
{
    /// <summary>
    /// Creates an asset with a generated identity.
    /// </summary>
    public PhotoAsset()
    {
    }

    /// <summary>
    /// Restores an asset with its original identity.
    /// </summary>
    public PhotoAsset(Guid id)
    {
        Id = id;
    }

    /// <summary>
    /// Gets the stable identifier of the image asset.
    /// </summary>
    public Guid Id { get; private set; } = Guid.NewGuid();

    /// <summary>
    /// Gets the UTC instant when the asset was registered.
    /// </summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Gets the current path relative to the managed repository root, including the filename.
    /// </summary>
    public required string RelativePath { get; init; }

    /// <summary>
    /// Gets the full SHA-256 digest of the original bytes as lowercase hexadecimal text.
    /// </summary>
    public required string FileHash { get; init; }

    /// <summary>
    /// Gets the original file length in bytes.
    /// </summary>
    public required long FileSize { get; init; }

    /// <summary>
    /// Gets the detected image format, such as JPEG or PNG.
    /// </summary>
    public required string FileType { get; init; }

    /// <summary>
    /// Gets the stored width in pixels before applying orientation.
    /// </summary>
    public int? Width { get; init; }

    /// <summary>
    /// Gets the stored height in pixels before applying orientation.
    /// </summary>
    public int? Height { get; init; }

    /// <summary>
    /// Gets the original EXIF orientation code.
    /// </summary>
    public int? Orientation { get; init; }

    /// <summary>
    /// Gets the camera manufacturer recorded in the image.
    /// </summary>
    public string? CameraMake { get; init; }

    /// <summary>
    /// Gets the camera model recorded in the image.
    /// </summary>
    public string? CameraModel { get; init; }
}
