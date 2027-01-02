using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.API;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Checks folder history, complete clear, strict validation and both pairing outcomes over HTTP.
    /// </summary>
    [Theory]
    [InlineData("Photos")]
    [InlineData("Entire")]
    public async Task RestoresCompletePhotoCatalog(string selection)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
            await db.PhotoImportSources.ExecuteDeleteAsync();
            await db.PhotoAssets.ExecuteDeleteAsync();
            var options = CreateImport(lab);
            var imported = await ImportAsync(options, _client);
            Assert.True(imported.Exit == 0, imported.Error);
            await _client.NamePhotoSourceAsync(new("Unused"));
            var id = await db.PhotoAssets.Select(asset => asset.Id).SingleAsync();
            var current = await _client.GetPlacementAsync(id);

            async Task<HttpStatusCode> SetFolder(string? folder)
            {
                using var result = await _http.PostAsJsonAsync($"api/photos/{current.PhotoId}/versions", new
                {
                    expectedArchiveId = current.ArchiveId,
                    filePath = current.RelativePath,
                    current.FileHash,
                    current.FileSize,
                    fileType = "TIFF",
                    dateTaken = new DateTime(2020, 1, 1),
                    desiredSubfolder = folder
                });
                return result.StatusCode;
            }

            Assert.Equal(HttpStatusCode.BadRequest, await SetFolder("../outside"));
            Assert.InRange((int) await SetFolder("Holiday in Italy"), 200, 299);
            current = await _client.GetPlacementAsync(id);
            Assert.Equal("Holiday in Italy", current.DesiredSubfolder);
            Assert.InRange((int) await SetFolder(null), 200, 299);
            current = await _client.GetPlacementAsync(id);
            Assert.Null(current.DesiredSubfolder);
            Assert.InRange((int) await SetFolder("Family"), 200, 299);
            await CorrectYearAsync(await _client.GetPlacementAsync(id), 1973);
            var pending = await _client.GetPlacementAsync(id);
            Assert.Equal("Family", pending.DesiredSubfolder);
            Assert.Equal(current.RelativePath, pending.RelativePath);
            var folders = await _http.GetFromJsonAsync<PhotoFolder[]>("api/photos/folders");
            var family = Assert.Single(folders!, f => f.Path == "Photos/1973/Family");
            var member = Assert.Single(family.Members);
            Assert.True(member.Pending);
            var rename = new PhotoBatch(Guid.NewGuid(), new() { [member.Id] = member.ArchiveId },
                [new("desiredSubfolder", "set", "Album")], family.Path);
            var review = await _http.PostAsJsonAsync("api/photos/bulk/preview", rename);
            review.EnsureSuccessStatusCode();
            var proposal = (await review.Content.ReadFromJsonAsync<PhotoBatchResult>())!;
            Assert.Equal("Photos/1973/Album", Assert.Single(proposal.Rows!).Destination);
            var wrong = await _http.PostAsJsonAsync("api/photos/bulk/preview", rename with { SourceFolder = "Photos/1973" });
            Assert.Equal(HttpStatusCode.Conflict, wrong.StatusCode);
            var approved = rename with { Preview = proposal.Preview, Confirm = true };
            const string apply = "api/photos/bulk/apply";
            var applied = await _http.PostAsJsonAsync(apply, approved);
            applied.EnsureSuccessStatusCode();
            pending = await _client.GetPlacementAsync(id);
            Assert.Equal("Album", pending.DesiredSubfolder);
            Assert.Equal(current.RelativePath, pending.RelativePath);
            var root = options.RepositoryRoot!;
            var configured = await RunConfiguredAsync(lab, "configure-repository", "--root", root);
            Assert.True(configured.Exit == 0, configured.Error);
            var files = lab.GetFiles("*", SearchOption.AllDirectories).ToDictionary(f => f.FullName, f => File.ReadAllBytes(f.FullName));
            var backup = (await _http.GetFromJsonAsync<EncyclopediaExport>($"api/encyclopedia/export?scope={selection}"))!;
            Assert.Equal(10, backup.FormatVersion);
            Assert.Equal(_repository.Id, backup.PhotoRepository!.Id);
            Assert.Equal(_sourceId, Assert.Single(backup.UnnamedPhotoSourceIds!));
            var name = Assert.Single(backup.PhotoSourceCollections!);
            var receipt = Assert.Single(backup.PhotoRegistrationReceipts!);
            var bulk = Assert.Single(backup.PhotoBulkReceipts!);
            Assert.Equal(pending.ArchiveId.ToString(), bulk.Archives);
            var route = $"api/encyclopedia/import?scope={selection}&dryRun=false";
            var recovery = route + "&purpose=DisasterRecovery";
            var clear = $"api/encyclopedia/clear/{selection}";
            (await _http.DeleteAsync(clear)).EnsureSuccessStatusCode();
            Assert.Null((await _client.GetPhotoPairingAsync()).Repository);
            Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsJsonAsync(route, backup)).StatusCode);
            foreach (var invalid in new[]
            {
                backup with { UnnamedPhotoSourceIds = [] },
                backup with { PhotoBulkReceipts = [bulk with { Archives = Guid.NewGuid().ToString() }] },
                backup with { PhotoBulkReceipts = [bulk with { RequestHash = "invalid" }] },
                backup with { PhotoSourceCollections = [name, name with { Id = Guid.NewGuid() }] },
                backup with { PhotoRegistrationReceipts = [receipt with { PhotoImportSourceId = Guid.NewGuid() }] }
            })
            {
                Assert.Equal(HttpStatusCode.BadRequest, (await _http.PostAsJsonAsync(recovery, invalid)).StatusCode);
            }

            Assert.False(await db.PhotoAssets.AnyAsync());
            using var restored = await _http.PostAsJsonAsync(recovery, backup);
            Assert.True(restored.IsSuccessStatusCode, await restored.Content.ReadAsStringAsync());
            Assert.Equal(_repository.Id, (await _client.GetPhotoPairingAsync()).Repository!.Id);
            (await _http.PostAsJsonAsync(apply, approved)).EnsureSuccessStatusCode();
            Assert.Equal(pending, await _client.GetPlacementAsync(id));
            Assert.NotNull(await _client.FindPhotoRegistrationAsync(receipt.OperationId));
            Assert.Equal(name.Name, Assert.Single(await _client.ListPhotoSourcesAsync()).Name);
            Assert.Contains(await db.PhotoVersions.ToListAsync(), v => v.DesiredSubfolder == "Holiday in Italy");
            (await _http.DeleteAsync(clear)).EnsureSuccessStatusCode();
            (await _http.PostAsJsonAsync(route + "&purpose=IndependentCopy", backup)).EnsureSuccessStatusCode();
            Assert.Null((await _client.GetPhotoPairingAsync()).Repository);
            var stale = await Assert.ThrowsAsync<ApiException>(() => _client.GetPlacementAsync(id));
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
            Assert.Equal(backup.PhotoVersions!.Count, await db.PhotoVersions.CountAsync());
            Assert.NotEqual(0, (await RunConfiguredAsync(lab, "check-photos")).Exit);
            foreach (var (path, bytes) in files)
            {
                Assert.Equal(bytes, File.ReadAllBytes(path));
            }

            var clone = lab.CreateSubdirectory("Clone");
            var target = Path.Combine(clone.FullName, pending.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(root, pending.RelativePath), target);
            var adopted = await RunConfiguredAsync(lab, "configure-repository", "--root", clone.FullName, "--adopt");
            Assert.True(adopted.Exit == 0, adopted.Error + adopted.Output);
            var paired = (await _client.GetPhotoPairingAsync()).Repository;
            Assert.NotNull(paired);
            Assert.NotEqual(_repository.Id, paired.Id);
        }
        finally
        {
            lab.Delete(true);
        }
    }
}
