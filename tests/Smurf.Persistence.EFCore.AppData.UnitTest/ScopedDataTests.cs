using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies native data tools across independent and combined scopes.
/// </summary>
public sealed class ScopedDataTests
{
    /// <summary>
    /// Checks round trips, scope isolation and rollback when the place write fails.
    /// </summary>
    [Fact]
    public async Task IsolatesScopesAndRestoresHistoryAtomically()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var clear = new ClearEncyclopedia.Handler(factory);
        var restore = new ImportEncyclopedia.Handler(factory);
        var reads = new PersonReadService(context);
        var check = new CheckEncyclopedia.Handler(reads);
        var now = DateTimeOffset.UtcNow;
        var start = now.AddDays(-2);
        var term = new Term { CreatedAt = start };
        context.TermVersions.AddRange(
            new TermVersion(term, Guid.NewGuid(), now)
            {
                RecordedAt = start,
                Name = "Old",
                Category = "History",
                Source = "Archive"
            },
            new TermVersion(term)
            {
                RecordedAt = now,
                Name = "New",
                Description = "Changed",
                Category = "Reference",
                Source = "Library\nSecond edition"
            },
            new TermVersion(new Term(Guid.NewGuid(), now) { CreatedAt = start }) { RecordedAt = start, Name = "Deleted" });
        var place = new Place { CreatedAt = start };
        context.PlaceVersions.AddRange(
            new PlaceVersion(place, Guid.NewGuid(), now) { RecordedAt = start, Name = "Oslo", Latitude = 0 },
            new PlaceVersion(place) { RecordedAt = now, Name = "Oslo", Latitude = 59.91, Longitude = 10.75 },
            new PlaceVersion(new Place(Guid.NewGuid(), now) { CreatedAt = start }) { RecordedAt = start, Name = "Deleted" });
        context.PersonVersions.Add(new PersonVersion(new Person { CreatedAt = start })
        {
            RecordedAt = start,
            FirstName = "Ada",
            ValidFrom = new DateOnly(2000, 1, 1)
        });
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var strict = new JsonSerializerOptions(JsonSerializerOptions.Web)
        {
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        };
        foreach (var dataScope in Enum.GetValues<DataScope>())
        {
            var export = await reads.ExportAsync(ct, dataScope);
            var json = JsonSerializer.SerializeToElement(export, JsonSerializerOptions.Web);
            Assert.Equal(10, json.GetProperty("formatVersion").GetInt32());
            Assert.Equal(dataScope.ToString(), json.GetProperty("scope").GetString());
            var expected = new List<string> { "formatVersion", "scope" };
            if (dataScope is DataScope.People or DataScope.Entire)
            {
                expected.AddRange(["people", "personVersions", "personRelations", "personRelationVersions"]);
            }

            if (dataScope is DataScope.Glossary or DataScope.Entire)
            {
                expected.AddRange(["terms", "termVersions", "termRelations", "termRelationVersions"]);
            }

            if (dataScope is DataScope.Places or DataScope.Entire)
            {
                expected.AddRange(["places", "placeVersions"]);
            }

            if (dataScope is DataScope.Photos or DataScope.Entire)
            {
                expected.AddRange(["photos", "photoVersions", "photoAssets", "photoImportSources",
                    "photoSourceCollections", "unnamedPhotoSourceIds", "photoRegistrationReceipts", "photoBulkReceipts"]);
            }

            Assert.Equal(expected.Order(), json.EnumerateObject().Select(property => property.Name).Order());

            var input = json.Deserialize<EncyclopediaExport>(strict)!;
            Assert.Empty((await restore.Handle(new(input, true, dataScope), ct)).Issues);
            Assert.NotEmpty((await restore.Handle(new(input with { Scope = null }, true, dataScope), ct)).Issues);
            Assert.NotEmpty((await restore.Handle(new(input with { FormatVersion = 11 }, true, dataScope), ct)).Issues);

            Assert.Empty((await restore.Handle(new(input with { FormatVersion = 9, PhotoBulkReceipts = null }, true, dataScope), ct)).Issues);
            input = input with { PhotoSourceCollections = null, UnnamedPhotoSourceIds = null, PhotoRegistrationReceipts = null, PhotoBulkReceipts = null };
            Assert.Empty((await restore.Handle(new(input with { FormatVersion = 7 }, true, dataScope), ct)).Issues);
            var six = input with { FormatVersion = 6, PhotoAssets = null, PhotoImportSources = null };
            var sixPreview = await restore.Handle(new(six, true, dataScope), ct);
            Assert.Empty(sixPreview.Issues);
            Assert.Equal(dataScope is DataScope.Photos or DataScope.Entire, sixPreview.MissingPhotoAssets);
            var older = dataScope switch
            {
                DataScope.People => input with { FormatVersion = 1, Scope = null },
                DataScope.Glossary => input with { FormatVersion = 2, TermRelations = null, TermRelationVersions = null },
                DataScope.Places => input with { FormatVersion = 3 },
                _ => input with { FormatVersion = 5, PhotoAssets = null, PhotoImportSources = null }
            };
            var oldJson = JsonSerializer.SerializeToElement(older, JsonSerializerOptions.Web);
            var original = oldJson.Deserialize<EncyclopediaExport>(strict)!;
            Assert.Empty((await restore.Handle(new(original, true, dataScope), ct)).Issues);
            if (dataScope == DataScope.Glossary)
            {
                Assert.Empty((await restore.Handle(new(input with { FormatVersion = 4 }, true, dataScope), ct)).Issues);
                Assert.NotEmpty((await restore.Handle(new(input with { TermRelations = null }, true, dataScope), ct)).Issues);
            }

            if (dataScope is DataScope.Glossary or DataScope.Places or DataScope.Photos)
            {
                var padded = older with { People = [], PersonVersions = [], PersonRelations = [], PersonRelationVersions = [] };
                Assert.Empty((await restore.Handle(new(padded, true, dataScope), ct)).Issues);
                Assert.NotEmpty((await restore.Handle(new(input with { People = [] }, true, dataScope), ct)).Issues);
            }
        }

        var people = await reads.ExportAsync(ct);

        async Task<EncyclopediaExport> ReadBackup(DataScope dataScope)
        {
            var json = JsonSerializer.Serialize(await reads.ExportAsync(ct, dataScope), JsonSerializerOptions.Web);
            using var document = JsonDocument.Parse(json);
            var rows = document.RootElement.GetProperty("termVersions").EnumerateArray();
            var deleted = rows.Single(row => row.GetProperty("name").GetString() == "Deleted");
            Assert.False(deleted.TryGetProperty("category", out _));
            Assert.False(deleted.TryGetProperty("source", out _));
            var backup = JsonSerializer.Deserialize<EncyclopediaExport>(json, JsonSerializerOptions.Web);
            Assert.NotNull(backup);
            Assert.NotNull(backup.TermVersions);
            var original = backup.TermVersions.Single(row => row.Name == "Old");
            Assert.Equal("History", original.Category);
            Assert.Equal("Archive", original.Source);
            var current = backup.TermVersions.Single(row => row.Name == "New");
            Assert.Equal("Reference", current.Category);
            Assert.Equal("Library\nSecond edition", current.Source);
            return backup;
        }

        var glossary = await ReadBackup(DataScope.Glossary);
        var all = await ReadBackup(DataScope.Entire);
        var places = await reads.ExportAsync(ct, DataScope.Places);
        Assert.Equal(10, places.FormatVersion);
        Assert.Equal(10, all.FormatVersion);
        Assert.Null(people.Places);
        Assert.Null(glossary.Places);
        Assert.Null(places.Terms);
        Assert.Null(places.People);
        Assert.Equal(2, places.Places?.Count);
        Assert.Equal(3, places.PlaceVersions?.Count);
        Assert.Null(people.Terms);
        Assert.Null(glossary.People);
        Assert.Equal(2, glossary.Terms?.Count);
        Assert.Equal(3, all.TermVersions?.Count);
        Assert.NotNull(all.People);
        Assert.Single(all.People);
        var report = await check.Handle(new(DataScope.Entire), ct);
        Assert.Equal(1, report.Places);
        Assert.Equal(1, report.PlaceVersions);
        Assert.Equal(0, (await check.Handle(new(DataScope.Glossary), ct)).Places);
        Assert.Equal(1, report.Terms);
        Assert.Equal(1, report.TermVersions);
        Assert.Equal(1, report.People);
        Assert.Equal(0, (await check.Handle(new(DataScope.Glossary), ct)).People);
        Assert.Equal(0, (await check.Handle(new(), ct)).Terms);
        Assert.NotEmpty((await restore.Handle(new(all, true, DataScope.Glossary), ct)).Issues);
        Assert.NotEmpty((await restore.Handle(new(people, true, DataScope.Entire), ct)).Issues);
        Assert.NotEmpty((await restore.Handle(new(glossary, false), ct)).Issues);
        var invalid = glossary with { TermVersions = [] };
        Assert.NotEmpty((await restore.Handle(new(invalid, true, DataScope.Glossary), ct)).Issues);

        Assert.NotNull(glossary.TermVersions);
        var broken = glossary.TermVersions.ToArray();
        broken[0] = broken[0] with { Name = " ", TermId = Guid.NewGuid() };
        var rejected = await restore.Handle(new(glossary with { TermVersions = broken }, true, DataScope.Glossary), ct);
        Assert.Contains(rejected.Issues, issue => issue.Collection == "termVersions" && issue.Row == 1);

        var legacy = all with
        {
            FormatVersion = 2,
            PhotoSourceCollections = null,
            UnnamedPhotoSourceIds = null,
            PhotoRegistrationReceipts = null,
            PhotoBulkReceipts = null,
            Places = null,
            PlaceVersions = null,
            TermRelations = null,
            TermRelationVersions = null,
            Photos = null,
            PhotoVersions = null,
            PhotoAssets = null,
            PhotoImportSources = null
        };
        Assert.True((await restore.Handle(new(legacy, true, DataScope.Entire), ct)).LegacyEntire);
        Assert.NotEmpty((await restore.Handle(new(all with { Places = null }, true, DataScope.Entire), ct)).Issues);
        Assert.NotEmpty((await restore.Handle(new(places, true, DataScope.Entire), ct)).Issues);
        Assert.NotEmpty((await restore.Handle(new(all, true, DataScope.Places), ct)).Issues);
        Assert.NotNull(places.PlaceVersions);
        var badPlaces = places.PlaceVersions.ToArray();
        badPlaces[0] = badPlaces[0] with { Latitude = 91, PlaceId = Guid.NewGuid() };
        var bad = await restore.Handle(new(places with { PlaceVersions = badPlaces }, false, DataScope.Places), ct);
        Assert.Contains(bad.Issues, issue => issue.Collection == "placeVersions" && issue.Row == 1 &&
            issue.Message.Contains("Latitude"));
        Assert.NotEmpty((await restore.Handle(new(places with { PlaceVersions = [] }, true, DataScope.Places), ct)).Issues);
        await context.PlaceVersions.Where(v => v.PlaceId == place.Id && v.RecordedAt == now)
            .ExecuteUpdateAsync(set => set.SetProperty(v => v.Longitude, 200d), ct);
        var checkedPlaces = await check.Handle(new(DataScope.Places), ct);
        Assert.Equal(0, checkedPlaces.People);
        Assert.Equal(0, checkedPlaces.Terms);
        Assert.Equal(place.Id, Assert.Single(checkedPlaces.Findings).PlaceId);
        Assert.True((await restore.Handle(new(places, false, DataScope.Places), ct)).TargetNotEmpty);
        var cleared = await clear.Handle(new(DataScope.Places), ct);
        Assert.Equal(2, cleared.Places);
        Assert.Equal(3, cleared.PlaceVersions);
        Assert.Equal(3, await context.TermVersions.CountAsync(ct));
        Assert.Single(await context.People.ToArrayAsync(ct));
        Assert.False((await restore.Handle(new(places, true, DataScope.Places), ct)).TargetNotEmpty);
        Assert.False(await context.Places.AnyAsync(ct));
        Assert.True((await restore.Handle(new(places, false, DataScope.Places), ct)).Restored);
        Assert.Equal(JsonSerializer.Serialize(places), JsonSerializer.Serialize(await reads.ExportAsync(ct, DataScope.Places)));

        await clear.Handle(new(DataScope.Glossary), ct);
        Assert.Single(await context.People.ToArrayAsync(ct));
        Assert.False(await context.Terms.AnyAsync(ct));
        Assert.True((await restore.Handle(new(all, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).TargetNotEmpty);
        Assert.False((await restore.Handle(new(glossary, true, DataScope.Glossary), ct)).TargetNotEmpty);
        Assert.False(await context.Terms.AnyAsync(ct));
        Assert.True((await restore.Handle(new(glossary, false, DataScope.Glossary), ct)).Restored);
        Assert.Equal(JsonSerializer.Serialize(glossary),
            JsonSerializer.Serialize(await reads.ExportAsync(ct, DataScope.Glossary)));
        Assert.True((await restore.Handle(new(glossary, false, DataScope.Glossary), ct)).TargetNotEmpty);
        await clear.Handle(new(), ct);
        Assert.Equal(3, await context.TermVersions.CountAsync(ct));
        Assert.True((await restore.Handle(new(people, false), ct)).Restored);

        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER FailClear BEFORE DELETE ON Places BEGIN SELECT RAISE(ABORT, 'stop'); END;", ct);
        await Assert.ThrowsAsync<SqliteException>(() => clear.Handle(new(DataScope.Entire), ct));
        Assert.Single(await context.People.ToArrayAsync(ct));
        Assert.Equal(3, await context.TermVersions.CountAsync(ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER FailClear", ct);
        var removed = await clear.Handle(new(DataScope.Entire), ct);
        Assert.Equal(2, removed.Places);
        Assert.Equal(3, removed.PlaceVersions);
        Assert.Equal(2, removed.Terms);
        Assert.Equal(1, removed.People);
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER FailRestore BEFORE INSERT ON PlaceVersions BEGIN SELECT RAISE(ABORT, 'stop'); END;", ct);
        await Assert.ThrowsAsync<DbUpdateException>(() => restore.Handle(new(all, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct));
        Assert.False(await context.People.AnyAsync(ct));
        Assert.False(await context.Terms.AnyAsync(ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER FailRestore", ct);
        Assert.True((await restore.Handle(new(places, false, DataScope.Places), ct)).Restored);
        Assert.True((await restore.Handle(new(all, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).TargetNotEmpty);
        Assert.True((await restore.Handle(new(legacy, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).TargetNotEmpty);
        await clear.Handle(new(DataScope.Places), ct);
        Assert.True((await restore.Handle(new(legacy, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Restored);
        Assert.False(await context.Places.AnyAsync(ct));
        await clear.Handle(new(DataScope.Entire), ct);
        Assert.True((await restore.Handle(new(all, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Restored);
        Assert.Equal(JsonSerializer.Serialize(all), JsonSerializer.Serialize(await reads.ExportAsync(ct, DataScope.Entire)));
    }

    /// <summary>
    /// Verifies current and format 7 links, unreferenced assets, provenance, validation and atomic recovery.
    /// </summary>
    [Theory]
    [InlineData(DataScope.Photos)]
    [InlineData(DataScope.Entire)]
    public async Task RoundTripsManagedOriginals(DataScope selection)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var clear = new ClearEncyclopedia.Handler(factory);
        var restore = new ImportEncyclopedia.Handler(factory);
        var reads = new PersonReadService(context);
        var now = DateTimeOffset.UtcNow;
        var start = now.AddDays(-1);
        var asset = new PhotoAsset
        {
            CreatedAt = start,
            RelativePath = "Photos/1973/Scan.jpg",
            FileHash = new string('a', 64),
            FileType = "JPEG",
            FileSize = 5000000000L,
            Width = 900,
            Height = 600,
            Orientation = 6,
            CameraMake = "Maker",
            CameraModel = "Model"
        };
        context.PhotoAssets.Add(new PhotoAsset
        {
            CreatedAt = now,
            RelativePath = "Photos/1973/Other.jpg",
            FileHash = new string('b', 64),
            FileType = "JPEG",
            FileSize = 10
        });
        await context.SaveChangesAsync(ct);
        var assetOnly = await reads.ExportAsync(ct, selection);
        Assert.True((await restore.Handle(new(assetOnly, true, selection), ct)).TargetNotEmpty);
        var photo = new Photo { CreatedAt = start };
        context.PhotoVersions.AddRange(
            new PhotoVersion(photo, Guid.NewGuid(), now, asset) { RecordedAt = start, FilePath = "old.jpg" },
            new PhotoVersion(photo, asset) { RecordedAt = now, FilePath = "new.jpg" });
        var sourceId = Guid.NewGuid();
        foreach (var path in new[] { @"Album\Scan.jpg", "album/Scan.jpg" })
        {
            context.PhotoImportSources.Add(new PhotoImportSource(asset)
            {
                SourceId = sourceId,
                OriginalFileName = "Scan.jpg",
                OriginalRelativePath = path,
                ImportedAt = now,
                ExtractedMetadata = "{\"camera\":\"original\"}"
            });
        }

        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();
        var options = JsonSerializerOptions.Web;
        var json = JsonSerializer.Serialize(await reads.ExportAsync(ct, selection), options);
        var snapshot = JsonSerializer.Deserialize<EncyclopediaExport>(json, options)!;
        Assert.Equal(2, snapshot.PhotoVersions!.Count);
        Assert.All(snapshot.PhotoVersions!, row => Assert.Equal(asset.Id, row.PhotoAssetId));
        var original = Assert.Single(snapshot.PhotoAssets!, row => row.Id == asset.Id);
        Assert.Equal(asset.CameraModel, original.CameraModel);
        var source = snapshot.PhotoImportSources!.First();
        Assert.Equal(sourceId, source.SourceId);
        Assert.Equal(2, snapshot.PhotoImportSources!.Count);
        var removed = await clear.Handle(new(selection), ct);
        Assert.Equal(2, removed.PhotoAssets);
        Assert.Equal(2, removed.PhotoImportSources);
        var preview = await restore.Handle(new(snapshot, true, selection), ct);
        Assert.Empty(preview.Issues);
        Assert.Equal(2, preview.Received.PhotoAssets);
        Assert.Equal(2, preview.Received.PhotoImportSources);
        Assert.False(await context.PhotoAssets.AnyAsync(ct));

        var duplicate = original with { Id = Guid.NewGuid(), RelativePath = "Photos/1973/path.jpg" };
        foreach (var invalid in new[]
        {
            snapshot with { PhotoAssets = null },
            snapshot with { PhotoImportSources = null },
            snapshot with { FormatVersion = 6 },
            snapshot with { PhotoAssets = [original with { RelativePath = "../escape" }] },
            snapshot with { PhotoAssets = [original with { RelativePath = "Photos/1973/NUL/Scan.jpg" }] },
            snapshot with { PhotoAssets = [original with { FileHash = "invalid" }] },
            snapshot with { PhotoAssets = [original with { FileSize = -1 }] },
            snapshot with { PhotoAssets = [original, duplicate] },
            snapshot with { PhotoAssets = [original, duplicate with { FileHash = new string('c', 64), RelativePath = @"photos\1973\SCAN.JPG" }] },
            snapshot with { PhotoImportSources = [source, source with { Id = Guid.NewGuid(), OriginalRelativePath = source.OriginalRelativePath.Replace('\\', '/') }] },
            snapshot with { PhotoImportSources = [source with { PhotoAssetId = Guid.NewGuid() }] },
            snapshot with { PhotoAssets = [], PhotoImportSources = [] }
        })
        {
            Assert.NotEmpty((await restore.Handle(new(invalid, false, selection, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Issues);
        }

        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER reject_source BEFORE INSERT ON PhotoImportSources BEGIN SELECT RAISE(ABORT, 'fail'); END;", ct);
        await Assert.ThrowsAsync<DbUpdateException>(() => restore.Handle(new(snapshot, false, selection, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct));
        Assert.False(await context.PhotoAssets.AnyAsync(ct));
        Assert.False(await context.Photos.AnyAsync(ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_source;", ct);
        Assert.True((await restore.Handle(new(snapshot, false, selection, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Restored);
        Assert.Equal(json, JsonSerializer.Serialize(await reads.ExportAsync(ct, selection), options));
        await clear.Handle(new(selection), ct);
        var previous = snapshot with { PhotoSourceCollections = null, UnnamedPhotoSourceIds = null, PhotoRegistrationReceipts = null, PhotoBulkReceipts = null, FormatVersion = 7 };
        Assert.True((await restore.Handle(new(previous, false, selection, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Restored);
        Assert.Equal(json, JsonSerializer.Serialize(await reads.ExportAsync(ct, selection), options));
    }

    /// <summary>
    /// Checks isolated and combined photo history, validation, compatibility and transactional rollback.
    /// </summary>
    [Fact]
    public async Task RoundTripsPhotoHistoryAndProtectsOlderBackups()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var clear = new ClearEncyclopedia.Handler(factory);
        var restore = new ImportEncyclopedia.Handler(factory);
        var reads = new PersonReadService(context);
        var check = new CheckEncyclopedia.Handler(reads);
        var now = DateTimeOffset.UtcNow;
        var start = now.AddDays(-2);
        var photo = new Photo { CreatedAt = start };
        context.PhotoVersions.AddRange(
            new PhotoVersion(photo, Guid.NewGuid(), now) { FilePath = "first.jpg", RecordedAt = start },
            new PhotoVersion(photo)
            {
                RecordedAt = now,
                FilePath = "photos/city.jpg",
                Title = "City",
                Category = "Travel",
                Description = "A harbour",
                Source = "Archive",
                Photographer = "Ada",
                Copyright = "Ada 2020",
                DateTaken = new DateTime(2020, 7, 29, 9, 2, 19, DateTimeKind.Unspecified),
                UtcOffset = TimeSpan.FromHours(-3.5),
                Latitude = 0,
                Longitude = -180,
                Altitude = -1,
                Width = 4000,
                Height = 3000,
                Orientation = 6,
                FileSize = 5_000_000_000L,
                FileType = "JPEG",
                CameraMake = "Example",
                CameraModel = "X1",
                FileHash = new string('a', 64)
            },
            new PhotoVersion(new Photo(Guid.NewGuid(), now) { CreatedAt = start })
            {
                FilePath = "deleted.jpg",
                RecordedAt = start
            });
        context.PlaceVersions.Add(new PlaceVersion(new Place { CreatedAt = start }) { RecordedAt = start, Name = "City" });
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var options = JsonSerializerOptions.Web;
        var json = JsonSerializer.Serialize(await reads.ExportAsync(ct, DataScope.Photos), options);
        var backup = JsonSerializer.Deserialize<EncyclopediaExport>(json, options)!;
        var all = await reads.ExportAsync(ct, DataScope.Entire);
        Assert.Equal(10, backup.FormatVersion);
        Assert.Equal(2, backup.Photos?.Count);
        Assert.NotNull(backup.PhotoVersions);
        Assert.Equal(3, backup.PhotoVersions.Count);
        Assert.Equal(TimeSpan.FromHours(-3.5), backup.PhotoVersions.Single(v => v.Title == "City").UtcOffset);
        Assert.Null(backup.Places);
        Assert.Null((await reads.ExportAsync(ct, DataScope.Places)).Photos);
        Assert.NotEmpty((await restore.Handle(new(backup, true, DataScope.Entire), ct)).Issues);
        Assert.NotEmpty((await restore.Handle(new(all with { Photos = null }, true, DataScope.Entire), ct)).Issues);
        Assert.True((await restore.Handle(new(backup, true, DataScope.Photos), ct)).TargetNotEmpty);
        var report = await check.Handle(new(DataScope.Entire), ct);
        Assert.Equal(1, report.Photos);
        Assert.Equal(1, report.PhotoVersions);
        Assert.Empty(report.Findings);

        await context.PhotoVersions.Where(v => v.PhotoId == photo.Id && v.RecordedAt == now)
            .ExecuteUpdateAsync(set => set.SetProperty(v => v.Orientation, 9), ct);
        var finding = Assert.Single((await check.Handle(new(DataScope.Photos), ct)).Findings);
        Assert.Equal(photo.Id, finding.PhotoId);
        var invalid = await reads.ExportAsync(ct, DataScope.Photos);
        var issues = (await restore.Handle(new(invalid, false, DataScope.Photos, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Issues;
        Assert.Contains(issues, issue => issue.Collection == "photoVersions" && issue.Message.Contains("orientation"));

        var removed = await clear.Handle(new(DataScope.Photos), ct);
        Assert.Equal(2, removed.Photos);
        Assert.Equal(3, removed.PhotoVersions);
        Assert.Single(await context.Places.ToListAsync(ct));
        var preview = await restore.Handle(new(backup, true, DataScope.Photos), ct);
        Assert.Equal(3, preview.Received.PhotoVersions);
        Assert.False(await context.Photos.AnyAsync(ct));
        var legacyPhotos = backup with { PhotoSourceCollections = null, UnnamedPhotoSourceIds = null, PhotoRegistrationReceipts = null, PhotoBulkReceipts = null, FormatVersion = 6, PhotoAssets = null, PhotoImportSources = null };
        Assert.True((await restore.Handle(new(legacyPhotos, false, DataScope.Photos, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Restored);
        Assert.Equal(json, JsonSerializer.Serialize(await reads.ExportAsync(ct, DataScope.Photos), options));

        await clear.Handle(new(DataScope.Places), ct);
        var older = all with { PhotoSourceCollections = null, UnnamedPhotoSourceIds = null, PhotoRegistrationReceipts = null, PhotoBulkReceipts = null, FormatVersion = 4, Photos = null, PhotoVersions = null, PhotoAssets = null, PhotoImportSources = null };
        var formatThree = older with { FormatVersion = 3, TermRelations = null, TermRelationVersions = null };
        var olderPreview = await restore.Handle(new(formatThree, true, DataScope.Entire), ct);
        Assert.Empty(olderPreview.Issues);
        Assert.True(olderPreview.MissingPhotos);
        Assert.False(olderPreview.LegacyEntire);
        Assert.True(olderPreview.TargetNotEmpty);
        var blocked = await restore.Handle(new(older, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct);
        Assert.True(blocked.MissingPhotos);
        Assert.True(blocked.TargetNotEmpty);
        await clear.Handle(new(DataScope.Entire), ct);
        Assert.True((await restore.Handle(new(older, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Restored);
        Assert.False(await context.Photos.AnyAsync(ct));
        await clear.Handle(new(DataScope.Entire), ct);
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER FailPhoto BEFORE INSERT ON PhotoVersions BEGIN SELECT RAISE(ABORT, 'stop'); END;", ct);
        await Assert.ThrowsAsync<DbUpdateException>(() => restore.Handle(new(all, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct));
        Assert.False(await context.Places.AnyAsync(ct));
        Assert.False(await context.Photos.AnyAsync(ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER FailPhoto", ct);
        Assert.True((await restore.Handle(new(all, false, DataScope.Entire, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Restored);
        Assert.Equal(JsonSerializer.Serialize(all), JsonSerializer.Serialize(await reads.ExportAsync(ct, DataScope.Entire)));
    }
}
