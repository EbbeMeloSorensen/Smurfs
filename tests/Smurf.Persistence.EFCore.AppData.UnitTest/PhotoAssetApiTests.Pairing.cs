using System.Net;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Photos;
using Smurfs.Persistence.API;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    private async Task UnpairAsync(bool empty)
    {
        _http.DefaultRequestHeaders.Remove(PhotoPairing.Header);
        await using var scope = _host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await db.Set<PhotoRepositoryIdentity>().ExecuteDeleteAsync();
        if (empty)
        {
            await db.PhotoImportSources.ExecuteDeleteAsync();
            await db.PhotoAssets.ExecuteDeleteAsync();
        }
    }

    /// <summary>
    /// Pairs once, moves the directory, and rejects stale expectations after a catalog replacement.
    /// </summary>
    [Fact]
    public async Task InitializeAndReconnectRepository()
    {
        await UnpairAsync(true);
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var root = lab.CreateSubdirectory("Repository");
            var other = lab.CreateSubdirectory("Other");
            using var anonymous = await _http.GetAsync("api/photorepository");
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            root.CreateSubdirectory("unexpected");
            Assert.Equal(1, (await RunConfiguredAsync(lab, "initialize-repository", "--root", root.FullName)).Exit);
            Assert.Null((await _client.GetPhotoPairingAsync()).Repository);
            root.CreateSubdirectory("unexpected").Delete();
            var setup = await RunConfiguredAsync(lab, "initialize-repository", "--root", root.FullName, "--name", "Family");
            Assert.True(setup.Exit == 0, setup.Error);
            var identity = RepositoryMarker.Read(root.FullName)!;
            Assert.Equal("Family", identity.Name);
            Assert.Equal(identity, (await _client.GetPhotoPairingAsync()).Repository);
            Assert.Contains("unchecked", (await RunConfiguredAsync(lab, "inspect-configuration")).Output);
            Assert.Equal(1, (await RunConfiguredAsync(lab, "initialize-repository", "--root", other.FullName)).Exit);
            Assert.Empty(other.GetFiles());
            root.MoveTo(Path.Combine(lab.FullName, "Moved"));
            var moved = await RunConfiguredAsync(lab, "configure-repository", "--root", root.FullName);
            Assert.True(moved.Exit == 0, moved.Error);
            Assert.Contains("Verified", moved.Output);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "check-photos")).Exit);
            MarkRepository(other.FullName);
            Assert.Equal(1, (await RunConfiguredAsync(lab, "check-photos", "--repository-root", other.FullName)).Exit);
            File.WriteAllText(Path.Combine(other.FullName, Marker), "{");
            Assert.Equal(1, (await RunConfiguredAsync(lab, "configure-repository", "--root", other.FullName)).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "check-photos")).Exit);
            var command = Registration(Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Conflict, (await Assert.ThrowsAsync<ApiException>(() => _client.RegisterPhotoAsync(command))).StatusCode);
            _client.ExpectedRepositoryId = identity.Id;
            await _client.GetPhotoManifestAsync();
            await UnpairAsync(true);
            await _client.PairPhotoRepositoryAsync(new(_repository, null));
            Assert.Equal(HttpStatusCode.Conflict, (await Assert.ThrowsAsync<ApiException>(() => _client.RegisterPhotoAsync(command))).StatusCode);
            Assert.Equal(1, (await RunConfiguredAsync(lab, "check-photos")).Exit);
            Assert.Equal(identity, RepositoryMarker.Read(root.FullName));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Recovers a lost response after the database commit using only the original durable intent.
    /// </summary>
    [Fact]
    public async Task RecoverRepositorySetup()
    {
        await UnpairAsync(true);
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var root = lab.CreateSubdirectory("Repository").FullName;
            await Assert.ThrowsAsync<IOException>(() => RepositoryMarker.EstablishAsync(root, _http.BaseAddress!, null, null, null,
                async request =>
                {
                    await _client.PairPhotoRepositoryAsync(request);
                    throw new HttpRequestException();
                }));
            Assert.Throws<InvalidDataException>(() => RepositoryMarker.Read(root));
            var committed = (await _client.GetPhotoPairingAsync()).Repository;
            Assert.NotNull(committed);
            var retry = await RunConfiguredAsync(lab, "initialize-repository", "--root", root);
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.Equal(committed, RepositoryMarker.Read(root));
            Assert.Single(Directory.GetFiles(root));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Requires a complete matching legacy manifest and an explicit adoption command.
    /// </summary>
    [Fact]
    public async Task AdoptVerifiedRepository()
    {
        await UnpairAsync(false);
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var root = lab.CreateSubdirectory("Repository").FullName;
            var bytes = "legacy original"u8.ToArray();
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
            await db.PhotoAssets.ExecuteUpdateAsync(set => set.SetProperty(a => a.FileHash, hash).SetProperty(a => a.FileSize, bytes.LongLength));
            string[] adopt = ["configure-repository", "--root", root, "--adopt"];
            Assert.Equal(1, (await RunConfiguredAsync(lab, adopt)).Exit);
            Assert.Null((await _client.GetPhotoPairingAsync()).Repository);
            var file = Path.Combine(root, _asset.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, bytes);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "check-photos", "--legacy", "--repository-root", root)).Exit);
            Assert.Null(RepositoryMarker.Read(root));
            var result = await RunConfiguredAsync(lab, adopt);
            Assert.True(result.Exit == 0, result.Error + result.Output);
            Assert.NotNull(RepositoryMarker.Read(root));
            Assert.Equal(0, (await RunConfiguredAsync(lab, "check-photos")).Exit);
            Assert.Equal(bytes, File.ReadAllBytes(file));
        }
        finally
        {
            lab.Delete(true);
        }
    }
}
