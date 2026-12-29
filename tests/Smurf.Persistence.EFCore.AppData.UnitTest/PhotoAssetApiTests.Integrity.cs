using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.UI.Console.API;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Checks authentication and the limited manifest for an asset without a current photo version.
    /// </summary>
    [Fact]
    public async Task PhotoIntegrityManifestRequiresSignIn()
    {
        using var rejected = await _http.GetAsync("api/photoassets/manifest");
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        var asset = Assert.Single(await _client.GetPhotoManifestAsync());
        Assert.Equal(_asset.Id, asset.Id);
        Assert.Equal(_asset.FileSize, asset.FileSize);
        Assert.Equal(_asset.FileHash, asset.FileHash);
        Assert.Equal(_asset.RelativePath, asset.RelativePath);
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        using var response = await _http.GetAsync("api/photoassets/manifest");
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(4, body.RootElement[0].EnumerateObject().Count());
    }

    /// <summary>
    /// Runs the signed-in console against a matching repository, then compares a damaged copy without repairs.
    /// </summary>
    [Fact]
    public async Task PhotoIntegrityDetectsRepositoryDiscrepancies()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            var seed = await db.PhotoAssets.SingleAsync();
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            db.Entry(seed).Property(a => a.FileHash).CurrentValue = Convert.ToHexStringLower(SHA256.HashData(bytes));
            db.Entry(seed).Property(a => a.FileSize).CurrentValue = bytes.LongLength;
            await db.SaveChangesAsync();
            root.CreateSubdirectory("Originals/1973");
            var good = Path.Combine(root.FullName, seed.RelativePath);
            File.WriteAllBytes(good, bytes);
            var folder = root.CreateSubdirectory("Originals/2020");
            foreach (var name in new[] { "Missing", "Changed", "Moved", "Short" })
            {
                var image = bytes.Concat(System.Text.Encoding.UTF8.GetBytes(name)).ToArray();
                var path = $"Originals/2020/{name}.tif";
                File.WriteAllBytes(Path.Combine(root.FullName, path), image);
                await _client.RegisterPhotoAsync(new RegisterPhoto.Command
                {
                    SourceId = _sourceId,
                    OperationId = Guid.NewGuid(),
                    OriginalRelativePath = name + ".tif",
                    FilePath = path,
                    FileHash = Convert.ToHexStringLower(SHA256.HashData(image)),
                    FileSize = image.Length,
                    FileType = "TIFF"
                });
            }

            var catalog = await _client.GetPhotoManifestAsync();
            MarkRepository(root.FullName);
            var clean = await RunIntegrityAsync(root, _client.GetAccessToken());
            Assert.True(clean.Exit == 0, clean.Error);
            Assert.Contains("\"registered\":5,\"verified\":5", clean.Output);
            var anonymous = await RunIntegrityAsync(root, "bad-token");
            Assert.Equal(1, anonymous.Exit);
            Assert.Empty(anonymous.Output);

            File.Delete(Path.Combine(folder.FullName, "Missing.tif"));
            var changed = Path.Combine(folder.FullName, "Changed.tif");
            var altered = File.ReadAllBytes(changed);
            altered[0] ^= 1;
            File.WriteAllBytes(changed, altered);
            File.WriteAllBytes(Path.Combine(folder.FullName, "Short.tif"), [1]);
            File.Move(Path.Combine(folder.FullName, "Moved.tif"), Path.Combine(root.FullName, "renamed.tif"));
            File.Copy(good, Path.Combine(folder.FullName, "duplicate.jpg"));
            File.WriteAllText(Path.Combine(folder.FullName, "extra.jpg"), "unexpected");
            var before = root.GetFiles("*", SearchOption.AllDirectories)
                .ToDictionary(file => file.FullName, file => File.ReadAllBytes(file.FullName));
            var check = await RunIntegrityAsync(root, _client.GetAccessToken());
            Assert.Equal(1, check.Exit);
            Assert.DoesNotContain(root.FullName, check.Output);
            var lines = check.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(new PhotoIntegritySummary(5, 1, 1, 2, 1, 1, 1, 0),
                JsonSerializer.Deserialize<PhotoIntegritySummary>(lines[^1], JsonSerializerOptions.Web));
            var findings = lines[..^1].Select(line => JsonSerializer.Deserialize<PhotoIntegrityFinding>(line, JsonSerializerOptions.Web)!);
            Assert.Contains(findings, f => f.Status == "misplaced" && f.Path == "renamed.tif" && f.ExpectedPath == "Originals/2020/Moved.tif");
            Assert.Contains(findings, f => f.Status == "missing" && f.Path == "Originals/2020/Missing.tif");
            Assert.Equal(before.Count, root.GetFiles("*", SearchOption.AllDirectories).Length);
            foreach (var pair in before)
            {
                Assert.Equal(pair.Value, File.ReadAllBytes(pair.Key));
            }

            Assert.Equal(catalog.ToArray(), (await _client.GetPhotoManifestAsync()).ToArray());
            Assert.Equal(4, await db.Set<PhotoRegistrationReceipt>().CountAsync());
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Rejects unsafe catalog paths and preserves an unresolved journal without leaking its contents.
    /// </summary>
    [Fact]
    public async Task PhotoIntegrityProtectsOperationalFiles()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            MarkRepository(root.FullName);
            var journal = Path.Combine(root.FullName, ".smurfs-import.json");
            File.WriteAllText(journal, "private checkpoint");
            var result = await RunIntegrityAsync(root, _client.GetAccessToken());
            Assert.Equal(1, result.Exit);
            Assert.Contains("\"failures\":1", result.Output);
            Assert.DoesNotContain("private checkpoint", result.Output);
            Assert.Equal("private checkpoint", File.ReadAllText(journal));
            var asset = Assert.Single(await _client.GetPhotoManifestAsync());
            var writer = new StringWriter();
            Assert.Throws<ArgumentException>(() => PhotoInventoryCommand.Check(root.FullName,
                [asset with { RelativePath = "../escape.jpg" }], writer));
            Assert.Throws<InvalidDataException>(() => PhotoInventoryCommand.Check(root.FullName, [asset, asset], writer));
            Assert.Empty(writer.ToString());
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Shows the locations expected for swapped content and accepts an empty repository with no assets.
    /// </summary>
    [Fact]
    public void PhotoIntegrityRecognizesSwappedBytes()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Assert.Equal(0, PhotoInventoryCommand.Check(root.FullName, [], TextWriter.Null));
            root.CreateSubdirectory("Originals/UnknownYear");
            var first = new PhotoIntegrityAsset(Guid.NewGuid(), "Originals/UnknownYear/First.gif", 1,
                Convert.ToHexStringLower(SHA256.HashData(new byte[] { 1 })));
            var second = new PhotoIntegrityAsset(Guid.NewGuid(), "Originals/UnknownYear/Second.gif", 1,
                Convert.ToHexStringLower(SHA256.HashData(new byte[] { 2 })));
            File.WriteAllBytes(Path.Combine(root.FullName, first.RelativePath), [2]);
            File.WriteAllBytes(Path.Combine(root.FullName, second.RelativePath), [1]);
            var output = new StringWriter();
            Assert.Equal(1, PhotoInventoryCommand.Check(root.FullName, [first, second], output));
            var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            var findings = lines[..^1].Select(line => JsonSerializer.Deserialize<PhotoIntegrityFinding>(line, JsonSerializerOptions.Web)!);
            Assert.Contains(findings, f => f.Status == "changed" && f.Path == first.RelativePath && f.ExpectedPath == second.RelativePath);
            Assert.Contains(findings, f => f.Status == "changed" && f.Path == second.RelativePath && f.ExpectedPath == first.RelativePath);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private async Task<(int Exit, string Output, string Error)> RunIntegrityAsync(DirectoryInfo root, string token)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = root.FullName,
            ArgumentList =
            {
                "exec", "--runtimeconfig", Path.ChangeExtension(typeof(PhotoAssetApiTests).Assembly.Location, ".runtimeconfig.json"),
                typeof(PhotoInventoryCommand).Assembly.Location, "check-photos", "--format", "json", "--repository-root", root.FullName
            }
        };
        info.Environment["Api__BaseUrl"] = _http.BaseAddress!.AbsoluteUri;
        info.Environment["SMURFS_API_TOKEN"] = token;
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output, await error);
    }
}
