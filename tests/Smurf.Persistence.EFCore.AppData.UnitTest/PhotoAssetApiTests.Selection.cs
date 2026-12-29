using System.Text.Json;
using Smurfs.Infrastructure.Photos;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Checks the same source-relative occurrence through a selected child and a recursive parent.
    /// </summary>
    [Fact]
    public async Task SelectPhotoSourceDirectory()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var child = Path.Combine("1973", "Holiday in Italy");
            var directory = Directory.CreateDirectory(Path.Combine(options.Source, child));
            var deeper = directory.CreateSubdirectory("Day two");
            var file = Path.Combine(options.Source, "Scan.tif");
            File.Copy(file, Path.Combine(directory.FullName, "Child.tif"));
            File.Copy(file, Path.Combine(deeper.FullName, "Nested.tif"));
            Assert.Equal(0, (await RunConfiguredAsync(lab, "configure-repository", "--root", options.RepositoryRoot!)).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "add-source", "--name", "Family", "--folder", options.Source)).Exit);

            async Task<JsonElement[]> Rows(params string[] args)
            {
                var result = await RunConfiguredAsync(lab, args);
                Assert.True(result.Exit == 0, result.Error + result.Output);
                return result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
            }

            var direct = await Rows("inventory-photos", "--format", "json");
            Assert.Equal(1, direct[^1].GetProperty("files").GetInt32());
            Assert.Equal("Scan.tif", direct[0].GetProperty("path").GetString());
            var offline = await Rows("inventory-photos", "--format", "json", "--source", options.Source, "--recursive");
            Assert.Equal(3, offline[^1].GetProperty("files").GetInt32());
            var selected = await Rows("inventory-photos", "--format", "json", "--source", "Family", "--directory", "1973/Holiday in Italy");
            Assert.Equal(1, selected[^1].GetProperty("files").GetInt32());
            var expected = Path.Combine(child, "Child.tif");
            Assert.Equal(expected, selected[0].GetProperty("path").GetString());
            var explicitScan = await Rows("inventory-photos", "--format", "json", "--source", options.Source, "--directory", child, "--recursive");
            Assert.Equal(2, explicitScan[^1].GetProperty("files").GetInt32());
            Assert.Equal(expected, explicitScan[0].GetProperty("path").GetString());
            var imported = await Rows("import-photos", "--format", "json", "--directory", child);
            Assert.Equal(1, imported[^1].GetProperty("registered").GetInt32());
            var collection = Assert.Single(await _client.ListPhotoSourcesAsync());
            var manifest = Assert.Single(await _client.GetCleanupManifestAsync(collection.Id));
            Assert.Equal("1973/Holiday in Italy/Child.tif", manifest.Path);
            var parent = await Rows("inventory-photos", "--format", "json", "--recursive");
            Assert.Equal(3, parent[^1].GetProperty("files").GetInt32());
            var recorded = parent[..^1].Single(row => row.GetProperty("repository").GetProperty("sourceRecorded").GetBoolean());
            Assert.Equal(expected, recorded.GetProperty("path").GetString());
            var rootCheck = await Rows("list-removable-photos", "--format", "json");
            Assert.Equal(0, rootCheck[^1].GetProperty("eligible").GetInt32());
            var childCheck = await Rows("list-removable-photos", "--format", "json", "--directory", child);
            Assert.Equal(3, childCheck.Length);
            Assert.Equal(1, childCheck[^1].GetProperty("eligible").GetInt32());
            var recursive = await Rows("import-photos", "--format", "json", "--directory", "1973", "--recursive");
            Assert.Equal(1, recursive[^1].GetProperty("alreadyRecorded").GetInt32());
            Assert.Equal(1, recursive[^1].GetProperty("registered").GetInt32());
            var full = await Rows("list-removable-photos", "--format", "json", "--recursive");
            Assert.Equal(2, full[^1].GetProperty("eligible").GetInt32());
            foreach (var verb in new[] { "inventory-photos", "import-photos", "list-removable-photos" })
            {
                Assert.Equal(2, (await RunConfiguredAsync(lab, verb, "--directory", "1973/../1973")).Exit);
                Assert.Equal(2, (await RunConfiguredAsync(lab, verb, "--directory", lab.FullName)).Exit);
            }

            Assert.Equal(2, (await _client.GetCleanupManifestAsync(collection.Id)).Count);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Rejects rooted, ambiguous and escaping child paths on every platform.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("../outside")]
    [InlineData(@"inside\..\outside")]
    [InlineData("/outside")]
    [InlineData(@"C:\outside")]
    [InlineData(@"\\server\share")]
    [InlineData("C:outside")]
    [InlineData("one//two")]
    public void RejectUnsafePhotoSelection(string directory) =>
        Assert.Throws<ArgumentException>(() => new PhotoSourceSelection(directory));
}
