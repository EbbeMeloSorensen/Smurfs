using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.Persistence.API;
using Smurfs.Persistence.Encyclopedia.Repositories;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Starts a fresh console after losing both registration and lookup connectivity on either side of commit.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ManagedImportRecoversAcrossProcesses(bool committed)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var handler = new DropRegistration(committed, disconnect: true);
            using var http = new HttpClient(handler) { BaseAddress = _http.BaseAddress };
            var interrupted = await ImportAsync(options, new SmurfsApiClient(http));
            Assert.Equal(1, interrupted.Exit);
            var operation = Assert.Single(handler.Operations);
            var checkpoint = Path.Combine(options.RepositoryRoot!, ".smurfs", "import.json");
            var json = File.ReadAllText(checkpoint);
            Assert.Contains(operation.ToString(), json);
            Assert.DoesNotContain(_client.GetAccessToken(), json);
            Assert.DoesNotContain(lab.Name, json);
            Assert.Equal(committed, await _client.FindPhotoRegistrationAsync(operation) != null);

            var info = ImportProcess(lab, options);
            info.Environment["SMURFS_API_TOKEN"] = _client.GetAccessToken();
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, await error);
            Assert.Contains("\"status\":\"recovered\"", await output);
            Assert.Contains("\"copied\":0", await output);
            Assert.Contains(operation.ToString(), await output);
            Assert.False(File.Exists(checkpoint));
            Assert.NotNull(await _client.FindPhotoRegistrationAsync(operation));
            Assert.Single(Directory.GetFiles(options.RepositoryRoot!, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != Marker).ToArray());
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteContext>();
            Assert.Equal(1, await db.PhotoVersions.CountAsync());
            Assert.Equal(1, await db.Set<PhotoRegistrationReceipt>().CountAsync());
            Assert.Equal(2, await db.PhotoImportSources.CountAsync());
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Interrupts a flushed checkpoint and inserts a competing source before the original in scan order.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ManagedImportResumesPinnedDestination(bool published)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var original = Path.Combine(options.Source, "Scan.tif");
            var bytes = File.ReadAllBytes(original);
            var b = Directory.CreateDirectory(Path.Combine(options.Source, "B"));
            File.Move(original, Path.Combine(b.FullName, "Scan.tif"));
            var checksums = new Sha256PhotoChecksumCalculator();
            options.Recursive = true;
            var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(options.Selection), new PhotoMetadataReader(), checksums);
            var storage = new LocalPhotoRepository(options.RepositoryRoot!, checksums);
            using (var journal = new InterruptCheckpoint(storage.OpenJournal(options.Source, _sourceId, _http.BaseAddress!), published))
            {
                var import = new ManagedPhotoImport(inventory, storage, _client, journal);
                var result = await import.RunAsync(options.Source, _sourceId, _ => { }, (_, _) => { });
                Assert.Equal(1, result.Failures);
                Assert.Equal(published, journal.Pending!.Published);
                Assert.Null(await _client.FindPhotoRegistrationAsync(journal.Pending.Command.OperationId));
            }

            var target = Path.Combine(options.RepositoryRoot!, "Originals/2020/Scan.tif");
            Assert.Equal(published, File.Exists(target));
            var other = bytes.ToArray();
            other[98] = (byte) 'X';
            File.WriteAllBytes(original, other);
            var retry = await ImportAsync(options, _client);
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.Contains("\"status\":\"recovered\"", retry.Output);
            Assert.Equal(bytes, File.ReadAllBytes(target));
            Assert.Equal(2, Directory.GetFiles(options.RepositoryRoot!, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != Marker).ToArray().Length);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Protects an unresolved import from changed inputs, another writer, scope changes and corrupt state.
    /// </summary>
    [Fact]
    public async Task ManagedImportPreservesUnresolvedJournal()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var handler = new DropRegistration(false);
            using var http = new HttpClient(handler) { BaseAddress = _http.BaseAddress };
            Assert.Equal(1, (await ImportAsync(options, new SmurfsApiClient(http))).Exit);
            var root = options.RepositoryRoot!;
            var checkpoint = Path.Combine(root, ".smurfs", "import.json");
            var saved = File.ReadAllText(checkpoint);
            Directory.CreateDirectory(Path.Combine(options.Source, "Other"));
            Assert.Throws<InvalidDataException>(() =>
                new PhotoSourceSelection("Other").OpenJournal(root, options.Source, _sourceId, _http.BaseAddress!));
            Assert.Throws<InvalidDataException>(() =>
                new PhotoSourceSelection(recursive: true).OpenJournal(root, options.Source, _sourceId, _http.BaseAddress!));
            var storage = new LocalPhotoRepository(root, new Sha256PhotoChecksumCalculator());
            using (var owner = options.Selection.OpenJournal(root, options.Source, _sourceId, _http.BaseAddress!))
            {
                Assert.ThrowsAny<IOException>(() => storage.OpenJournal(options.Source, _sourceId, _http.BaseAddress!));
            }

            Assert.Throws<InvalidDataException>(() => options.Selection.OpenJournal(root, options.Source, Guid.NewGuid(), _http.BaseAddress!));
            Assert.Throws<InvalidDataException>(() => options.Selection.OpenJournal(root, options.Source, _sourceId, new Uri("https://example.invalid/")));
            var source = Path.Combine(options.Source, "Scan.tif");
            var target = Path.Combine(root, "Originals/2020/Scan.tif");
            var bytes = File.ReadAllBytes(source);
            File.WriteAllText(source, "changed");
            Assert.Equal(4, (await ImportAsync(options, _client)).Exit);
            File.WriteAllBytes(source, bytes);
            File.Delete(target);
            Assert.Equal(4, (await ImportAsync(options, _client)).Exit);
            Assert.False(File.Exists(target));
            Assert.Equal(saved, File.ReadAllText(checkpoint));
            File.WriteAllText(checkpoint, saved.Replace("Scan.tif", "Changed.tif"));
            Assert.Throws<InvalidDataException>(() => storage.OpenJournal(options.Source, _sourceId, _http.BaseAddress!));
            File.WriteAllText(checkpoint, "{");
            Assert.Equal(4, (await ImportAsync(options, _client)).Exit);
            Assert.Throws<InvalidDataException>(() => storage.OpenJournal(options.Source, _sourceId, _http.BaseAddress!));
            Assert.Equal("{", File.ReadAllText(checkpoint));
            Assert.Null(await _client.FindPhotoRegistrationAsync(Assert.Single(handler.Operations)));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Cancels immediately after publication and resumes the verified file without another copy.
    /// </summary>
    [Fact]
    public async Task ManagedImportRecoversCancellation()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var checksums = new Sha256PhotoChecksumCalculator();
            options.Recursive = true;
            var inventory = new PhotoInventory(new FileSystemPhotoInventorySource(options.Selection), new PhotoMetadataReader(), checksums);
            var storage = new LocalPhotoRepository(options.RepositoryRoot!, checksums);
            using var cancellation = new CancellationTokenSource();
            using (var journal = new InterruptCheckpoint(storage.OpenJournal(options.Source, _sourceId, _http.BaseAddress!), true, cancellation))
            {
                var import = new ManagedPhotoImport(inventory, storage, _client, journal);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    import.RunAsync(options.Source, _sourceId, _ => { }, (_, _) => { }, cancellation.Token));
                Assert.True(journal.Pending!.Published);
                Assert.Null(await _client.FindPhotoRegistrationAsync(journal.Pending.Command.OperationId));
            }

            var result = await ImportAsync(options, _client);
            Assert.True(result.Exit == 0, result.Error);
            Assert.Contains("\"copied\":0,\"registered\":1", result.Output);
            var original = Assert.Single(Directory.GetFiles(options.RepositoryRoot!, "*", SearchOption.AllDirectories).Where(file => Path.GetFileName(file) != Marker).ToArray());
            Assert.Equal(Convert.FromBase64String(PhotoInventoryTests.CameraFixture), File.ReadAllBytes(original));
            Assert.Equal(File.ReadAllBytes(original), File.ReadAllBytes(Path.Combine(options.Source, "Scan.tif")));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    private sealed class InterruptCheckpoint(IPhotoImportJournal inner, bool published,
        CancellationTokenSource? cancellation = null) : IPhotoImportJournal
    {
        /// <inheritdoc />
        public PendingPhotoImport? Pending => inner.Pending;

        /// <inheritdoc />
        public void Begin(int count) => inner.Begin(count);

        /// <inheritdoc />
        public void Advance() => inner.Advance();

        /// <inheritdoc />
        public void Finish() => inner.Finish();

        /// <inheritdoc />
        public void Save(PendingPhotoImport checkpoint)
        {
            inner.Save(checkpoint);
            if (published == checkpoint.Published)
            {
                if (cancellation == null)
                {
                    throw new IOException("Simulated interruption after checkpoint.");
                }

                cancellation.Cancel();
            }
        }

        /// <inheritdoc />
        public void Complete() => inner.Complete();

        /// <inheritdoc />
        public void Dispose() => inner.Dispose();
    }
}
