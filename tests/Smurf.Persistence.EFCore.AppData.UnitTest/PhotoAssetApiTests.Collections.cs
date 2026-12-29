using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.API;
using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.UI.Console.API;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Names earlier occurrences without changing their identity and rejects conflicting or invalid registrations.
    /// </summary>
    [Fact]
    public async Task PhotoCollectionsAdoptExistingSources()
    {
        using var anonymous = await _http.PostAsJsonAsync("api/photosources", new { name = "Inbox" });
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var list = await _http.GetAsync("api/photosources");
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        var before = Assert.Single(await _client.GetPhotoImportSourcesAsync(_asset.Id));
        Assert.Null(before.SourceName);
        var saved = await _client.NamePhotoSourceAsync(new("Family Inbox", _sourceId));
        Assert.Equal(_sourceId, saved.Id);
        Assert.Equal(saved, await _client.NamePhotoSourceAsync(new("family inbox")));
        Assert.Equal(saved, Assert.Single(await _client.ListPhotoSourcesAsync()));
        var after = Assert.Single(await _client.GetPhotoImportSourcesAsync(_asset.Id));
        Assert.Equal(before with { SourceName = "Family Inbox" }, after);
        foreach (var request in new[] { new NamePhotoCollection("Family Inbox", Guid.NewGuid()), new NamePhotoCollection("Other", saved.Id) })
        {
            var conflict = await Assert.ThrowsAsync<ApiException>(() => _client.NamePhotoSourceAsync(request));
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        }

        foreach (var name in new[] { " ", "../Inbox", "C:\\Photos", "Inbox\n", new string('x', 101) })
        {
            var invalid = await Assert.ThrowsAsync<ApiException>(() => _client.NamePhotoSourceAsync(new(name)));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        Assert.Single(await _client.ListPhotoSourcesAsync());
    }

    /// <summary>
    /// Starts fresh processes to configure, preview, import, rebind a folder and select a different default.
    /// </summary>
    [Fact]
    public async Task PhotoCollectionsDriveConsoleDefaults()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var root = options.RepositoryRoot!;
            var first = await RunConfiguredAsync(lab, "configure-repository", "--root", root);
            Assert.True(first.Exit == 0, first.Error);
            var add = await RunConfiguredAsync(lab, "add-source", "--name", "Inbox", "--folder", options.Source);
            Assert.True(add.Exit == 0, add.Error);
            Assert.Contains("Inbox (default)", add.Output);
            var collection = Assert.Single(await _client.ListPhotoSourcesAsync());
            Assert.NotEqual(Guid.Empty, collection.Id);
            var preview = await RunConfiguredAsync(lab, "inventory-photos", "--format", "json");
            Assert.True(preview.Exit == 0, preview.Error);
            Assert.Contains(collection.Id.ToString(), preview.Output);
            Assert.Contains("\"localStatus\":\"available\"", preview.Output);
            Assert.Equal(Path.Combine(root, Marker), Assert.Single(Directory.GetFileSystemEntries(root)));
            var import = await RunConfiguredAsync(lab, "import-photos", "--format", "json");
            Assert.True(import.Exit == 0, import.Error);
            Assert.Contains("\"copied\":1", import.Output);
            var hash = Convert.ToHexStringLower(SHA256.HashData(Convert.FromBase64String(PhotoInventoryTests.CameraFixture)));
            var asset = await _client.FindPhotoAssetByHashAsync(hash);
            var occurrence = Assert.Single(await _client.GetPhotoImportSourcesAsync(asset!.Id));
            Assert.Equal(collection.Id, occurrence.SourceId);
            Assert.Equal("Inbox", occurrence.SourceName);
            var after = await RunConfiguredAsync(lab, "inventory-photos", "--format", "json", "--source", "Inbox");
            Assert.True(after.Exit == 0, after.Error);
            Assert.Contains("\"localStatus\":\"verified\"", after.Output);

            var moved = Path.Combine(lab.FullName, "Moved folder");
            Directory.Move(options.Source, moved);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "add-source", "--name", "Inbox", "--folder", moved)).Exit);
            var update = await RunConfiguredAsync(lab, "update-source", "--name", "inbox", "--folder", moved);
            Assert.True(update.Exit == 0, update.Error);
            var retry = await RunConfiguredAsync(lab, "import-photos", "--format", "json", "--source", "INBOX");
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.Contains("\"alreadyRecorded\":1", retry.Output);
            Assert.Equal(occurrence, Assert.Single(await _client.GetPhotoImportSourcesAsync(asset.Id)));
            var other = lab.CreateSubdirectory("Second");
            var second = await RunConfiguredAsync(lab, "add-source", "--name", "Other", "--folder", other.FullName);
            Assert.True(second.Exit == 0, second.Error);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "set-default-source", "--name", "Other")).Exit);
            Assert.Contains("Other (default)", (await RunConfiguredAsync(lab, "inspect-configuration")).Output);
            Assert.Contains("\"files\":0", (await RunConfiguredAsync(lab, "inventory-photos", "--format", "json")).Output);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "import-photos", "--format", "json", "--source", "unknown")).Exit);
            Assert.Equal(1, (await RunConfiguredAsync(lab, "add-source", "--name", "Overlap", "--folder", root)).Exit);
            Assert.Equal(2, (await _client.ListPhotoSourcesAsync()).Count);
            var profile = Assert.Single(lab.GetFiles("*.json", SearchOption.TopDirectoryOnly));
            Assert.DoesNotContain(_client.GetAccessToken(), File.ReadAllText(profile.FullName));
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            Assert.Equal(1, await db.PhotoVersions.CountAsync());
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Rejects stale identities after a catalog replacement and isolates bindings by API endpoint.
    /// </summary>
    [Fact]
    public async Task PhotoCollectionsRejectMismatchedCatalog()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "configure-repository", "--root", options.RepositoryRoot!)).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "add-source", "--name", "Inbox", "--folder", options.Source,
                "--source-id", _sourceId.ToString())).Exit);
            Assert.Equal("Inbox", Assert.Single(await _client.GetPhotoImportSourcesAsync(_asset.Id)).SourceName);
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            await db.Set<PhotoSourceCollection>().ExecuteDeleteAsync();
            var rejected = await RunConfiguredAsync(lab, "import-photos", "--format", "json");
            Assert.Equal(1, rejected.Exit);
            Assert.Contains("does not recognize", rejected.Error);
            Assert.Equal(Path.Combine(options.RepositoryRoot!, Marker), Assert.Single(Directory.GetFileSystemEntries(options.RepositoryRoot!)));
            var other = await RunConfiguredAtAsync(lab, new Uri(_http.BaseAddress!, "other/"), "inspect-configuration");
            Assert.Equal(0, other.Exit);
            Assert.DoesNotContain("Inbox", other.Output);
            Assert.DoesNotContain(options.RepositoryRoot!, other.Output);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    private Task<(int Exit, string Output, string Error)> RunConfiguredAsync(DirectoryInfo lab, params string[] arguments) =>
        RunConfiguredAtAsync(lab, _http.BaseAddress!, arguments);

    private async Task<(int Exit, string Output, string Error)> RunConfiguredAtAsync(DirectoryInfo lab, Uri address,
        params string[] arguments)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = lab.FullName,
            ArgumentList =
            {
                "exec", "--runtimeconfig", Path.ChangeExtension(typeof(PhotoAssetApiTests).Assembly.Location, ".runtimeconfig.json"),
                typeof(PhotoInventoryCommand).Assembly.Location
            }
        };
        if (arguments.FirstOrDefault() == "inspect-recovery")
        {
            info.StandardOutputEncoding = System.Text.Encoding.UTF8;
            info.StandardErrorEncoding = System.Text.Encoding.UTF8;
        }

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        info.Environment.Remove("PhotoRepository__Root");
        if (_overrideRoot != null)
        {
            info.Environment["PhotoRepository__Root"] = _overrideRoot;
        }
        info.Environment["SMURFS_PHOTO_CONFIG_DIR"] = lab.FullName;
        info.Environment["Api__BaseUrl"] = address.AbsoluteUri;
        info.Environment["SMURFS_API_TOKEN"] = _client.GetAccessToken();
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output, await error);
    }
}
