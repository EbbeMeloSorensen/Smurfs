using System.Text.Json;
using Smurfs.UI.Console.API;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises the offline inventory against disposable local trees.
/// </summary>
public sealed class PhotoInventoryTests
{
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
                Assert.Equal(0, PhotoInventory.Run(root.FullName, output, error));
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
            Assert.Equal(0, PhotoInventory.Run(root.FullName, output, error));
            Assert.Equal(0, JsonSerializer.Deserialize<JsonElement>(output.ToString()).GetProperty("files").GetInt32());
            Assert.Empty(error.ToString());
            var missing = Path.Combine(root.FullName, "missing");
            Assert.Equal(1, PhotoInventory.Run(missing, output, error));
            Assert.NotEmpty(error.ToString());
            Assert.False(Directory.Exists(missing));
            Assert.Equal(2, PhotoInventory.Run(" ", output, error));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
