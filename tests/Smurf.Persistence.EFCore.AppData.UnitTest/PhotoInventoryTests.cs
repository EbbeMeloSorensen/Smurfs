using System.Text.Json;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises the offline inventory against disposable local trees.
/// </summary>
public sealed class PhotoInventoryTests
{
    // Synthetic little-endian TIFF with an IFD0, EXIF capture and digitization tags and GPS IFD.
    internal const string CameraFixture =
        "SUkqAAgAAAAHAAABBAABAAAAgAIAAAEBBAABAAAA4AEAAA8BAgAHAAAAYgAAABABAgALAAAAagAAABIBAwABAAAABgAA" +
        "AGmHBAABAAAAdgAAACWIBAABAAAA0AAAAAAAAABTYW1wbGUAAFRlc3RDYW1lcmEAAAMAA5ACABQAAACgAAAABJACABQA" +
        "AAC0AAAAEZACAAcAAADIAAAAAAAAADIwMjA6MTI6MzEgMjM6NTk6NTgAMjAyNDowMjowMSAxMTowMDowMAAtMDM6MDAA" +
        "AAYAAQACAAIAAABOAAAAAgAFAAMAAAAeAQAAAwACAAIAAABXAAAABAAFAAMAAAA2AQAABQABAAEAAAABAAAABgAFAAEA" +
        "AABOAQAAAAAAADcAAAABAAAAHgAAAAEAAAAAAAAAAQAAAAwAAAABAAAADwAAAAEAAAAAAAAAAQAAAAcAAAABAAAA";

    /// <summary>
    /// Checks failure accounting, continuation and stream ownership independently of disk and image formats.
    /// </summary>
    [Fact]
    public void Inventory_UsesInjectedSourceAndReader()
    {
        var source = new TestSource();
        var inventory = new PhotoInventory(source, new TestReader(), new TestChecksum());
        var entries = new List<InventoryEntry>();
        var failures = new List<string>();
        var summary = inventory.Run("fixture", entries.Add, (path, _) => failures.Add(path));
        Assert.Equal(new InventorySummary(2, 7, 2, 1, 0, 0, 0), summary);
        Assert.Equal(["link", "locked"], failures);
        Assert.Equal("readError", entries[0].Metadata.Status);
        Assert.Null(entries[0].Sha256);
        Assert.Null(entries[0].SuggestedDestination);
        Assert.Equal("fixture-format", entries[1].Metadata.Format);
        Assert.False(source.Content.CanRead);
    }

    private sealed class TestChecksum : IPhotoChecksumCalculator
    {
        public string ComputeSha256(Stream stream) => new string('a', 64);
    }

    private sealed class TestReader : IPhotoMetadataReader
    {
        public PhotoMetadata Read(Stream stream) => new("read", "fixture-format");
    }

    private sealed class TestSource : IPhotoInventorySource
    {
        public MemoryStream Content { get; } = new([1, 2, 3]);

        public void Visit(string source, Action<InventoryFile> visit, Action<string, string> report)
        {
            report("link", "Skipped link.");
            visit(new("locked", "locked", 4, () => throw new UnauthorizedAccessException()));
            visit(new("available", "available", 3, () => Content));
        }
    }

    /// <summary>
    /// Checks the entire stream even after the metadata reader moved its position.
    /// </summary>
    [Fact]
    public void Inventory_HashesAllBytes()
    {
        using var stream = new MemoryStream("abc"u8.ToArray());
        stream.Position = 2;
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            new Sha256PhotoChecksumCalculator().ComputeSha256(stream));
        Assert.True(stream.CanRead);
    }

    /// <summary>
    /// Shares a single destination across renamed duplicates and extends a colliding checksum suffix.
    /// </summary>
    [Fact]
    public void Inventory_PreviewsDuplicatesAndNameCollisions()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var original = Convert.FromBase64String(CameraFixture);
            var different = original.ToArray();
            different[98] = (byte) 'X';
            var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(different));
            var later = root.CreateSubdirectory("B");
            var earlier = root.CreateSubdirectory("A");
            File.WriteAllBytes(Path.Combine(later.FullName, "photo.TIF"), different);
            File.WriteAllBytes(Path.Combine(earlier.FullName, "Photo.tif"), original);
            File.WriteAllBytes(Path.Combine(later.FullName, "renamed.tif"), original);
            File.WriteAllBytes(Path.Combine(later.FullName, "copy.tif"), original);
            var reserved = original.ToArray();
            reserved[98] = (byte) 'Y';
            File.WriteAllBytes(Path.Combine(earlier.FullName, $"photo_{hash[..8]}.TIF"), reserved);

            var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(new PhotoSourceSelection(recursive: true)), new PhotoMetadataReader(),
                new Sha256PhotoChecksumCalculator());
            for (var pass = 0; pass < 2; pass++)
            {
                var entries = new List<InventoryEntry>();
                var summary = inventory.Run(root.FullName, entries.Add, (_, message) => Assert.Fail(message));
                Assert.Equal(new InventorySummary(5, 5L * original.Length, 0, 3, 1, 2, 2L * original.Length), summary);
                var first = entries.Single(row => row.FileName == "Photo.tif");
                Assert.Null(first.DuplicateOf);
                Assert.Equal("Originals/2020/Photo.tif", first.SuggestedDestination);
                foreach (var name in new[] { "copy.tif", "renamed.tif" })
                {
                    var duplicate = entries.Single(row => row.FileName == name);
                    Assert.Equal(first.Path, duplicate.DuplicateOf);
                    Assert.Equal(first.Sha256, duplicate.Sha256);
                    Assert.Equal(first.SuggestedDestination, duplicate.SuggestedDestination);
                }

                var collision = entries.Single(row => row.FileName == "photo.TIF");
                Assert.Equal(hash, collision.Sha256);
                Assert.Null(collision.DuplicateOf);
                Assert.Equal($"Originals/2020/photo_{hash[..12]}.TIF", collision.SuggestedDestination);
            }

            Assert.False(Directory.Exists(Path.Combine(root.FullName, "Originals")));
            Assert.Equal(original, File.ReadAllBytes(Path.Combine(earlier.FullName, "Photo.tif")));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Reads the original camera clock without converting it or substituting a digitization date.
    /// </summary>
    [Fact]
    public void Inventory_ExtractsCameraMetadataAndCoordinates()
    {
        using var stream = new MemoryStream(Convert.FromBase64String(CameraFixture));
        var metadata = new PhotoMetadataReader().Read(stream);
        Assert.Equal("read", metadata.Status);
        Assert.Equal("TIFF", metadata.Format);
        Assert.Equal(640, metadata.Width);
        Assert.Equal(480, metadata.Height);
        Assert.Equal("Sample", metadata.CameraMake);
        Assert.Equal("TestCamera", metadata.CameraModel);
        Assert.Equal(6, metadata.Orientation);
        Assert.Equal(new DateTime(2020, 12, 31, 23, 59, 58), metadata.DateTaken);
        Assert.Equal(2020, metadata.CaptureYear);
        Assert.Equal("-03:00", metadata.UtcOffset);
        Assert.Equal(new DateTime(2024, 2, 1, 11, 0, 0), metadata.DateDigitized);
        Assert.Equal(55.5, metadata.Latitude);
        Assert.Equal(-12.25, metadata.Longitude);
        Assert.Equal(-7d, metadata.Altitude);
    }

    /// <summary>
    /// Keeps incomplete capture evidence without manufacturing a timestamp.
    /// </summary>
    [Fact]
    public void Inventory_PreservesPartialDate()
    {
        var bytes = Convert.FromBase64String(CameraFixture);
        "1975:  :     :  :  "u8.CopyTo(bytes.AsSpan(160, 19));
        using var stream = new MemoryStream(bytes);
        var metadata = new PhotoMetadataReader().Read(stream);
        Assert.Equal("partial", metadata.Status);
        Assert.Equal(1975, metadata.CaptureYear);
        Assert.Null(metadata.DateTaken);
        Assert.StartsWith("1975:", metadata.OriginalDateText);
    }

    /// <summary>
    /// Reports truncated and unsupported inputs separately and still inventories an undated PNG.
    /// </summary>
    [Fact]
    public void Inventory_KeepsFilesWhenMetadataIsUnavailable()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            var scan = Path.Combine(root.FullName, "scan.dat");
            File.WriteAllBytes(scan, png);
            File.WriteAllBytes(Path.Combine(root.FullName, "broken.jpg"), [0xff, 0xd8, 0xff, 0xe1, 0, 64]);
            File.WriteAllText(Path.Combine(root.FullName, "notes.txt"), "Sidecar");
            using var output = new StringWriter();
            using var error = new StringWriter();
            Assert.Equal(1, PhotoInventoryCommand.Run(root.FullName, output, error));
            Assert.Contains("broken.jpg", error.ToString());
            var rows = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
            var preview = rows[..^1].ToDictionary(row => row.GetProperty("fileName").GetString()!);
            Assert.Equal("Originals/UnknownYear/scan.dat", preview["scan.dat"].GetProperty("suggestedDestination").GetString());
            Assert.Null(preview["notes.txt"].GetProperty("suggestedDestination").GetString());
            Assert.Null(preview["broken.jpg"].GetProperty("suggestedDestination").GetString());
            Assert.All(preview.Values, row => Assert.Equal(64, row.GetProperty("sha256").GetString()!.Length));
            var files = rows[..^1].ToDictionary(row => row.GetProperty("fileName").GetString()!,
                row => row.GetProperty("metadata"));
            Assert.Equal("unreadable", files["broken.jpg"].GetProperty("status").GetString());
            Assert.Equal("unsupported", files["notes.txt"].GetProperty("status").GetString());
            Assert.Equal("PNG", files["scan.dat"].GetProperty("format").GetString());
            Assert.Equal(1, files["scan.dat"].GetProperty("width").GetInt32());
            Assert.Equal(JsonValueKind.Null, files["scan.dat"].GetProperty("dateTaken").ValueKind);
            Assert.Equal(JsonValueKind.Null, files["scan.dat"].GetProperty("captureYear").ValueKind);
            Assert.Equal(3, rows[^1].GetProperty("files").GetInt32());
            Assert.Equal(1, rows[^1].GetProperty("failures").GetInt32());
            Assert.Equal(png, File.ReadAllBytes(scan));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Checks relative names, byte counts and repeatability without changing the source.
    /// </summary>
    [Fact]
    public void Inventory_ListsNestedFilesWithoutChangingSources()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var nested = root.CreateSubdirectory(Path.Combine("2024", "Family trip"));
            var original = Path.Combine(root.FullName, "photo.jpg");
            var copy = Path.Combine(nested.FullName, "photo.jpg");
            var sidecar = Path.Combine(nested.FullName, "notes.xmp");
            File.WriteAllBytes(original, [1, 2, 3]);
            File.Copy(original, copy);
            File.WriteAllBytes(sidecar, []);
            var before = File.GetLastWriteTimeUtc(original);

            for (var pass = 0; pass < 2; pass++)
            {
                using var output = new StringWriter();
                using var error = new StringWriter();
                Assert.Equal(0, PhotoInventoryCommand.Run(root.FullName, output, error, selection: new PhotoSourceSelection(recursive: true)));
                Assert.Empty(error.ToString());
                var rows = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
                var sizes = rows[..^1].ToDictionary(row => row.GetProperty("path").GetString()!,
                    row => row.GetProperty("sizeBytes").GetInt64());
                Assert.Equal(3, sizes.Count);
                Assert.Equal(3, sizes["photo.jpg"]);
                Assert.Equal(3, sizes[Path.Combine("2024", "Family trip", "photo.jpg")]);
                Assert.Equal(0, sizes[Path.Combine("2024", "Family trip", "notes.xmp")]);
                Assert.Equal(3, rows[^1].GetProperty("files").GetInt32());
                Assert.Equal(6, rows[^1].GetProperty("totalBytes").GetInt64());
                var duplicate = rows[..^1].Single(row => row.GetProperty("duplicateOf").ValueKind == JsonValueKind.String);
                Assert.Equal("photo.jpg", duplicate.GetProperty("duplicateOf").GetString());
                Assert.Equal(1, rows[^1].GetProperty("duplicateGroups").GetInt32());
                Assert.Equal(1, rows[^1].GetProperty("duplicateFiles").GetInt32());
                Assert.Equal(3, rows[^1].GetProperty("duplicateBytes").GetInt64());
                Assert.Equal(2, rows[^1].GetProperty("uniqueFiles").GetInt32());
                Assert.Equal(0, rows[^1].GetProperty("failures").GetInt32());
            }

            Assert.Equal(before, File.GetLastWriteTimeUtc(original));
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(original));
            Assert.Equal(File.ReadAllBytes(original), File.ReadAllBytes(copy));
            Assert.Empty(File.ReadAllBytes(sidecar));
            Assert.Equal(3, root.GetFiles("*", SearchOption.AllDirectories).Length);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Distinguishes an empty folder from an unavailable root and an invalid argument.
    /// </summary>
    [Fact]
    public void Inventory_ReportsMissingSourcesWithoutCreatingThem()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            Assert.Equal(0, PhotoInventoryCommand.Run(root.FullName, output, error));
            Assert.Equal(0, JsonSerializer.Deserialize<JsonElement>(output.ToString()).GetProperty("files").GetInt32());
            Assert.Empty(error.ToString());
            var missing = Path.Combine(root.FullName, "missing");
            Assert.Equal(1, PhotoInventoryCommand.Run(missing, output, error));
            Assert.NotEmpty(error.ToString());
            Assert.False(Directory.Exists(missing));
            Assert.Equal(2, PhotoInventoryCommand.Run(" ", output, error));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
