using System.Security.Cryptography;
using System.Text.Json;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.Persistence.API;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Verifies receipts across a disconnect, rejected login and changed identity without touching checkpoints.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InspectsInterruptedImportWithoutWriting(bool committed)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var root = options.RepositoryRoot!;
            string[] inspect = ["inspect-recovery", "--repository-root", root];
            var clear = await RunConfiguredAtAsync(lab, new Uri("http://127.0.0.1:1/"), inspect);
            Assert.True(clear.Exit == 0, clear.Error);
            Assert.Contains("Clear.", clear.Output);
            Assert.False(Directory.Exists(Path.Combine(root, ".smurfs")));
            options.Year = "1973";
            options.Subfolder = "Anton’s birthday";
            options.DateEvidence = "Dad's album";
            using var http = new HttpClient(new DropRegistration(committed, disconnect: true)) { BaseAddress = _http.BaseAddress };
            var interrupted = await ImportAsync(options, new SmurfsApiClient(http));
            Assert.True(interrupted.Exit == 1, interrupted.Error);
            var files = lab.GetFiles("*", SearchOption.AllDirectories).ToDictionary(file => file.FullName, file => File.ReadAllBytes(file.FullName));
            var token = _client.GetAccessToken();
            var local = await RunConfiguredAsync(lab, inspect);
            Assert.True(local.Exit == 0, local.Error);
            Assert.Contains("Resumable", local.Output);
            Assert.Contains("--date-evidence 'Dad''s album'", local.Output);
            Assert.Contains("--year '1973'", local.Output);
            Assert.Contains("Verified", local.Output);
            Assert.Contains("Anton’’s birthday", local.Output);
            Assert.DoesNotContain(token, local.Output);
            var lookup = await RunConfiguredAsync(lab, [.. inspect, "--online"]);
            Assert.True(lookup.Exit == 0, lookup.Output + lookup.Error);
            Assert.Contains(committed ? "Committed." : "Unconfirmed.", lookup.Output);
            Assert.DoesNotContain(token, lookup.Output + lookup.Error);
            _client.UseAccessToken("rejected-test-token");
            var rejected = await RunConfiguredAsync(lab, [.. inspect, "--online"]);
            Assert.Equal(1, rejected.Exit);
            Assert.Contains("Pending operation", rejected.Output);
            Assert.DoesNotContain("rejected-test-token", rejected.Output + rejected.Error);
            Assert.DoesNotContain("import-photos --", rejected.Output);
            _client.UseAccessToken(token);
            options.Year = "1974";
            Assert.Equal(4, (await ImportAsync(options, _client)).Exit);
            options.Year = "1973";
            Assert.Equal(files.Count, lab.GetFiles("*", SearchOption.AllDirectories).Length);
            foreach (var (path, data) in files)
            {
                Assert.Equal(data, File.ReadAllBytes(path));
            }

            var retry = await ImportAsync(options, _client);
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root, ".smurfs")));
            await UnpairAsync(false);
            var mismatch = await RunConfiguredAsync(lab, [.. inspect, "--online"]);
            Assert.Equal(4, mismatch.Exit);
            Assert.Contains("identity", mismatch.Error);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Interrupts a staged copy before publication and resumes the same operation from verified source bytes.
    /// </summary>
    [Fact]
    public async Task InspectsInterruptedStaging()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var root = options.RepositoryRoot!;
            var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(options.Selection),
                new PhotoMetadataReader(), new Sha256PhotoChecksumCalculator());
            using (var journal = options.Selection.OpenJournal(root, options.Source, _sourceId, _http.BaseAddress!))
            {
                var storage = new LocalPhotoRepository(root, new StopDuringStaging());
                var import = new ManagedPhotoImport(inventory, storage, _client, journal);
                var result = await import.RunAsync(options.Source, _sourceId, _ => { }, (_, _) => { });
                Assert.Equal(1, result.Failures);
            }

            var state = PhotoRecovery.Inspect(root);
            Assert.Null(state.Blocked);
            Assert.False(state.Pending!.Published);
            Assert.Equal(OriginalStatus.Missing, state.Destination);
            Assert.Null(await _client.FindPhotoRegistrationAsync(state.Pending.Command.OperationId));
            var retry = await ImportAsync(options, _client);
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.NotNull(await _client.FindPhotoRegistrationAsync(state.Pending.Command.OperationId));
            Assert.Null(PhotoRecovery.Inspect(root).Batch);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    private sealed class StopDuringStaging : IPhotoChecksumCalculator
    {
        /// <inheritdoc />
        public string ComputeSha256(Stream stream)
        {
            if (stream is FileStream file && file.Name.EndsWith(".tmp", StringComparison.Ordinal))
            {
                throw new IOException("Simulated interruption during staging.");
            }

            return new Sha256PhotoChecksumCalculator().ComputeSha256(stream);
        }
    }

    /// <summary>
    /// Resumes a valid root journal without guessing the omitted selection or changing its operation ID.
    /// </summary>
    [Fact]
    public async Task ResumesMatchingLegacyImport()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            options.Recursive = true;
            var root = options.RepositoryRoot!;
            using var http = new HttpClient(new DropRegistration(false)) { BaseAddress = _http.BaseAddress };
            Assert.Equal(1, (await ImportAsync(options, new SmurfsApiClient(http))).Exit);
            var pending = PhotoRecovery.Inspect(root).Pending!;
            var folder = Path.Combine(root, ".smurfs");
            static string Digest(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
            var scope = Digest(new { root, source = options.Source, sourceId = _sourceId, endpoint = _http.BaseAddress!.AbsoluteUri });
            var legacy = new
            {
                Version = 1,
                Scope = scope,
                Pending = pending,
                Checksum = Digest(new { Scope = scope, Pending = pending })
            };
            var path = Path.Combine(root, ".smurfs-import.json");
            File.WriteAllText(path, JsonSerializer.Serialize(legacy));
            Assert.Equal(4, (await ImportAsync(options, _client)).Exit);
            File.Delete(Path.Combine(folder, "batch.json"));
            File.Delete(Path.Combine(folder, "import.json"));
            options.DateEvidence = "Different intent";
            Assert.Equal(4, (await ImportAsync(options, _client)).Exit);
            Assert.Equal(JsonSerializer.Serialize(legacy), File.ReadAllText(path));
            options.DateEvidence = null;
            var retry = await ImportAsync(options, _client);
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.False(File.Exists(path));
            Assert.NotNull(await _client.FindPhotoRegistrationAsync(pending.Command.OperationId));
            Assert.Empty(Directory.GetFileSystemEntries(folder));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Exercises the writer bridge, batch-only progress and safe handling of legacy and unexpected files.
    /// </summary>
    [Fact]
    public async Task InspectsWriterAndBetweenItemState()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var root = options.RepositoryRoot!;
            var folder = Path.Combine(root, ".smurfs");
            var storage = new LocalPhotoRepository(root, new Sha256PhotoChecksumCalculator());
            string[] inspect = ["inspect-recovery", "--repository-root", root];
            using (var journal = options.Selection.OpenJournal(root, options.Source, _sourceId, _http.BaseAddress!))
            {
                journal.Begin(3);
                journal.Advance();
                var active = await RunConfiguredAsync(lab, inspect);
                Assert.True(active.Exit == 0, active.Error);
                Assert.Contains("Active writer", active.Output);
                Assert.ThrowsAny<IOException>(() => storage.OpenRelocationLease());
                Assert.ThrowsAny<IOException>(() => File.Open(Path.Combine(root, ".smurfs-import.lock"), FileMode.OpenOrCreate));
                Assert.ThrowsAny<IOException>(() => File.Open(Path.Combine(folder, "repository.lock"), FileMode.OpenOrCreate));
            }

            var paused = await RunConfiguredAsync(lab, inspect);
            Assert.True(paused.Exit == 0, paused.Error);
            Assert.Contains("last confirmed 1 of 3", paused.Output);
            Assert.Contains("--source-id " + _sourceId, paused.Output);
            Assert.Throws<IOException>(() => storage.OpenRelocationLease());
            Assert.Equal(0, (await ImportAsync(options, _client)).Exit);
            var checkpoint = Path.Combine(root, ".smurfs-import.json");
            var original = Fixture("journal-v1.json");
            File.WriteAllText(checkpoint, original);
            var legacy = await RunConfiguredAsync(lab, inspect);
            Assert.Equal(4, legacy.Exit);
            Assert.Contains("Legacy journal", legacy.Error);
            Assert.DoesNotContain("import-photos --", legacy.Output);
            Assert.Equal(original, File.ReadAllText(checkpoint));
            File.Delete(checkpoint);
            File.WriteAllText(Path.Combine(folder, "relocation.json"), "{}");
            Assert.Equal(4, (await ImportAsync(options, _client)).Exit);
            Assert.Equal(4, (await RunConfiguredAsync(lab, inspect)).Exit);
        }
        finally
        {
            lab.Delete(true);
        }
    }
}
