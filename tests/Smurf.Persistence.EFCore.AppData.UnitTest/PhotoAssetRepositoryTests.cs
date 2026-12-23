using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises managed assets and provenance through separate sessions on migrated SQLite storage.
/// </summary>
public sealed class PhotoAssetRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection = new("Data Source=:memory:;Foreign Keys=True");

    private readonly CancellationToken _ct = CancellationToken.None;

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var context = Context();
        await context.Database.MigrateAsync();
    }

    /// <inheritdoc />
    public Task DisposeAsync() => _connection.DisposeAsync().AsTask();

    /// <summary>
    /// Commits the asset, its initial occurrence and the photo together and reuses a detached asset later.
    /// </summary>
    [Fact]
    public async Task StagesRegistrationAndReusesStoredAsset()
    {
        var asset = Asset('a');
        var first = Source(asset, "Album/Family.tif");
        var version = Version(asset);
        await using (var unit = Session())
        {
            await unit.PhotoAssets.AddAsync(asset);
            await unit.PhotoAssets.AddSourceAsync(first);
            await unit.Photos.AddAsync(version);
            Assert.Null(await unit.PhotoAssets.FindByIdAsync(asset.Id, _ct));
            await unit.CompleteAsync();
        }

        await using (var unit = Session())
        {
            var stored = await unit.PhotoAssets.FindByHashAsync(asset.FileHash.ToUpperInvariant(), _ct);
            Assert.NotNull(stored);
            Assert.Equal(asset.Id, stored.Id);
            var found = await unit.PhotoAssets.FindSourceAsync(first.SourceId, @"Album\Family.tif", asset.Id, _ct);
            Assert.Equal(first.Id, found?.Id);
            Assert.Equal(asset.Id, found?.PhotoAsset.Id);
            Assert.Null(await unit.PhotoAssets.FindSourceAsync(first.SourceId, "album/Family.tif", asset.Id, _ct));
            Assert.Null(await unit.PhotoAssets.FindSourceAsync(Guid.NewGuid(), first.OriginalRelativePath, asset.Id, _ct));
            await unit.PhotoAssets.AddSourceAsync(Source(stored, "Other/Copy.tif"));
            await unit.Photos.AddAsync(Version(stored));
            await unit.CompleteAsync();
        }

        await using var verify = Session();
        var read = await verify.Photos.FindLatestVersionAsync(version.PhotoId, _ct);
        Assert.Equal(asset.Id, read?.PhotoAsset?.Id);
        var sources = await verify.PhotoAssets.GetSourcesAsync(asset.Id, _ct);
        Assert.Equal(["Album/Family.tif", "Other/Copy.tif"], sources.Select(row => row.OriginalRelativePath));
        Assert.All(sources, row => Assert.Equal(asset.Id, row.PhotoAsset.Id));
        Assert.Empty(await verify.PhotoAssets.GetSourcesAsync(Guid.NewGuid(), _ct));
    }

    /// <summary>
    /// Matches distinct full digests across batches and omits unknown hashes.
    /// </summary>
    [Fact]
    public async Task BatchLookupSkipsMissingAndRepeatedHashes()
    {
        await using var unit = Session();
        var first = Asset('a');
        var last = Asset('b');
        await unit.PhotoAssets.AddAsync(first);
        await unit.PhotoAssets.AddAsync(last);
        await unit.CompleteAsync();
        var hashes = Enumerable.Range(0, 510).Select(i => i.ToString("x64"))
            .Prepend(first.FileHash).Append(first.FileHash.ToUpperInvariant()).Append(last.FileHash);
        var matches = await unit.PhotoAssets.FindByHashesAsync(hashes, _ct);
        Assert.Equal(2, matches.Count);
        Assert.Equal(first.Id, matches[first.FileHash.ToUpperInvariant()].Id);
        Assert.Equal(last.Id, matches[last.FileHash].Id);
        Assert.Empty(await unit.PhotoAssets.FindByHashesAsync([], _ct));
        Assert.Null(await unit.PhotoAssets.FindByHashAsync(new string('f', 64), _ct));
        await Assert.ThrowsAsync<ArgumentException>(() => unit.PhotoAssets.FindByHashesAsync(["invalid"], _ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            unit.PhotoAssets.FindByHashesAsync([], new CancellationToken(true)));
    }

    /// <summary>
    /// Competing registrations and repeated occurrences fail the entire staged write.
    /// </summary>
    [Fact]
    public async Task ConflictsRollBackStagedRegistrations()
    {
        var asset = Asset('a');
        var first = Source(asset, "Album/Scan.tif");
        await using (var unit = Session())
        {
            await unit.PhotoAssets.AddAsync(asset);
            await unit.PhotoAssets.AddSourceAsync(first);
            await unit.CompleteAsync();
        }

        var other = Asset('b');
        var version = Version(other);
        await using (var unit = Session())
        {
            await unit.PhotoAssets.AddAsync(other);
            await unit.Photos.AddAsync(version);
            await unit.PhotoAssets.AddSourceAsync(Source(asset, @"Album\Scan.tif", first.SourceId));
            await Assert.ThrowsAsync<DbUpdateException>(() => unit.CompleteAsync());
        }

        await using (var unit = Session())
        {
            await unit.PhotoAssets.AddAsync(Asset('a', "Originals/2025/renamed.tif"));
            await Assert.ThrowsAsync<DbUpdateException>(() => unit.CompleteAsync());
        }

        await using var verify = Session();
        Assert.Null(await verify.PhotoAssets.FindByIdAsync(other.Id, _ct));
        Assert.Null(await verify.Photos.FindLatestVersionAsync(version.PhotoId, _ct));
        Assert.Single(await verify.PhotoAssets.GetSourcesAsync(asset.Id, _ct));
    }

    /// <summary>
    /// Checks exact old path, destination uniqueness, normalized lookups and isolation from staged additions.
    /// </summary>
    [Fact]
    public async Task RelocationChecksExpectedPathAndDoesNotCommitStagedWrites()
    {
        var asset = Asset('a');
        var occupied = Asset('b');
        var pending = Asset('c');
        await using (var unit = Session())
        {
            await unit.PhotoAssets.AddAsync(asset);
            await unit.PhotoAssets.AddAsync(occupied);
            await unit.CompleteAsync();
        }

        const string moved = "Originals/1973/Family.tif";
        await using (var unit = Session())
        {
            var repo = unit.PhotoAssets;
            await repo.AddAsync(pending);
            Assert.False(await repo.TryUpdateRelativePathAsync(Guid.NewGuid(), asset.RelativePath, moved, _ct));
            Assert.False(await repo.TryUpdateRelativePathAsync(asset.Id, asset.RelativePath,
                occupied.RelativePath.ToUpperInvariant(), _ct));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                repo.TryUpdateRelativePathAsync(asset.Id, asset.RelativePath, "../outside", _ct));
            Assert.True(await repo.TryUpdateRelativePathAsync(asset.Id, asset.RelativePath, moved, _ct));
            Assert.False(await repo.TryUpdateRelativePathAsync(asset.Id, asset.RelativePath, "stale.tif", _ct));
        }

        await using var verify = Session();
        Assert.Null(await verify.PhotoAssets.FindByIdAsync(pending.Id, _ct));
        Assert.Null(await verify.PhotoAssets.FindByRelativePathAsync(asset.RelativePath, _ct));
        var stored = await verify.PhotoAssets.FindByRelativePathAsync(@"originals\1973\FAMILY.TIF", _ct);
        Assert.Equal(asset.Id, stored?.Id);
        Assert.Equal(moved, stored?.RelativePath);
        Assert.Equal(asset.FileHash, stored?.FileHash);
        Assert.True(await verify.PhotoAssets.TryUpdateRelativePathAsync(asset.Id, moved, asset.RelativePath, _ct));
    }

    private SqliteDataContext Context() =>
        new(new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(_connection).Options);

    private IUnitOfWork Session() => new UnitOfWork(Context());

    private static PhotoAsset Asset(char digit, string? path = null) => new()
    {
        CreatedAt = Start,
        RelativePath = path ?? $"Originals/2025/{digit}.tif",
        FileHash = new string(digit, 64),
        FileSize = 100,
        FileType = "TIFF"
    };

    private static PhotoImportSource Source(PhotoAsset asset, string path, Guid? collection = null) => new(asset)
    {
        SourceId = collection ?? Guid.NewGuid(),
        OriginalFileName = path.Replace('\\', '/').Split('/')[^1],
        OriginalRelativePath = path,
        ImportedAt = Start
    };

    private static PhotoVersion Version(PhotoAsset asset) => new(new Photo { CreatedAt = Start }, asset)
    {
        RecordedAt = Start,
        FilePath = asset.RelativePath
    };
}
