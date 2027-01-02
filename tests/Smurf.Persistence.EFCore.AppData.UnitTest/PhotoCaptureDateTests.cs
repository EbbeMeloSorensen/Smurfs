using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies calendar-only capture evidence across version history, migrations and native restore.
/// </summary>
public sealed class PhotoCaptureDateTests
{
    private static readonly DateOnly Day = new(1965, 7, 14);

    /// <summary>
    /// Preserves nominal precision, open and closed bounds and unknown dates through a real JSON round trip.
    /// </summary>
    [Theory]
    [InlineData(DataScope.Photos)]
    [InlineData(DataScope.Entire)]
    public async Task RoundTripsCaptureHistory(DataScope selection)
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
        var start = DateTimeOffset.UtcNow.AddYears(-1);
        var photo = new Photo { CreatedAt = start };
        UncertainDate?[] dates =
        [
            null, UncertainDate.FromYear(1965), UncertainDate.FromMonth(1964, 2), UncertainDate.FromDate(Day),
            UncertainDate.Before(Day), UncertainDate.OnOrAfter(Day), UncertainDate.Between(Day, Day.AddYears(2)),
            UncertainDate.Approximate(UncertainDate.FromYear(1965)),
            UncertainDate.Approximate(UncertainDate.FromDate(Day), earliest: Day.AddDays(-1)),
            UncertainDate.Approximate(UncertainDate.FromMonth(1965, 7), Day.AddMonths(-1), Day.AddMonths(1))
        ];
        for (var i = 0; i < dates.Length; i++)
        {
            var end = i == dates.Length - 1 ? DateTimeOffset.MaxValue : start.AddDays(i + 1);
            context.PhotoVersions.Add(new PhotoVersion(photo, Guid.NewGuid(), end)
            {
                FilePath = "archive.jpg",
                RecordedAt = start.AddDays(i),
                CaptureDate = dates[i],
                DateTakenEvidence = $"Diary entry {i}"
            });
        }

        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();
        var json = JsonSerializer.Serialize(await reads.ExportAsync(ct, selection), JsonSerializerOptions.Web);
        var snapshot = JsonSerializer.Deserialize<EncyclopediaExport>(json, JsonSerializerOptions.Web)!;
        Assert.Equal(10, snapshot.FormatVersion);
        Assert.Equal(dates.Length, snapshot.PhotoVersions!.Count);
        Assert.All(snapshot.PhotoVersions, row => Assert.Null(row.DateTaken));
        await clear.Handle(new(selection), ct);
        Assert.False(await context.Photos.AnyAsync(ct));
        Assert.Empty((await restore.Handle(new(snapshot, true, selection), ct)).Issues);
        Assert.False(await context.Photos.AnyAsync(ct));
        Assert.NotEmpty((await restore.Handle(new(snapshot with { PhotoSourceCollections = null, UnnamedPhotoSourceIds = null, PhotoRegistrationReceipts = null, PhotoBulkReceipts = null, FormatVersion = 7 }, false, selection, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Issues);
        foreach (var invalid in new[]
        {
            """{"precision":"Year","earliestDate":"1965-07-14","latestDate":"1965-12-31"}""",
            """{"precision":"Range","earliestDate":"1966-01-01","latestDate":"1965-01-01"}""",
            """{"precision":"Range"}""",
            """{"precision":"Month","nominalYear":1965,"nominalMonth":13}""",
            """{"precision":"Year","nominalYear":1965,"latestDate":"1964-01-01"}""",
            """{"precision":"Day","nominalDay":14}""",
            """{"precision":"Decade"}"""
        })
        {
            var document = JsonNode.Parse(json)!;
            document["photoVersions"]![0]!["captureDate"] = JsonNode.Parse(invalid);
            var bad = document.Deserialize<EncyclopediaExport>(JsonSerializerOptions.Web)!;
            Assert.NotEmpty((await restore.Handle(new(bad, false, selection, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Issues);
            Assert.False(await context.Photos.AnyAsync(ct));
        }

        var conflict = JsonNode.Parse(json)!;
        conflict["photoVersions"]![1]!["dateTaken"] = "1965-07-14T11:00:00";
        var mixed = conflict.Deserialize<EncyclopediaExport>(JsonSerializerOptions.Web)!;
        Assert.NotEmpty((await restore.Handle(new(mixed, true, selection), ct)).Issues);
        Assert.True((await restore.Handle(new(snapshot, false, selection, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct)).Restored);
        Assert.Equal(json, JsonSerializer.Serialize(await reads.ExportAsync(ct, selection), JsonSerializerOptions.Web));
        var stored = (await context.PhotoVersions.AsNoTracking().ToListAsync(ct)).OrderBy(v => v.RecordedAt).ToArray();
        Assert.Equal(dates, stored.Select(v => v.CaptureDate));
        Assert.All(stored, v => Assert.Null(v.TimeTaken));
        var current = stored.Last();
        var edit = new UpdatePhoto.Handler(factory);
        var rejected = await edit.Handle(new(photo.Id, new UpdatePhoto.PhotoRequest
        {
            FilePath = current.FilePath,
            DateTaken = new DateTime(1965, 7, 1),
            ExpectedArchiveId = current.ArchiveId
        }), ct);
        Assert.NotNull(rejected.Error);
        Assert.Equal(dates.Length, await context.PhotoVersions.CountAsync(ct));
        var result = await edit.Handle(new(photo.Id, new UpdatePhoto.PhotoRequest
        {
            FilePath = current.FilePath,
            Title = "Summer",
            ExpectedArchiveId = current.ArchiveId
        }), ct);
        Assert.NotNull(result.Version);
        var replacement = await context.PhotoVersions.AsNoTracking().SingleAsync(v => v.ArchiveId == result.Version.ArchiveId, ct);
        Assert.Equal(dates.Last(), replacement.CaptureDate);
        Assert.Equal(current.DateTakenEvidence, replacement.DateTakenEvidence);
    }

    /// <summary>
    /// Upgrades a timestamp from the previous schema and restores it through format 7 without losing local ticks or offset.
    /// </summary>
    [Fact]
    public async Task PreservesLegacyCameraTime()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("AddPhotoSourceCollections");
        var now = DateTimeOffset.UtcNow;
        var photo = new Photo { CreatedAt = now };
        context.Photos.Add(photo);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var id = Guid.NewGuid();
        var stamp = new DateTime(1965, 7, 14, 23, 45, 59).AddTicks(1234567);
        var offset = TimeSpan.FromHours(-3.5);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO PhotoVersions (ArchiveId, PhotoId, RecordedAt, SupersededAt, FilePath, DateTaken, UtcOffset)
            VALUES ({id}, {photo.Id}, {now}, {DateTimeOffset.MaxValue}, 'old.jpg', {stamp}, {offset})
            """);
        await context.Database.MigrateAsync();
        var ct = CancellationToken.None;
        var reads = new PersonReadService(context);
        var export = await reads.ExportAsync(ct, DataScope.Photos);
        Assert.Null(Assert.Single(export.PhotoVersions!).CaptureDate);
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        await new ClearEncyclopedia.Handler(factory).Handle(new(DataScope.Photos), ct);
        var legacy = export with { PhotoSourceCollections = null, UnnamedPhotoSourceIds = null, PhotoRegistrationReceipts = null, PhotoBulkReceipts = null, FormatVersion = 7 };
        var report = await new ImportEncyclopedia.Handler(factory).Handle(new(legacy, false, DataScope.Photos, ImportEncyclopedia.RestorePurpose.DisasterRecovery), ct);
        Assert.True(report.Restored);
        await migrator.MigrateAsync("AddPhotoSourceCollections");
        await context.Database.MigrateAsync();
        var version = await context.PhotoVersions.AsNoTracking().SingleAsync();
        Assert.Equal(id, version.ArchiveId);
        Assert.Equal(stamp, version.DateTaken);
        Assert.Equal(offset, version.UtcOffset);
        Assert.Equal(UncertainDate.FromDate(Day), version.CaptureDate);
        Assert.Equal(TimeOnly.FromDateTime(stamp), version.TimeTaken);
    }

    /// <summary>
    /// Rejects competing interpretations regardless of initializer order and distinguishes midnight from an unknown clock time.
    /// </summary>
    [Fact]
    public void SeparatesCalendarDaysFromTimestamps()
    {
        var now = DateTimeOffset.UtcNow;
        var photo = new Photo { CreatedAt = now };
        var day = UncertainDate.FromDate(Day);
        var stamp = Day.ToDateTime(TimeOnly.MinValue);
        var exact = new PhotoVersion(photo) { FilePath = "a.jpg", RecordedAt = now, DateTaken = stamp };
        var calendar = new PhotoVersion(photo) { FilePath = "a.jpg", RecordedAt = now, CaptureDate = day };
        Assert.Equal(exact.CaptureDate, calendar.CaptureDate);
        Assert.Equal(TimeOnly.MinValue, exact.TimeTaken);
        Assert.Null(calendar.TimeTaken);
        Assert.Null(calendar.DateTaken);
        Assert.Throws<ArgumentException>(() => new PhotoVersion(photo)
        {
            FilePath = "a.jpg",
            RecordedAt = now,
            CaptureDate = day,
            DateTaken = stamp
        });
        Assert.Throws<ArgumentException>(() => new PhotoVersion(photo)
        {
            FilePath = "a.jpg",
            RecordedAt = now,
            DateTaken = stamp,
            CaptureDate = day
        });
    }

    /// <summary>
    /// Checks the PostgreSQL migration pair without a live catalog.
    /// </summary>
    [Fact]
    public void PostgresAddsCalendarStorage()
    {
        using var context = new PostgresDataContextFactory().CreateDbContext([]);
        var migrator = context.GetService<IMigrator>();
        var up = migrator.GenerateScript("AddPhotoSourceCollections", "AddPhotoCaptureDates");
        Assert.Contains("ADD \"EarliestCaptureDate\" date", up);
        Assert.Contains("ADD \"LatestCaptureDate\" date", up);
        Assert.Contains("ADD \"DateTakenEvidence\" text", up);
        Assert.DoesNotContain("ALTER COLUMN \"DateTaken\"", up);
        Assert.Contains("DROP COLUMN \"CapturePrecision\"",
            migrator.GenerateScript("AddPhotoCaptureDates", "AddPhotoSourceCollections"));
    }
}
