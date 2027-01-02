using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.Persistence.API;
using Smurfs.UI.Console.API;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Corrects a year, previews and applies relocation through the console, and resolves both knowledge snapshots.
    /// </summary>
    [Fact]
    public async Task PhotoRelocationPreservesHistory()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var original = await SeedRelocationAsync(root);
            var prior = await _http.GetFromJsonAsync<PhotoDto>($"api/photos/{original.PhotoId}");
            await CorrectYearAsync(original, 1973);
            var folder = root.CreateSubdirectory("Photos/1973");
            var blocker = Path.Combine(folder.FullName, "Scan.tif");
            File.WriteAllText(blocker, "keep");
            await _client.RegisterPhotoAsync(Registration(Guid.NewGuid(),
                path: $"Photos/1973/Scan_{original.FileHash[..8]}.tif", hash: 'c'));
            var expected = $"Photos/1973/Scan_{original.FileHash[..12]}.tif";
            MarkRepository(root.FullName);
            var preview = await RunRelocationAsync(root, original.AssetId, false);
            Assert.Equal("pending", preview.Status);
            Assert.Equal(original.RelativePath, preview.CurrentPath);
            Assert.Equal(expected, preview.Destination);
            Assert.Single(folder.GetFiles());
            Assert.Equal(original.RelativePath, (await _client.GetPlacementAsync(original.AssetId)).RelativePath);

            var applied = await RunRelocationAsync(root, original.AssetId, true);
            Assert.Equal("relocated", applied.Status);
            Assert.True(applied.Copied);
            Assert.Null(applied.RetainedPath);
            Assert.Equal(expected, applied.CurrentPath);
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(root.FullName, expected)));
            Assert.False(File.Exists(Path.Combine(root.FullName, original.RelativePath)));
            Assert.Equal("keep", File.ReadAllText(blocker));
            Assert.Equal("current", (await RunRelocationAsync(root, original.AssetId, true)).Status);
            Assert.Equal(2, folder.GetFiles().Length);
            Assert.Null(await _client.FindPhotoAssetByPathAsync(original.RelativePath));
            Assert.Single(await _client.GetPhotoImportSourcesAsync(original.AssetId));

            var url = $"api/photos/{original.PhotoId}";
            var old = await _http.GetFromJsonAsync<PhotoDto>(url + "?knownAt=" + Uri.EscapeDataString(prior!.RecordedAt.ToString("O")));
            var current = await _http.GetFromJsonAsync<PhotoDto>(url);
            Assert.Equal(1975, old!.DateTaken!.Value.Year);
            Assert.Equal(1973, current!.DateTaken!.Value.Year);
            Assert.NotEqual(old.ArchiveId, current.ArchiveId);
            foreach (var snapshot in new[] { old, current })
            {
                Assert.Equal(original.AssetId, snapshot.PhotoAssetId);
                Assert.Equal(expected, snapshot.ManagedRelativePath);
                Assert.Equal(original.RelativePath, snapshot.FilePath);
            }

            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            Assert.Equal(2, await db.PhotoVersions.CountAsync(v => v.PhotoId == original.PhotoId));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Rejects unauthenticated, stale, unsafe, inconsistent and occupied destinations.
    /// </summary>
    [Fact]
    public async Task PhotoRelocationGuardsSwitch()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var original = await SeedRelocationAsync(root);
            var command = new SwitchPhotoPath(original.AssetId, original.ArchiveId, original.RelativePath,
                "Photos/1973/Scan.tif", original.FileHash, original.FileSize);
            using var anonymous = new HttpClient { BaseAddress = _http.BaseAddress };
            using var rejected = await anonymous.PostAsJsonAsync("api/photoassets/relocate", command);
            Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
            await CorrectYearAsync(original, 1973);
            var stale = await Assert.ThrowsAsync<ApiException>(() => _client.SwitchPathAsync(command));
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            var updated = await _client.GetPlacementAsync(original.AssetId);
            command = command with { ArchiveId = updated.ArchiveId };
            var unsafePath = await Assert.ThrowsAsync<ApiException>(() =>
                _client.SwitchPathAsync(command with { Destination = "Photos/../Scan.tif" }));
            Assert.Equal(HttpStatusCode.BadRequest, unsafePath.StatusCode);
            await _client.RegisterPhotoAsync(Registration(Guid.NewGuid(), path: "Photos/1973/SCAN.tif", hash: 'd'));
            foreach (var invalid in new[]
            {
                command, command with { FileSize = 1 }, command with { ExpectedPath = "Photos/1974/Scan.tif" },
                command with { Destination = "Photos/1974/Scan.tif" }, command with { Destination = "Photos/1973/Other.tif" }
            })
            {
                var conflict = await Assert.ThrowsAsync<ApiException>(() => _client.SwitchPathAsync(invalid));
                Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            }

            Assert.Equal(updated, await _client.GetPlacementAsync(original.AssetId));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Reconciles a lost response or reuses the already verified copy after a lost request.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PhotoRelocationSurvivesDisconnect(bool committed)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var original = await SeedRelocationAsync(root);
            await CorrectYearAsync(original, 1973);
            using var http = new HttpClient(new InterruptSwitch(committed)) { BaseAddress = _http.BaseAddress };
            var client = new SmurfsApiClient(http);
            client.ExpectedRepositoryId = _repository.Id;
            client.UseAccessToken(_client.GetAccessToken());
            var storage = new LocalPhotoRepository(root.FullName, new Sha256PhotoChecksumCalculator());
            var move = new PhotoRelocation(client, storage);
            if (committed)
            {
                Assert.Equal("relocated", (await move.RunAsync(original.AssetId, true)).Status);
            }
            else
            {
                await Assert.ThrowsAsync<IOException>(() => move.RunAsync(original.AssetId, true));
                Assert.Equal(original.RelativePath, (await _client.GetPlacementAsync(original.AssetId)).RelativePath);
                var resumed = await new PhotoRelocation(_client, storage).RunAsync(original.AssetId, true);
                Assert.False(resumed.Copied);
                Assert.Equal("relocated", resumed.Status);
            }

            Assert.Equal("Photos/1973/Scan.tif", (await _client.GetPlacementAsync(original.AssetId)).RelativePath);
            Assert.Equal(2, root.GetFiles("*", SearchOption.AllDirectories).Length);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Refuses to publish changed or missing original bytes or interfere with a pending import.
    /// </summary>
    [Fact]
    public async Task PhotoRelocationRejectsDamagedSource()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var original = await SeedRelocationAsync(root);
            await CorrectYearAsync(original, 1973);
            var path = Path.Combine(root.FullName, original.RelativePath);
            var storage = new LocalPhotoRepository(root.FullName, new Sha256PhotoChecksumCalculator());
            var move = new PhotoRelocation(_client, storage);
            var bytes = File.ReadAllBytes(path);
            bytes[0] ^= 1;
            File.WriteAllBytes(path, bytes);
            await Assert.ThrowsAsync<IOException>(() => move.RunAsync(original.AssetId, true));
            Assert.Equal(bytes, File.ReadAllBytes(path));
            File.Delete(path);
            await Assert.ThrowsAsync<IOException>(() => move.RunAsync(original.AssetId, true));
            Assert.Equal(original.RelativePath, (await _client.GetPlacementAsync(original.AssetId)).RelativePath);
            Assert.Empty(root.GetFiles("*", SearchOption.AllDirectories));
            File.WriteAllText(Path.Combine(root.FullName, ".smurfs-import.json"), "pending");
            Assert.Throws<IOException>(() => storage.OpenRelocationLease());
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Simulates an edit after local verification and before the server processes the switch.
    /// </summary>
    [Fact]
    public async Task PhotoRelocationRejectsConcurrentCorrection()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var original = await SeedRelocationAsync(root);
            await CorrectYearAsync(original, 1973);
            var active = await _client.GetPlacementAsync(original.AssetId);
            var target = Path.Combine(root.FullName, "Photos/1973/Scan.tif");
            using var http = new HttpClient(new EditBeforeSwitch(async () =>
            {
                Assert.True(File.Exists(target));
                await CorrectYearAsync(active, 1972);
            }));
            http.BaseAddress = _http.BaseAddress;
            var client = new SmurfsApiClient(http);
            client.ExpectedRepositoryId = _repository.Id;
            client.UseAccessToken(_client.GetAccessToken());
            var storage = new LocalPhotoRepository(root.FullName, new Sha256PhotoChecksumCalculator());
            var move = new PhotoRelocation(client, storage);
            var error = await Assert.ThrowsAsync<IOException>(() => move.RunAsync(original.AssetId, true));
            Assert.Equal(HttpStatusCode.Conflict, Assert.IsType<ApiException>(error.InnerException).StatusCode);
            Assert.Contains("Photos/1973/Scan.tif", error.Message);
            var current = await _client.GetPlacementAsync(original.AssetId);
            Assert.Equal(original.RelativePath, current.RelativePath);
            Assert.Equal(1972, current.CaptureYear);
            Assert.Equal(File.ReadAllBytes(Path.Combine(root.FullName, original.RelativePath)), File.ReadAllBytes(target));
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class EditBeforeSwitch(Func<Task> edit) : DelegatingHandler(new HttpClientHandler { UseProxy = false })
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/relocate", StringComparison.Ordinal))
            {
                await edit();
            }

            return await base.SendAsync(request, token);
        }
    }

    /// <summary>
    /// Checks folder preservation through registration, placement lookup, verified relocation and readback.
    /// </summary>
    [Fact]
    public async Task PreserveFolderAcrossYearCorrection()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var original = await SeedRelocationAsync(root, "Holiday in Italy");
            MarkRepository(root.FullName);
            await CorrectYearAsync(original, 1973);
            var asset = (await _client.FindPhotoAssetsByHashesAsync([original.FileHash]))[original.FileHash];
            Assert.Equal("Photos/1973/Holiday in Italy", asset.ExpectedFolder);
            var preview = await RunRelocationAsync(root, original.AssetId, false);
            Assert.Equal("Photos/1973/Holiday in Italy/Scan.tif", preview.Destination);
            var moved = await RunRelocationAsync(root, original.AssetId, true);
            Assert.Equal(preview.Destination, moved.Destination);
            Assert.Equal(moved.Destination, (await _client.GetPlacementAsync(original.AssetId)).RelativePath);
            Assert.False(Directory.Exists(Path.Combine(root.FullName, "Photos", "1975")));
            Assert.Equal(Convert.FromBase64String(PhotoInventoryTests.CameraFixture),
                File.ReadAllBytes(Path.Combine(root.FullName, moved.Destination)));
        }
        finally
        {
            root.Delete(true);
        }
    }

    private async Task<PhotoPlacement> SeedRelocationAsync(DirectoryInfo root, string? folder = null)
    {
        var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
        var directory = ManagedPhotoPath.Folder(1975, folder);
        root.CreateSubdirectory(directory);
        var path = directory + "/Scan.tif";
        File.WriteAllBytes(Path.Combine(root.FullName, path), bytes);
        var receipt = await _client.RegisterPhotoAsync(new RegisterPhoto.Command
        {
            OperationId = Guid.NewGuid(),
            SourceId = _sourceId,
            OriginalRelativePath = "Scan.tif",
            FilePath = path,
            FileSize = bytes.Length,
            FileType = "TIFF",
            DateTaken = new DateTime(1975, 1, 1),
            FileHash = Convert.ToHexStringLower(SHA256.HashData(bytes))
        });
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        return await _client.GetPlacementAsync(receipt.PhotoAssetId);
    }

    private async Task CorrectYearAsync(PhotoPlacement original, int year)
    {
        using var response = await _http.PostAsJsonAsync($"api/photos/{original.PhotoId}/versions", new UpdatePhoto.PhotoRequest
        {
            ExpectedArchiveId = original.ArchiveId,
            FilePath = original.RelativePath,
            FileHash = original.FileHash,
            FileType = "TIFF",
            FileSize = original.FileSize,
            DateTaken = new DateTime(year, 1, 1)
        });
        response.EnsureSuccessStatusCode();
    }

    private async Task<PhotoRelocationResult> RunRelocationAsync(DirectoryInfo root, Guid assetId, bool apply)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = root.FullName,
            ArgumentList =
            {
                "exec", "--runtimeconfig", Path.ChangeExtension(typeof(PhotoAssetApiTests).Assembly.Location, ".runtimeconfig.json"),
                typeof(PhotoInventoryCommand).Assembly.Location, "relocate-photos", "--format", "json", "--asset-id", assetId.ToString(),
                "--repository-root", root.FullName
            }
        };
        if (apply)
        {
            info.ArgumentList.Add("--apply");
        }

        info.Environment["Api__BaseUrl"] = _http.BaseAddress!.AbsoluteUri;
        info.Environment["SMURFS_API_TOKEN"] = _client.GetAccessToken();
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, await error);
        return JsonSerializer.Deserialize<PhotoRelocationResult>((await output).Split('\n')[0], JsonSerializerOptions.Web)!;
    }

    private sealed class InterruptSwitch(bool committed) : DelegatingHandler(new HttpClientHandler { UseProxy = false })
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/relocate", StringComparison.Ordinal))
            {
                if (committed)
                {
                    using var response = await base.SendAsync(request, token);
                    response.EnsureSuccessStatusCode();
                }

                throw new HttpRequestException("Simulated disconnect.");
            }

            return await base.SendAsync(request, token);
        }
    }
}
