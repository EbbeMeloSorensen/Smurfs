using System.Text.Json;
using Smurfs.Persistence.API;
using Smurfs.UI.Console.API;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    private string? _overrideRoot;

    /// <summary>
    /// Checks effective overrides, secret-safe inspection and isolation across two endpoint profiles.
    /// </summary>
    [Fact]
    public async Task InspectAndResetEndpoint()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "configure-repository", "--root", options.RepositoryRoot!)).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "add-source", "--name", "Inbox", "--folder", options.Source)).Exit);
            var file = Assert.Single(lab.GetFiles("*.json"));
            var other = new Uri(_http.BaseAddress!, "other/");
            var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(other.AbsoluteUri)));
            var second = file.CopyTo(Path.Combine(lab.FullName, key + ".json"));
            var before = File.ReadAllText(second.FullName);
            _overrideRoot = lab.CreateSubdirectory("Override").FullName;
            var inspection = await RunConfiguredAsync(lab, "inspect-configuration");
            Assert.Equal(0, inspection.Exit);
            Assert.Contains("PhotoRepository__Root", inspection.Output);
            Assert.Contains(_overrideRoot, inspection.Output);
            Assert.Contains(options.RepositoryRoot!, inspection.Output);
            Assert.Contains("Api__BaseUrl", inspection.Output);
            Assert.Contains("SMURFS_API_TOKEN override  present", inspection.Output);
            Assert.DoesNotContain(_client.GetAccessToken(), inspection.Output + inspection.Error);
            Assert.Equal(1, (await RunConfiguredAsync(lab, "inspect-configuration", "--online")).Exit);
            var journal = Path.Combine(options.RepositoryRoot!, ".smurfs-import.json");
            File.WriteAllText(journal, "pending");
            Assert.Equal(1, (await RunConfiguredAsync(lab, "reset-configuration")).Exit);
            Assert.Equal("pending", File.ReadAllText(journal));
            File.Delete(journal);
            var reset = await RunConfiguredAsync(lab, "reset-configuration");
            Assert.Equal(0, reset.Exit);
            Assert.Contains(_overrideRoot, reset.Output);
            Assert.DoesNotContain("Inbox", reset.Output);
            Assert.False(File.Exists(file.FullName));
            Assert.Equal(before, File.ReadAllText(second.FullName));
            Assert.Contains("Inbox", (await RunConfiguredAtAsync(lab, other, "inspect-configuration")).Output);
            Assert.Single(await _client.ListPhotoSourcesAsync());
            Assert.True(File.Exists(Path.Combine(options.RepositoryRoot!, Marker)));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Checks remote renames, explicit reconnection, defaults and stable historical occurrences.
    /// </summary>
    [Fact]
    public async Task ReconnectRenamedCollection()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "configure-repository", "--root", options.RepositoryRoot!)).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "add-source", "--name", "Old", "--folder", options.Source,
                "--source-id", _sourceId.ToString())).Exit);
            var before = Assert.Single(await _client.GetPhotoImportSourcesAsync(_asset.Id));
            await _client.RenamePhotoSourceAsync(new(_sourceId, "Old", "Remote"));
            await Assert.ThrowsAsync<ApiException>(() => _client.RenamePhotoSourceAsync(new(_sourceId, "Old", "Stale")));
            var stale = await RunConfiguredAsync(lab, "inspect-configuration", "--online");
            Assert.Equal(1, stale.Exit);
            Assert.Contains("update-source", stale.Error);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "update-source", "--name", "Old", "--new-name", "Remote")).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "update-source", "--name", "Remote", "--new-name", "Local")).Exit);
            var verified = await RunConfiguredAsync(lab, "inspect-configuration", "--online");
            Assert.Equal(0, verified.Exit);
            Assert.Contains("Local (default)", verified.Output);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "set-default-source", "--clear")).Exit);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "inventory-photos")).Exit);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "inventory-photos", "--source", "Inbox")).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "remove-source", "--name", "Local")).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "add-source", "--name", "Local", "--folder", options.Source)).Exit);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "import-photos")).Exit);
            Assert.Equal(before with { SourceName = "Local" }, Assert.Single(await _client.GetPhotoImportSourcesAsync(_asset.Id)));
            Assert.Equal(_sourceId, Assert.Single(await _client.ListPhotoSourcesAsync()).Id);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Rejects overlapping trees in both directions and protects legacy occurrences during correction.
    /// </summary>
    [Fact]
    public async Task ProtectDisjointSources()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var parent = lab.CreateSubdirectory("Images");
            var child = parent.CreateSubdirectory("Child");
            var sibling = lab.CreateSubdirectory("ImagesBackup");
            Assert.Equal(0, (await RunConfiguredAsync(lab, "configure-repository", "--root", options.RepositoryRoot!)).Exit);
            Task<(int Exit, string Output, string Error)> Add(string name, string folder) =>
                RunConfiguredAsync(lab, "add-source", "--name", name, "--folder", folder);
            Assert.Equal(0, (await Add("Child", child.FullName)).Exit);
            Assert.Equal(2, (await Add("Parent", parent.FullName)).Exit);
            Assert.Equal(2, (await Add("Alias", Path.Combine(child.FullName, "."))).Exit);
            Assert.Equal(0, (await Add("Sibling", sibling.FullName)).Exit);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "update-source", "--name", "Sibling", "--folder", parent.FullName)).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "remove-source", "--name", "Child")).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "add-source", "--name", "Parent", "--folder", parent.FullName,
                "--source-id", _sourceId.ToString())).Exit);
            Assert.Equal(2, (await Add("Child", child.FullName)).Exit);
            var file = Assert.Single(lab.GetFiles("*.json"));
            var profile = JsonSerializer.Deserialize<PhotoProfile>(File.ReadAllText(file.FullName))!;
            var id = (await _client.ListPhotoSourcesAsync()).Single(s => s.Name == "Child").Id;
            profile.Sources.Add(new SourceFolder("Child", id, child.FullName));
            File.WriteAllText(file.FullName, JsonSerializer.Serialize(profile));
            var report = await RunConfiguredAsync(lab, "inspect-configuration");
            Assert.Contains("Overlapping sources", report.Output);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "import-photos", "--source", "Parent")).Exit);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "list-removable-photos", "--source", "Child")).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "remove-source", "--name", "Child")).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "inspect-configuration", "--online")).Exit);
            Assert.Equal(_sourceId, Assert.Single(await _client.GetPhotoImportSourcesAsync(_asset.Id)).SourceId);
        }
        finally
        {
            lab.Delete(true);
        }
    }
}
