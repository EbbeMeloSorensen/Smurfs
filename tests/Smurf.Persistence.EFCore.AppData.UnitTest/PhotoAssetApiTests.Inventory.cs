using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.UI.Console.API;
using Smurfs.UI.Console.API.Authentication;
using Smurfs.UI.Console.API.Verbs;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Compares actual TIFFs with the authenticated catalog and checks that no files or registrations change.
    /// </summary>
    [Fact]
    public async Task PreviewsRegisteredOriginalsAndDestinationCollisions()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            var incoming = bytes.ToArray();
            incoming[98] = (byte) 'X';
            var hash = Convert.ToHexStringLower(SHA256.HashData(incoming));
            var original = await _client.RegisterPhotoAsync(new RegisterPhoto.Command
            {
                OperationId = Guid.NewGuid(),
                SourceId = _sourceId,
                OriginalRelativePath = "A/Photo.tif",
                FilePath = "Originals/1973/Existing.tif",
                DateTaken = new DateTime(1973, 5, 1),
                DateTakenEvidence = "Diary",
                FileHash = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                FileType = "TIFF",
                FileSize = bytes.Length
            });
            await _client.RegisterPhotoAsync(Registration(Guid.NewGuid(), path: "Originals/2020/PHOTO.tif", hash: 'c'));
            await _client.RegisterPhotoAsync(Registration(Guid.NewGuid(), path: $"Originals/2020/Photo_{hash[..8]}.tif", hash: 'd'));
            var a = root.CreateSubdirectory("A");
            var b = root.CreateSubdirectory("B");
            var files = new Dictionary<string, byte[]>
            {
                [Path.Combine(a.FullName, "Photo.tif")] = bytes,
                [Path.Combine(a.FullName, "Renamed.tif")] = bytes,
                [Path.Combine(b.FullName, "Photo.tif")] = incoming,
                [Path.Combine(b.FullName, "Second.tif")] = incoming
            };
            foreach (var file in files)
            {
                File.WriteAllBytes(file.Key, file.Value);
            }

            var output = new StringWriter();
            var error = new StringWriter();
            var console = new ApiConsole(_client, _http.BaseAddress!, new PlatformTokenStore(), TextReader.Null,
                output, error, () => throw new InvalidOperationException(), true, _client.GetAccessToken());
            var options = new InventoryPhotos { Format = "json", Recursive = true, Source = root.FullName, Repository = true, SourceId = _sourceId };
            Assert.Equal(0, await console.InventoryAsync(options));
            Assert.Equal("", error.ToString());
            var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(5, lines.Length);
            var rows = lines.Take(4).Select(line => JsonSerializer.Deserialize<InventoryEntry>(line, JsonSerializerOptions.Web)!).ToArray();
            Assert.Equal(original.PhotoAssetId, rows[0].Repository?.PhotoAssetId);
            Assert.True(rows[0].Repository?.SourceRecorded);
            Assert.False(rows[1].Repository?.SourceRecorded);
            Assert.Equal(rows[0].Path, rows[1].DuplicateOf);
            Assert.Equal("Originals/1973/Existing.tif", rows[1].SuggestedDestination);
            Assert.Equal("new", rows[2].Repository?.Status);
            Assert.True(rows[2].Repository?.DestinationCollision);
            Assert.Equal($"Originals/2020/Photo_{hash[..12]}.tif", rows[2].SuggestedDestination);
            Assert.Equal(rows[2].SuggestedDestination, rows[3].SuggestedDestination);
            Assert.Equal(rows[2].Path, rows[3].DuplicateOf);
            var summary = JsonSerializer.Deserialize<InventorySummary>(lines[^1], JsonSerializerOptions.Web)!;
            Assert.Equal(2, summary.DuplicateGroups);
            Assert.Equal(new RepositoryTotals(_sourceId, 1, 2, 1, 1, 1, 1, 0), summary.Repository);

            output.GetStringBuilder().Clear();
            options.SourceId = null;
            Assert.Equal(0, await console.InventoryAsync(options));
            Assert.DoesNotContain(_sourceId.ToString(), output.ToString());
            Assert.Contains("\"sourceRecorded\":null", output.ToString());

            output.GetStringBuilder().Clear();
            options.Year = "1980";
            options.Subfolder = "Holiday";
            options.DateEvidence = "Album";
            Assert.Equal(0, await console.InventoryAsync(options));
            var comparison = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
            Assert.True(comparison[0].GetProperty("embeddedYearConflict").GetBoolean());
            Assert.True(comparison[0].GetProperty("catalogYearConflict").GetBoolean());
            Assert.True(comparison[0].GetProperty("catalogFolderConflict").GetBoolean());
            Assert.Equal("Diary", comparison[0].GetProperty("accepted").GetProperty("evidence").GetString());
            Assert.Equal("Originals/1973/Existing.tif", comparison[0].GetProperty("registeredPath").GetString());
            Assert.Equal("Originals/1980/Holiday/Photo.tif", comparison[2].GetProperty("suggestedDestination").GetString());
            Assert.Equal(2, comparison[^1].GetProperty("catalogConflicts").GetInt32());
            Assert.Equal(4, root.GetFiles("*", SearchOption.AllDirectories).Length);
            foreach (var file in files)
            {
                Assert.Equal(file.Value, File.ReadAllBytes(file.Key));
            }

            await using var scope = _host.Services.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            Assert.Equal(4, await context.PhotoAssets.CountAsync());
            Assert.Equal(4, await context.PhotoImportSources.CountAsync());
            Assert.Equal(3, await context.PhotoVersions.CountAsync());
            Assert.Equal(3, await context.Set<PhotoRegistrationReceipt>().CountAsync());
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Verifies actual bytes for a catalog match and withholds suggestions on missing or damaged originals.
    /// </summary>
    [Fact]
    public async Task InventoryChecksPhysicalOriginals()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var source = lab.CreateSubdirectory("Inbox");
            var root = lab.CreateSubdirectory("Repository");
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            File.WriteAllBytes(Path.Combine(source.FullName, "copy.tif"), bytes);
            var registered = await _client.RegisterPhotoAsync(new RegisterPhoto.Command
            {
                OperationId = Guid.NewGuid(),
                SourceId = _sourceId,
                OriginalRelativePath = "copy.tif",
                FilePath = "Originals/2020/Scan.tif",
                FileHash = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                FileType = "TIFF",
                FileSize = bytes.Length
            });

            async Task CheckAsync(string status, int exit)
            {
                var output = new StringWriter();
                var error = new StringWriter();
                var result = await PhotoInventoryCommand.RunRepositoryAsync(source.FullName, _sourceId, _client,
                    output, error, root.FullName);
                Assert.Equal(exit, result);
                var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
                var row = JsonSerializer.Deserialize<InventoryEntry>(lines[0], JsonSerializerOptions.Web)!;
                Assert.Equal(status, row.LocalStatus);
                Assert.Equal(registered.PhotoAssetId, row.Repository?.PhotoAssetId);
                Assert.Equal(exit == 0 ? "Originals/2020/Scan.tif" : null, row.SuggestedDestination);
                Assert.Equal(exit, JsonSerializer.Deserialize<InventorySummary>(lines[1], JsonSerializerOptions.Web)!.Failures);
                Assert.Equal(exit == 0, error.ToString().Length == 0);
            }

            await CheckAsync("missing", 1);
            Assert.Empty(root.GetFileSystemInfos());
            var file = Path.Combine(root.CreateSubdirectory("Originals/2020").FullName, "Scan.tif");
            File.WriteAllBytes(file, bytes);
            await CheckAsync("verified", 0);
            bytes[98] ^= 1;
            File.WriteAllBytes(file, bytes);
            await CheckAsync("mismatch", 1);
            Assert.Equal(bytes, File.ReadAllBytes(file));
            File.WriteAllBytes(file, [1]);
            await CheckAsync("mismatch", 1);
            Assert.Single(await _client.GetPhotoImportSourcesAsync(registered.PhotoAssetId));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Prevents reuse when the registered size disagrees with a matching digest.
    /// </summary>
    [Fact]
    public async Task ReportsInventorySizeMismatch()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            File.WriteAllBytes(Path.Combine(root.FullName, "Scan.tif"), bytes);
            await _client.RegisterPhotoAsync(new RegisterPhoto.Command
            {
                OperationId = Guid.NewGuid(),
                SourceId = _sourceId,
                OriginalRelativePath = "Scan.tif",
                FilePath = "Originals/2020/Scan.tif",
                FileHash = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                FileType = "TIFF",
                FileSize = bytes.Length + 1
            });
            var output = new StringWriter();
            var error = new StringWriter();
            Assert.Equal(1, await PhotoInventoryCommand.RunRepositoryAsync(root.FullName, _sourceId, _client, output, error));
            Assert.Contains("Registered size", error.ToString());
            Assert.Contains("\"status\":\"sizeMismatch\"", output.ToString());
            Assert.Contains("\"suggestedDestination\":null", output.ToString());
            Assert.Contains("\"failures\":1", output.ToString());
        }
        finally
        {
            root.Delete(true);
        }
    }
}
