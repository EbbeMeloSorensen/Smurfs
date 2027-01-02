using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API;
using Smurfs.UI.Console.API.Verbs;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Restarts at durable boundaries, including a committed switch whose confirmation was never persisted.
    /// </summary>
    [Theory]
    [InlineData(RelocationStage.Prepared)]
    [InlineData(RelocationStage.Verified)]
    [InlineData(RelocationStage.Requested)]
    [InlineData(RelocationStage.Confirmed)]
    [InlineData(RelocationStage.Removing)]
    [InlineData(RelocationStage.Staged)]
    [InlineData(RelocationStage.Removed)]
    public async Task RecoversBatchRelocation(RelocationStage stop)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var root = lab.CreateSubdirectory("Repository");
            var original = await SeedRelocationAsync(root, "Dad's album");
            MarkRepository(root.FullName);
            await CorrectYearAsync(original, 1973);
            var selection = new RelocationSelection(null, "1975", "1973", "Photos/1975/Dad's album");
            var storage = new LocalPhotoRepository(root.FullName, new Sha256PhotoChecksumCalculator());
            var move = Assert.Single((await selection.ResolveAsync(_client, storage, null, default)).Moves);
            using (var journal = new RelocationJournal(root.FullName, _repository.Id, _http.BaseAddress!, selection))
            {
                journal.Begin(1);
                using var interruption = new CancellationTokenSource();
                await Assert.ThrowsAsync<OperationCanceledException>(() =>
                    new PhotoRelocation(_client, storage).ApplyAsync(move, stage =>
                    {
                        if (stage == RelocationStage.Confirmed && stop >= stage)
                        {
                            if (stop > stage)
                            {
                                journal.Save(move, RelocationStage.Removing);
                                if (stop >= RelocationStage.Staged)
                                {
                                    var id = RelocationJournal.Inspect(root.FullName, _repository.Id,
                                        _http.BaseAddress!, selection)!.Batch.Id;
                                    var path = Path.Combine(root.FullName, original.RelativePath);
                                    var temp = Path.Combine(Path.GetDirectoryName(path)!, $".smurfs-{id:N}-{original.AssetId:N}.tmp");
                                    File.Move(path, temp);
                                    journal.Save(move, RelocationStage.Staged);
                                    if (stop == RelocationStage.Removed)
                                    {
                                        File.Delete(temp);
                                        journal.Save(move, stop);
                                    }
                                }
                            }

                            interruption.Cancel();
                            interruption.Token.ThrowIfCancellationRequested();
                        }

                        journal.Save(move, stage);
                        if (stage == stop)
                        {
                            interruption.Cancel();
                            interruption.Token.ThrowIfCancellationRequested();
                        }
                    }, interruption.Token));
            }

            var checkpoint = Path.Combine(root.FullName, ".smurfs", "relocation.json");
            var saved = File.ReadAllText(checkpoint);
            var inspect = await RunConfiguredAsync(lab, "inspect-recovery", "--online", "--repository-root", root.FullName);
            Assert.True(inspect.Exit == 0, inspect.Error);
            Assert.Contains("--from-directory 'Photos/1975/Dad''s album'", inspect.Output);
            Assert.DoesNotContain("--apply", inspect.Output);
            Assert.Contains(stop >= RelocationStage.Confirmed ? "Placement committed" : "Placement uncommitted", inspect.Output);
            string[] args = ["relocate-photos", "--format", "json", "--repository-root", root.FullName, "--from-year", "1975",
                "--to-year", "1973", "--from-directory", selection.FromDirectory!];
            var preview = await RunConfiguredAsync(lab, args);
            Assert.True(preview.Exit == 0, preview.Error);
            Assert.Equal(saved, File.ReadAllText(checkpoint));
            Assert.Equal(4, (await RunConfiguredAsync(lab, "relocate-photos", "--repository-root", root.FullName, "--apply")).Exit);
            var apply = await RunConfiguredAsync(lab, [.. args, "--apply"]);
            Assert.True(apply.Exit == 0, apply.Error);
            Assert.Contains(stop == RelocationStage.Prepared ? "\"copied\":true" : "\"copied\":false", apply.Output);
            Assert.Equal(move.Destination, (await _client.GetPlacementAsync(original.AssetId)).RelativePath);
            Assert.False(File.Exists(Path.Combine(root.FullName, original.RelativePath)));
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root.FullName, ".smurfs")));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Blocks missing registered bytes and supersedes a prepared copy after a fresh year and folder edit.
    /// </summary>
    [Fact]
    public async Task ReplansBatchRelocationAfterCorrection()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var root = lab.CreateSubdirectory("Repository");
            var original = await SeedRelocationAsync(root);
            MarkRepository(root.FullName);
            await CorrectYearAsync(original, 1973);
            var active = await _client.GetPlacementAsync(original.AssetId);
            var storage = new LocalPhotoRepository(root.FullName, new Sha256PhotoChecksumCalculator());
            var selection = new RelocationSelection(original.AssetId, null, null, null);
            var move = Assert.Single((await selection.ResolveAsync(_client, storage, null, default)).Moves);
            using (var journal = new RelocationJournal(root.FullName, _repository.Id, _http.BaseAddress!, selection))
            {
                journal.Begin(1);
                journal.Save(move, RelocationStage.Prepared);
                storage.CopyOriginal(active, move.Destination);
                journal.Save(move, RelocationStage.Verified);
            }

            var source = Path.Combine(root.FullName, original.RelativePath);
            var surplus = Path.Combine(root.FullName, move.Destination);
            File.Delete(source);
            string[] args = ["relocate-photos", "--asset-id", original.AssetId.ToString(), "--repository-root", root.FullName, "--apply"];
            Assert.Equal(4, (await RunConfiguredAsync(lab, args)).Exit);
            File.Copy(surplus, source);
            using var response = await _http.PostAsJsonAsync($"api/photos/{original.PhotoId}/versions", new
            {
                expectedArchiveId = active.ArchiveId,
                filePath = original.RelativePath,
                original.FileHash,
                fileType = "TIFF",
                original.FileSize,
                dateTaken = new DateTime(1972, 1, 1),
                desiredSubfolder = "Italy"
            });
            response.EnsureSuccessStatusCode();
            var applied = await RunConfiguredAsync(lab, args);
            Assert.True(applied.Exit == 0, applied.Error);
            Assert.Contains("superseded", applied.Output);
            Assert.Equal("Photos/1972/Italy/Scan.tif", (await _client.GetPlacementAsync(original.AssetId)).RelativePath);
            Assert.False(File.Exists(source));
            Assert.Equal(File.ReadAllBytes(surplus), File.ReadAllBytes(Path.Combine(root.FullName, "Photos/1972/Italy/Scan.tif")));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Reserves distinct destinations across the batch and checks report publication on the real console.
    /// </summary>
    [Fact]
    public async Task ReservesBatchRelocationNames()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var root = lab.CreateSubdirectory("Repository");
            var first = await SeedRelocationAsync(root);
            MarkRepository(root.FullName);
            await CorrectYearAsync(first, 1973);
            var bytes = new byte[] { 1, 2, 3 };
            var file = Path.Combine(root.CreateSubdirectory("Photos/1976").FullName, "Scan.tif");
            File.WriteAllBytes(file, bytes);
            var second = await _client.RegisterPhotoAsync(new RegisterPhoto.Command
            {
                SourceId = _sourceId,
                OperationId = Guid.NewGuid(),
                FilePath = "Photos/1976/Scan.tif",
                FileHash = Convert.ToHexStringLower(SHA256.HashData(bytes)),
                FileType = "TIFF",
                FileSize = bytes.Length,
                OriginalRelativePath = "Other/Scan.tif",
                DateTaken = new DateTime(1976, 1, 1)
            });
            await CorrectYearAsync(await _client.GetPlacementAsync(second.PhotoAssetId), 1973);
            string[] args = ["relocate-photos", "--repository-root", root.FullName, "--to-year", "1973"];
            var report = Path.Combine(lab.FullName, "review.csv");
            var preview = await RunConfiguredAsync(lab, [.. args, "--format", "csv", "--output", report]);
            // The seeded 1973 asset has no active owner, so no target year can be established for it.
            Assert.Equal(1, preview.Exit);
            Assert.Contains("No unique active owner", File.ReadAllText(report));
            Assert.Contains("Scan_", File.ReadAllText(report));
            Assert.False(Directory.Exists(Path.Combine(root.FullName, ".smurfs")));
            Assert.Equal(2, (await RunConfiguredAsync(lab, [.. args, "--asset-id", first.AssetId.ToString()])).Exit);
            Assert.Equal(2, (await RunConfiguredAsync(lab, [.. args, "--from-directory", "../1975"])).Exit);
            Assert.Equal(2, (await RunConfiguredAsync(lab, "relocate-photo")).Exit);
            var applied = await RunConfiguredAsync(lab, [.. args, "--apply", "--format", "json"]);
            Assert.True(applied.Exit == 1, applied.Error + applied.Output);
            Assert.Contains("\"excluded\":1", applied.Output);
            Assert.Contains("\"relocated\":2", applied.Output);
            Assert.Equal(2, Directory.GetFiles(Path.Combine(root.FullName, "Photos/1973")).Length);
            Assert.False(File.Exists(file));
            Assert.False(Directory.Exists(Path.GetDirectoryName(file)));
            Assert.Contains(Directory.GetFiles(Path.Combine(root.FullName, "Photos/1973")),
                target => File.ReadAllBytes(target).SequenceEqual(bytes));
            var retry = await RunConfiguredAsync(lab, [.. args, "--apply", "--format", "json"]);
            Assert.Equal(1, retry.Exit);
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root.FullName, ".smurfs")));
            Assert.Contains("\"currentCount\":0", retry.Output);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Runs a real local batch with a deterministic catalog and cancels between confirmed assets.
    /// </summary>
    [Fact]
    public async Task RefreshesBatchRelocationCounts()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            MarkRepository(root.FullName);
            using var stop = new CancellationTokenSource();
            var catalog = new BatchCatalog(root, 450) { Stop = stop };
            var options = new RelocatePhotos { Apply = true, Format = "json", FromYear = "1975" };
            using var output = new StringWriter();
            using var error = new StringWriter();
            Task<int> Run(CancellationToken token) => PhotoInventoryCommand.RelocateAsync(root.FullName, _repository.Id,
                _http.BaseAddress!, options, catalog, output, error, token);

            Assert.Equal(3, await Run(stop.Token));
            Assert.Equal(275, catalog.Switches);
            var state = PhotoRecovery.Inspect(root.FullName).Relocation!;
            Assert.Equal(275, state.Batch.Confirmed);
            Assert.Null(state.Pending);
            catalog.Add(10);
            foreach (var item in catalog.Rows.Values.Where(row => row.RelativePath.StartsWith("Photos/1975/")).Take(5).ToArray())
            {
                catalog.Rows[item.AssetId] = item with { CaptureYear = 1975, ArchiveId = Guid.NewGuid() };
            }

            output.GetStringBuilder().Clear();
            options.Apply = false;
            Assert.Equal(0, await Run(default));
            var summary = JsonSerializer.Deserialize<JsonElement>(output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1]);
            Assert.Equal(450, summary.GetProperty("startingCount").GetInt32());
            Assert.Equal(275, summary.GetProperty("lastConfirmed").GetInt32());
            Assert.Equal(180, summary.GetProperty("currentCount").GetInt32());
            Assert.Equal(275, catalog.Switches);
            Assert.Equal(state, PhotoRecovery.Inspect(root.FullName).Relocation);
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>
    /// Isolates preflight exclusions while stopping the entire pass at an uncertain switch.
    /// </summary>
    [Fact]
    public async Task IsolatesBatchRelocationFailures()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            MarkRepository(root.FullName);
            var catalog = new BatchCatalog(root, 5);
            var assets = catalog.Rows.Values.OrderBy(item => item.AssetId).ToArray();
            File.Delete(Path.Combine(root.FullName, assets[0].RelativePath));
            File.WriteAllBytes(Path.Combine(root.FullName, assets[1].RelativePath), [1]);
            catalog.Ambiguous = assets[2].AssetId;
            var options = new RelocatePhotos { Apply = true, Format = "json" };
            using var output = new StringWriter();
            using var error = new StringWriter();
            Task<int> Run(long space) => PhotoInventoryCommand.RelocateAsync(root.FullName, _repository.Id,
                _http.BaseAddress!, options, catalog, output, error, capacity: _ => space);
            Assert.Equal(1, await Run(0));
            Assert.Equal(0, catalog.Switches);
            Assert.Null(PhotoRecovery.Inspect(root.FullName).Relocation);
            catalog.Fail = true;
            Assert.Equal(1, await Run(10000));
            Assert.Equal(1, catalog.Switches);
            Assert.NotNull(PhotoRecovery.Inspect(root.FullName).Relocation?.Pending);
            Assert.Contains("notStarted", output.ToString());
            var item = Path.Combine(root.FullName, ".smurfs", "relocation.json");
            var saved = File.ReadAllText(item);
            File.WriteAllText(item, "{");
            Assert.Equal(4, await Run(10000));
            Assert.Equal("{", File.ReadAllText(item));
            File.WriteAllText(item, saved);
            catalog.Fail = false;
            output.GetStringBuilder().Clear();
            Assert.Equal(1, await Run(10000));
            Assert.Contains("\"excluded\":3", output.ToString());
            Assert.Contains("\"relocated\":2", output.ToString());
            Assert.Contains("\"completed\":true", output.ToString());
            Assert.Null(PhotoRecovery.Inspect(root.FullName).Relocation);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class BatchCatalog : IPhotoRelocationCatalog
    {
        private readonly DirectoryInfo _root;

        internal BatchCatalog(DirectoryInfo root, int count)
        {
            _root = root;
            Add(count);
        }

        internal Dictionary<Guid, PhotoPlacement> Rows { get; } = [];

        internal CancellationTokenSource? Stop { get; init; }

        internal int Switches { get; private set; }

        internal Guid? Ambiguous { get; set; }

        internal bool Fail { get; set; }

        internal void Add(int count)
        {
            _root.CreateSubdirectory("Photos/1975");
            for (var index = 0; index < count; index++)
            {
                var id = Guid.NewGuid();
                var bytes = id.ToByteArray();
                var path = $"Photos/1975/{id}.gif";
                File.WriteAllBytes(Path.Combine(_root.FullName, path), bytes);
                Rows.Add(id, new(id, Guid.NewGuid(), Guid.NewGuid(), path, Convert.ToHexStringLower(SHA256.HashData(bytes)), bytes.Length, 1973));
            }
        }

        public Task<IReadOnlyList<PhotoIntegrityAsset>> GetPhotoManifestAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PhotoIntegrityAsset>>(Rows.Values.Select(row =>
                new PhotoIntegrityAsset(row.AssetId, row.RelativePath, row.FileSize, row.FileHash)).ToArray());

        public Task<PhotoPlacement> GetPlacementAsync(Guid assetId, CancellationToken cancellationToken = default) =>
            assetId == Ambiguous ? throw new HttpRequestException("Ambiguous", null, System.Net.HttpStatusCode.NotFound) : Task.FromResult(Rows[assetId]);

        public Task<PhotoAssetDto?> FindPhotoAssetByPathAsync(string relativePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<PhotoAssetDto?>(null);

        public Task SwitchPathAsync(SwitchPhotoPath command, CancellationToken cancellationToken = default)
        {
            Switches++;
            if (Fail)
            {
                throw new HttpRequestException("Lost switch request.");
            }

            var row = Rows[command.AssetId];
            Assert.Equal(row.ArchiveId, command.ArchiveId);
            Assert.Equal(row.RelativePath, command.ExpectedPath);
            Rows[command.AssetId] = row with { RelativePath = command.Destination };
            if (Switches == 275)
            {
                Stop?.Cancel();
            }

            return Task.CompletedTask;
        }
    }
}
