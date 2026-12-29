using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Requires authentication and scopes manifest reads to the selected source.
    /// </summary>
    [Fact]
    public async Task CleanupManifestIsScoped()
    {
        using var anonymous = await _http.GetAsync($"api/photosources/{_sourceId}/manifest");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Empty(await _client.GetCleanupManifestAsync(Guid.NewGuid()));
        var row = Assert.Single(await _client.GetCleanupManifestAsync(_sourceId));
        Assert.Equal(_asset.Id, row.AssetId);
        Assert.Equal(_asset.RelativePath, row.Destination);
        Assert.Equal(_asset.FileHash, row.Sha256);
    }

    /// <summary>
    /// Counts verified duplicate paths separately and preserves both the source and provenance across repeated scans.
    /// </summary>
    [Fact]
    public async Task CleanupCountsVerifiedOccurrences()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var source = Path.Combine(options.Source, "Scan.tif");
            var bytes = File.ReadAllBytes(source);
            var copy = Path.Combine(options.Source, "Copy.tif");
            File.Copy(source, copy);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "configure-repository", "--root", options.RepositoryRoot!)).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "add-source", "--name", "Inbox", "--folder", options.Source)).Exit);
            Assert.Equal(0, (await RunConfiguredAsync(lab, "import-photos")).Exit);
            var id = Assert.Single(await _client.ListPhotoSourcesAsync()).Id;
            var before = await _client.GetCleanupManifestAsync(id);
            Assert.Equal(2, before.Count);
            File.Copy(source, Path.Combine(options.Source, "New.tif"));
            var result = await RunConfiguredAsync(lab, "list-removable-photos", "--format", "json");
            Assert.True(result.Exit == 0, result.Error);
            var totals = CleanupTotals(result.Output);
            Assert.Equal(2, totals.GetProperty("eligible").GetInt32());
            Assert.Equal(1, totals.GetProperty("eligibleDuplicates").GetInt32());
            Assert.Equal(1, totals.GetProperty("notImported").GetInt32());
            Assert.Equal(bytes.LongLength * 2, totals.GetProperty("potentialSavingsBytes").GetInt64());
            var repeat = await RunConfiguredAsync(lab, "list-removable-photos", "--format", "json", "--source", "Inbox");
            Assert.Equal(totals.GetProperty("potentialSavingsBytes").GetInt64(), CleanupTotals(repeat.Output).GetProperty("potentialSavingsBytes").GetInt64());
            Assert.Equal(2, (await RunConfiguredAsync(lab, "list-removable-photos", "--format", "json", "--apply")).Exit);
            Assert.Equal(bytes, File.ReadAllBytes(source));
            Assert.Equal(bytes, File.ReadAllBytes(copy));
            File.WriteAllBytes(copy, new byte[bytes.Length]);
            var changed = await RunConfiguredAsync(lab, "list-removable-photos", "--format", "json");
            Assert.Equal(1, CleanupTotals(changed.Output).GetProperty("changed").GetInt32());
            Assert.Equal(bytes.LongLength, CleanupTotals(changed.Output).GetProperty("potentialSavingsBytes").GetInt64());
            Assert.Equal(before.OrderBy(r => r.Path), (await _client.GetCleanupManifestAsync(id)).OrderBy(r => r.Path));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Excludes damaged and missing originals and refuses to assess while recovery or a writer is pending.
    /// </summary>
    [Fact]
    public async Task CleanupRejectsUnverifiedOriginals()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var root = options.RepositoryRoot!;
            Assert.Equal(0, (await ImportAsync(options, _client)).Exit);
            var original = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != Marker).ToArray().Single();
            var bytes = File.ReadAllBytes(original);
            string[] args = ["list-removable-photos", "--format", "json", "--source", options.Source, "--source-id", _sourceId.ToString(), "--repository-root", root];
            File.WriteAllBytes(original, new byte[bytes.Length]);
            var mismatch = await RunConfiguredAsync(lab, args);
            Assert.Equal(1, mismatch.Exit);
            Assert.Contains("mismatchedOriginal", mismatch.Output);
            Assert.Equal(0, CleanupTotals(mismatch.Output).GetProperty("potentialSavingsBytes").GetInt64());
            File.Delete(original);
            var missing = await RunConfiguredAsync(lab, args);
            Assert.Equal(1, missing.Exit);
            Assert.Contains("missingOriginal", missing.Output);
            Assert.False(File.Exists(original));
            File.WriteAllBytes(original, bytes);
            foreach (var name in new[] { ".smurfs-import.lock", ".smurfs-import.json" })
            {
                var marker = Path.Combine(root, name);
                File.WriteAllText(marker, "pending");
                var blocked = await RunConfiguredAsync(lab, args);
                Assert.Equal(1, blocked.Exit);
                Assert.Empty(blocked.Output);
                Assert.Equal("pending", File.ReadAllText(marker));
                File.Delete(marker);
            }

            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(options.Source, "Scan.tif")));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// A second directory entry for the same file cannot demonstrate independent storage.
    /// </summary>
    [Fact]
    public async Task CleanupExcludesHardLinks()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
        {
            return;
        }

        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            Assert.Equal(0, (await ImportAsync(options, _client)).Exit);
            var original = Directory.GetFiles(options.RepositoryRoot!, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != Marker).ToArray().Single();
            var source = Path.Combine(options.Source, "Scan.tif");
            File.Delete(source);
            Assert.True(OperatingSystem.IsWindows() ? CreateHardLink(source, original, IntPtr.Zero) : link(original, source) == 0);
            var result = await RunConfiguredAsync(lab, "list-removable-photos", "--format", "json", "--source", options.Source,
                "--source-id", _sourceId.ToString(), "--repository-root", options.RepositoryRoot!);
            Assert.Equal(1, result.Exit);
            Assert.Contains("unsafeLink", result.Output);
            Assert.Equal(0, CleanupTotals(result.Output).GetProperty("potentialSavingsBytes").GetInt64());
            Assert.Equal(File.ReadAllBytes(original), File.ReadAllBytes(source));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool CreateHardLink(string path, string existing, IntPtr attributes);

    [DllImport("libc")]
    private static extern int link(string existing, string path);

    private static JsonElement CleanupTotals(string output) =>
        JsonSerializer.Deserialize<JsonElement>(output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Last());
}
