using Smurfs.Domain.Encyclopedia;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Checks asset and source occurrence identities independently of persistence.
/// </summary>
public sealed class PhotoAssetTests
{
    /// <summary>
    /// Existing registrations and restored versions can still use a file path alone.
    /// </summary>
    [Fact]
    public void PhotoVersionsAllowUnmanagedFiles()
    {
        var start = DateTimeOffset.UtcNow;
        var photo = new Photo { CreatedAt = start.AddDays(-1) };
        var current = new PhotoVersion(photo) { RecordedAt = start, FilePath = "Current.jpg" };
        var restored = new PhotoVersion(photo, Guid.NewGuid(), start)
        {
            RecordedAt = start.AddDays(-1),
            FilePath = "Original.jpg"
        };

        Assert.Null(current.PhotoAsset);
        Assert.Null(current.PhotoAssetId);
        Assert.Null(restored.PhotoAsset);
        Assert.Null(restored.PhotoAssetId);
    }

    /// <summary>
    /// A historical version and a new version can reference one asset across a change of recorded path.
    /// </summary>
    [Fact]
    public void PhotoVersionsShareAnOptionalAsset()
    {
        var start = DateTimeOffset.UtcNow;
        var changed = start.AddDays(1);
        var photo = new Photo { CreatedAt = start };
        var asset = new PhotoAsset
        {
            CreatedAt = start,
            RelativePath = "Originals/1973/Family.jpg",
            FileHash = new string('c', 64),
            FileSize = 4096,
            FileType = "JPEG"
        };
        var archiveId = Guid.NewGuid();
        var historical = new PhotoVersion(photo, archiveId, changed, asset)
        {
            RecordedAt = start,
            FilePath = "Originals/1975/Family.jpg"
        };
        var current = new PhotoVersion(photo, asset) { RecordedAt = changed, FilePath = asset.RelativePath };

        Assert.Equal(archiveId, historical.ArchiveId);
        Assert.Equal(changed, historical.SupersededAt);
        Assert.NotEqual(archiveId, current.ArchiveId);
        Assert.Equal(DateTimeOffset.MaxValue, current.SupersededAt);
        Assert.NotEqual(historical.FilePath, current.FilePath);
        foreach (var version in new[] { historical, current })
        {
            Assert.Same(photo, version.Photo);
            Assert.Equal(photo.Id, version.PhotoId);
            Assert.Same(asset, version.PhotoAsset);
            Assert.Equal(asset.Id, version.PhotoAssetId);
        }
    }

    /// <summary>
    /// Distinct original paths can refer to the same managed bytes without losing either filename.
    /// </summary>
    [Fact]
    public void SourceOccurrencesShareOneAsset()
    {
        var asset = new PhotoAsset
        {
            CreatedAt = DateTimeOffset.UtcNow,
            RelativePath = "Originals/2024/Beach.jpg",
            FileHash = new string('a', 64),
            FileSize = 4096,
            FileType = "JPEG"
        };
        var collection = Guid.NewGuid();
        var first = new PhotoImportSource(asset)
        {
            SourceId = collection,
            OriginalFileName = "Beach.jpg",
            OriginalRelativePath = "Holiday/Beach.jpg",
            ImportedAt = asset.CreatedAt
        };
        var second = new PhotoImportSource(asset)
        {
            SourceId = collection,
            OriginalFileName = "IMG_1234.jpg",
            OriginalRelativePath = "Camera/IMG_1234.jpg",
            ImportedAt = asset.CreatedAt.AddDays(1)
        };

        Assert.NotEqual(Guid.Empty, asset.Id);
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Same(asset, first.PhotoAsset);
        Assert.Same(asset, second.PhotoAsset);
        Assert.Equal(asset.Id, first.PhotoAssetId);
        Assert.Equal(asset.Id, second.PhotoAssetId);
        Assert.NotEqual(first.OriginalRelativePath, second.OriginalRelativePath);
        Assert.Null(first.ExtractedMetadata);
    }

    /// <summary>
    /// Restoring both records preserves their identifiers, association and original evidence.
    /// </summary>
    [Fact]
    public void RestoredOccurrenceRetainsAssetIdentity()
    {
        var assetId = Guid.NewGuid();
        var occurrenceId = Guid.NewGuid();
        var asset = new PhotoAsset(assetId)
        {
            CreatedAt = DateTimeOffset.UtcNow,
            RelativePath = "Originals/UnknownYear/Scan_bbbbbbbb.tif",
            FileHash = new string('b', 64),
            FileSize = 5_000_000_000,
            FileType = "TIFF"
        };
        const string metadata = """{"format":"TIFF","captureYear":null}""";
        var occurrence = new PhotoImportSource(asset, occurrenceId)
        {
            SourceId = Guid.NewGuid(),
            OriginalFileName = "Scan.tif",
            OriginalRelativePath = "Album/Scan.tif",
            ImportedAt = asset.CreatedAt,
            ExtractedMetadata = metadata
        };

        Assert.Equal(assetId, asset.Id);
        Assert.Equal(occurrenceId, occurrence.Id);
        Assert.Equal(assetId, occurrence.PhotoAssetId);
        Assert.Same(asset, occurrence.PhotoAsset);
        Assert.Equal(metadata, occurrence.ExtractedMetadata);
        Assert.Equal("Scan.tif", occurrence.OriginalFileName);
    }
}
