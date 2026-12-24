using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies asset and provenance mappings against migrated storage.
/// </summary>
public sealed class PhotoAssetPersistenceTests
{
    private static readonly DateTimeOffset Start = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static PhotoAsset Asset(string path, char digest) => new()
    {
        CreatedAt = Start,
        RelativePath = path,
        FileHash = new string(digest, 64),
        FileSize = 5_000_000_000,
        FileType = "TIFF",
        Width = 640,
        Height = 480
    };

    private static PhotoImportSource Source(PhotoAsset asset, Guid collection, string path) => new(asset)
    {
        SourceId = collection,
        OriginalRelativePath = path,
        OriginalFileName = path.Replace('\\', '/').Split('/')[^1],
        ImportedAt = Start,
        ExtractedMetadata = """{"format":"TIFF"}"""
    };

    /// <summary>
    /// Upgrades a path-only registration, then reloads two linked versions and multiple source occurrences.
    /// </summary>
    [Fact]
    public async Task UpgradePreservesRegistrationsAndStoresSharedAssets()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        await context.GetService<IMigrator>().MigrateAsync("20261219182719_AddPhotos");
        var oldId = Guid.NewGuid();
        var archiveId = Guid.NewGuid();
        var end = DateTimeOffset.MaxValue;
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "Photos" ("Id", "CreatedAt") VALUES ({oldId}, {Start})""");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "PhotoVersions" ("ArchiveId", "PhotoId", "RecordedAt", "SupersededAt", "FilePath")
            VALUES ({archiveId}, {oldId}, {Start}, {end}, 'legacy.jpg')
            """);
        await context.Database.MigrateAsync();
        var legacy = await context.PhotoVersions.AsNoTracking().SingleAsync();
        Assert.Equal(archiveId, legacy.ArchiveId);
        Assert.Equal("legacy.jpg", legacy.FilePath);
        Assert.Null(legacy.PhotoAssetId);

        var asset = Asset("Originals/2025/Scan.tif", 'a');
        var collection = Guid.NewGuid();
        var photo = new Photo { CreatedAt = Start };
        var changed = Start.AddDays(1);
        context.PhotoVersions.AddRange(
            new PhotoVersion(photo, Guid.NewGuid(), changed, asset) { RecordedAt = Start, FilePath = "old.tif" },
            new PhotoVersion(photo, asset) { RecordedAt = changed, FilePath = asset.RelativePath });
        var first = Source(asset, collection, "Album/Scan.tif");
        context.PhotoImportSources.AddRange(first, Source(asset, collection, "Album/scan.tif"));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var saved = await context.PhotoAssets.SingleAsync();
        Assert.Equal(asset.Id, saved.Id);
        Assert.Equal(asset.FileSize, saved.FileSize);
        Assert.Null(saved.CameraMake);
        var versions = await context.PhotoVersions.Include(row => row.PhotoAsset).Where(row => row.PhotoId == photo.Id).ToArrayAsync();
        Assert.Equal(2, versions.Length);
        Assert.All(versions, row => Assert.Same(saved, row.PhotoAsset));
        var sources = await context.PhotoImportSources.Include(row => row.PhotoAsset).ToArrayAsync();
        Assert.Equal(2, sources.Length);
        Assert.All(sources, row => Assert.Same(saved, row.PhotoAsset));
        Assert.Equal(first.ExtractedMetadata, sources.Single(row => row.Id == first.Id).ExtractedMetadata);

        await Assert.ThrowsAsync<SqliteException>(() => context.PhotoAssets.ExecuteDeleteAsync());
        await context.PhotoImportSources.ExecuteDeleteAsync();
        await Assert.ThrowsAsync<SqliteException>(() => context.PhotoAssets.ExecuteDeleteAsync());

        context.ChangeTracker.Clear();
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261219182719_AddPhotos");
        await context.Database.MigrateAsync();
        var upgraded = await context.PhotoVersions.ToArrayAsync();
        Assert.Equal(3, upgraded.Length);
        Assert.All(upgraded, version => Assert.Null(version.PhotoAssetId));
        Assert.Empty(await context.PhotoAssets.ToArrayAsync());
    }

    /// <summary>
    /// Enforces distinct hashes, case-insensitive managed paths and source occurrences across separator styles.
    /// </summary>
    [Fact]
    public async Task UniqueKeysProtectAssetsAndProvenance()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        await context.Database.MigrateAsync();
        var asset = Asset("Originals/2025/Scan.tif", 'a');
        var collection = Guid.NewGuid();
        context.PhotoImportSources.Add(Source(asset, collection, "Album/Scan.tif"));
        context.SaveChanges();

        context.PhotoAssets.Add(Asset("Originals/2025/Other.tif", 'A'));
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();
        context.PhotoAssets.Add(Asset(@"originals\2025\scan.TIF", 'b'));
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();

        var saved = await context.PhotoAssets.SingleAsync();
        context.PhotoImportSources.Add(Source(saved, collection, @"Album\Scan.tif"));
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();

        context.PhotoImportSources.Add(Source(await context.PhotoAssets.SingleAsync(), Guid.NewGuid(), "Album/Scan.tif"));
        context.PhotoImportSources.Add(Source(Asset("Originals/2025/Other.tif", 'b'), collection, "Album/Scan.tif"));
        await context.SaveChangesAsync();
        Assert.Equal(3, await context.PhotoImportSources.CountAsync());
        await Assert.ThrowsAsync<SqliteException>(() => context.PhotoAssets.ExecuteDeleteAsync());
    }

    /// <summary>
    /// Rejects absolute paths and traversal before persisting a managed file or source occurrence.
    /// </summary>
    [Fact]
    public async Task PathsMustRemainRelative()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        await context.Database.MigrateAsync();
        context.PhotoAssets.Add(Asset(@"C:\Originals\Scan.tif", 'a'));
        Assert.Throws<ArgumentException>(() => context.SaveChanges());
        context.ChangeTracker.Clear();
        context.PhotoImportSources.Add(Source(Asset("Originals/Scan.tif", 'a'), Guid.NewGuid(), "../Scan.tif"));
        await Assert.ThrowsAsync<ArgumentException>(() => context.SaveChangesAsync());
        Assert.False(await context.PhotoAssets.AnyAsync());
    }

    /// <summary>
    /// Checks that adding or removing operational receipts leaves existing managed originals intact.
    /// </summary>
    [Fact]
    public async Task ReceiptMigrationPreservesExistingAssets()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("AddPhotoAssets");
        var asset = Asset("Originals/Scan.tif", 'e');
        context.PhotoImportSources.Add(Source(asset, Guid.NewGuid(), "Scan.tif"));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        await context.Database.MigrateAsync();
        await migrator.MigrateAsync("AddPhotoAssets");
        await context.Database.MigrateAsync();
        Assert.Equal(asset.Id, (await context.PhotoAssets.SingleAsync()).Id);
        Assert.Equal(asset.Id, (await context.PhotoImportSources.SingleAsync()).PhotoAssetId);
    }

    /// <summary>
    /// Checks that adopting an old collection and rolling back only drops its display name.
    /// </summary>
    [Fact]
    public async Task PhotoCollectionsMigrationPreservesOccurrences()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("AddPhotoRegistrationReceipts");
        var id = Guid.NewGuid();
        var source = Source(Asset("Originals/1973/Scan.tif", 'e'), id, "Scan.tif");
        context.PhotoImportSources.Add(source);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        await context.Database.MigrateAsync();
        context.Add(new PhotoSourceCollection(id, "Inbox", "INBOX"));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        context.Add(new PhotoSourceCollection(Guid.NewGuid(), "inbox", "INBOX"));
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        context.ChangeTracker.Clear();
        await migrator.MigrateAsync("AddPhotoRegistrationReceipts");
        var preserved = await context.PhotoImportSources.SingleAsync();
        Assert.Equal(id, preserved.SourceId);
        Assert.Equal(source.Id, preserved.Id);
        await context.Database.MigrateAsync();
        Assert.Empty(await context.Set<PhotoSourceCollection>().ToListAsync());
    }

    /// <summary>
    /// Checks the PostgreSQL upgrade and rollback scripts without connecting to a deployed catalog.
    /// </summary>
    [Fact]
    public void PostgresMigrationAddsAndRemovesAssetStorage()
    {
        using var context = new PostgresDataContextFactory().CreateDbContext([]);
        var migrator = context.GetService<IMigrator>();
        var collections = migrator.GenerateScript("AddPhotoRegistrationReceipts", "AddPhotoSourceCollections");
        Assert.Contains("CREATE TABLE \"PhotoSourceCollections\"", collections);
        Assert.Contains("CREATE UNIQUE INDEX \"IX_PhotoSourceCollections_NormalizedName\"", collections);
        Assert.Contains("DROP TABLE \"PhotoSourceCollections\"",
            migrator.GenerateScript("AddPhotoSourceCollections", "AddPhotoRegistrationReceipts"));
        var receipts = migrator.GenerateScript("AddPhotoAssets", "AddPhotoRegistrationReceipts");
        Assert.Contains("CREATE TABLE \"PhotoRegistrationReceipts\"", receipts);
        Assert.Contains("ON DELETE CASCADE", receipts);
        Assert.Contains("DROP TABLE \"PhotoRegistrationReceipts\"",
            migrator.GenerateScript("AddPhotoRegistrationReceipts", "AddPhotoAssets"));
        var up = migrator.GenerateScript("AddPhotos", "AddPhotoAssets");
        Assert.Contains("CREATE TABLE \"PhotoAssets\"", up);
        Assert.Contains("CREATE TABLE \"PhotoImportSources\"", up);
        Assert.Contains("ADD \"PhotoAssetId\" uuid", up);
        Assert.Contains("CREATE UNIQUE INDEX \"IX_PhotoImportSources_Source_Path_Asset\"", up);
        Assert.Contains("ON DELETE RESTRICT", up);
        var down = migrator.GenerateScript("AddPhotoAssets", "AddPhotos");
        Assert.Contains("DROP TABLE \"PhotoImportSources\"", down);
        Assert.Contains("DROP TABLE \"PhotoAssets\"", down);
        Assert.Contains("DROP COLUMN \"PhotoAssetId\"", down);
    }
}
