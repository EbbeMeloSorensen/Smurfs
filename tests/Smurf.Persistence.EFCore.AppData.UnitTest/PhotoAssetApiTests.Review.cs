using System.Security.Cryptography;
using System.Text.Json;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API;
using Smurfs.UI.Console.API.Verbs;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Requires independently verified registered bytes even when two extra copies match one another.
    /// </summary>
    [Fact]
    public void PhotoIntegritySeparatesWarningsAndCandidates()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var root = lab.CreateSubdirectory("Repository");
            MarkRepository(root.FullName);
            root.CreateSubdirectory(".smurfs");
            var bytes = new byte[] { 1, 2, 3 };
            var original = Path.Combine(root.CreateSubdirectory("Photos/1973").FullName, "Scan.gif");
            var asset = new PhotoIntegrityAsset(Guid.NewGuid(), "Photos/1973/Scan.gif", bytes.Length,
                Convert.ToHexStringLower(SHA256.HashData(bytes)));
            File.WriteAllBytes(original, bytes);
            File.WriteAllBytes(Path.Combine(root.FullName, "First.gif"), bytes);
            File.WriteAllBytes(Path.Combine(root.FullName, "Second.gif"), bytes);
            File.WriteAllText(Path.Combine(root.FullName, "notes.txt"), "unknown");
            JsonElement[] Check(int expected)
            {
                using var output = new StringWriter();
                Assert.Equal(expected, PhotoInventoryCommand.Check(root.FullName, [asset], output));
                return output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
            }

            var clean = Check(0);
            Assert.Equal(3, clean[^1].GetProperty("warnings").GetInt32());
            Assert.Equal(2, clean[..^1].Count(row => row.GetProperty("removalCandidate").GetBoolean()));
            Assert.All(clean[..^1].Where(row => row.GetProperty("removalCandidate").GetBoolean()), row =>
            {
                Assert.Equal("warning", row.GetProperty("severity").GetString());
                Assert.Equal(asset.RelativePath, row.GetProperty("expectedPath").GetString());
                Assert.Equal(asset.RelativePath, row.GetProperty("registeredOriginal").GetString());
                Assert.Equal(row.GetProperty("path").GetString(), row.GetProperty("additionalCopy").GetString());
            });
            Assert.Equal(1, PhotoInventoryCommand.Check(root.FullName, [asset], TextWriter.Null, adopting: true));
            var csv = Path.Combine(lab.FullName, "check.csv");
            Assert.Equal(0, PhotoInventoryCommand.Check(root.FullName, [asset], TextWriter.Null,
                options: new CheckPhotos { Format = "csv", Output = csv, Show = "duplicates" }));
            Assert.Equal(6, File.ReadAllLines(csv).Length);
            Assert.Contains("notes.txt", File.ReadAllText(csv));

            File.Delete(original);
            var missing = Check(1);
            Assert.Equal(1, missing[^1].GetProperty("misplaced").GetInt32());
            Assert.Equal(1, missing[^1].GetProperty("duplicates").GetInt32());
            Assert.All(missing[..^1], row => Assert.False(row.GetProperty("removalCandidate").GetBoolean()));
            File.WriteAllBytes(original, [3, 2, 1]);
            Assert.All(Check(1)[..^1], row => Assert.False(row.GetProperty("removalCandidate").GetBoolean()));
            File.WriteAllBytes(original, bytes);
            using (File.Open(original, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.All(Check(1)[..^1], row => Assert.False(row.GetProperty("removalCandidate").GetBoolean()));
            }

            root.CreateSubdirectory(".smurfs/unexpected");
            Assert.Equal(1, Check(1)[^1].GetProperty("recoveryArtifacts").GetInt32());
            var stage = Path.Combine(root.FullName, ".smurfs-interrupted.tmp");
            File.WriteAllBytes(stage, bytes);
            Assert.Equal(2, Check(1)[^1].GetProperty("recoveryArtifacts").GetInt32());
            Assert.Equal(bytes, File.ReadAllBytes(original));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Checks subtree totals, hidden files, skipped children, incomplete reads, safe exports and retained provenance.
    /// </summary>
    [Fact]
    public async Task CleanupRequiresCompleteSubtrees()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            options.Recursive = true;
            var root = options.RepositoryRoot!;
            var source = options.Source;
            var child = Directory.CreateDirectory(Path.Combine(source, "Album"));
            child.CreateSubdirectory("Empty");
            var first = Path.Combine(source, "Scan.tif");
            var second = Path.Combine(child.FullName, "Copy.tif");
            File.Copy(first, second);
            Assert.Equal(0, (await ImportAsync(options, _client)).Exit);
            var manifest = await _client.GetCleanupManifestAsync(_sourceId);
            var direct = LocalPhotoCleanup.Scan(source, root, manifest, (_, _) => { });
            var top = Assert.Single(direct.Directories);
            Assert.Equal(1, top.SkippedDirectories);
            Assert.Equal("retained", top.Status);
            var all = LocalPhotoCleanup.Scan(source, root, manifest, (_, _) => { }, options.Selection);
            Assert.Equal("eligible", all.Directories[0].Status);
            Assert.Equal(2, all.Directories[0].Eligible);
            Assert.Equal("empty", all.Directories[^1].Status);

            var hidden = Path.Combine(source, ".sidecar");
            File.WriteAllText(hidden, "retain");
            var mixed = LocalPhotoCleanup.Scan(source, root, manifest, (_, _) => { }, options.Selection);
            Assert.Equal("retained", mixed.Directories[0].Status);
            Assert.Equal(1, mixed.Directories[0].Retained);
            Assert.Equal("eligible", mixed.Directories[1].Status);
            Assert.Contains(mixed.Findings, row => row.Status == "hidden");
            using (File.Open(first, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var incomplete = LocalPhotoCleanup.Scan(source, root, manifest, (_, _) => { }, options.Selection);
                Assert.Equal(1, incomplete.Summary.Failures);
                Assert.DoesNotContain(incomplete.Directories, row => row.Status == "eligible");
            }

            var pending = Path.Combine(root, ".smurfs", "batch.json");
            Assert.Throws<IOException>(() => LocalPhotoCleanup.Scan(source, root, manifest, (_, _) => { },
                options.Selection, () => File.WriteAllText(pending, "pending")));
            Assert.Equal("pending", File.ReadAllText(pending));
            File.Delete(pending);
            string[] args = ["list-removable-photos", "--source", source, "--source-id", _sourceId.ToString(),
                "--repository-root", root, "--recursive"];
            var text = await RunConfiguredAsync(lab, args);
            Assert.True(text.Exit == 0, text.Error);
            Assert.Contains("independent backup", text.Output);
            Assert.Contains("retained", text.Output);
            var csv = Path.Combine(lab.FullName, "review.csv");
            var export = await RunConfiguredAsync(lab, [.. args, "--format", "csv", "--output", csv, "--show", "eligible"]);
            Assert.True(export.Exit == 0, export.Error);
            Assert.Empty(export.Output);
            Assert.Contains(hidden, File.ReadAllText(csv));
            Assert.Contains(second, File.ReadAllText(csv));
            Assert.Equal(2, (await RunConfiguredAsync(lab, [.. args, "--output", Path.Combine(source, "unsafe.csv")])).Exit);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "cleanup-photos")).Exit);
            File.Delete(second);
            Assert.Equal(manifest.OrderBy(row => row.Path), (await _client.GetCleanupManifestAsync(_sourceId)).OrderBy(row => row.Path));
            Assert.True(File.Exists(first));
            Assert.True(File.Exists(hidden));
        }
        finally
        {
            lab.Delete(true);
        }
    }
}
