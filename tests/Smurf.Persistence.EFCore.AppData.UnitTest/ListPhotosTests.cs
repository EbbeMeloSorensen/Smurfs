using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies photo queries against the migrated SQLite model.
/// </summary>
public sealed class ListPhotosTests
{
    /// <summary>
    /// Checks historical paths, transaction boundaries, stable pages and filtered counts.
    /// </summary>
    [Fact]
    public async Task PagesPhotosAtTheRequestedInstant()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);
        var start = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var revised = start.AddTicks(12345);
        var deleted = start.AddDays(1);
        var photo = new Photo(Guid.NewGuid(), deleted) { CreatedAt = start };
        var original = new PhotoVersion(photo, Guid.NewGuid(), revised) { RecordedAt = start, FilePath = "Map" };
        var latest = new PhotoVersion(photo) { RecordedAt = revised, FilePath = "Atlas", Title = "Harbour", Latitude = 55.6761, Longitude = 12.5683 };
        var other = new Photo { CreatedAt = revised };
        context.PhotoVersions.AddRange(original, latest, new PhotoVersion(other) { RecordedAt = revised, FilePath = "Atlas" });
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var reads = new PhotoReadService(context);
        Assert.Empty(await reads.GetAsOfPageAsync(start.AddTicks(-1), 1, 25, ct));
        var previous = Assert.Single(await reads.GetAsOfPageAsync(revised.AddTicks(-1), 1, 25, ct));
        Assert.Equal(original.ArchiveId, previous.ArchiveId);
        Assert.Equal("Map", previous.FilePath);
        Assert.Null(previous.Latitude);
        Assert.Null(previous.Longitude);
        var handler = new ListPhotos.Handler(reads);
        var parameters = new PhotosParams { KnownAt = revised.ToOffset(TimeSpan.FromHours(2)), FilePath = " TLa ", PageSize = 1 };
        var query = new ListPhotos.Query(parameters);
        var first = (await handler.Handle(query, ct)).Value;
        Assert.NotNull(first);
        Assert.Equal(2, first.TotalCount);
        Assert.Equal(2, first.TotalPages);
        parameters.PageNumber = 2;
        var second = (await handler.Handle(query, ct)).Value;
        Assert.NotNull(second);
        Assert.NotEqual(Assert.Single(first).Id, Assert.Single(second).Id);
        parameters.Sorting = "created";
        var sorted = (await handler.Handle(query, ct)).Value;
        Assert.NotNull(sorted);
        var row = Assert.Single(sorted);
        Assert.Equal(photo.Id, row.Id);
        Assert.Equal(latest.ArchiveId, row.ArchiveId);
        Assert.Equal(55.6761, row.Latitude);
        Assert.Equal(12.5683, row.Longitude);
        Assert.Equal(revised, row.RecordedAt);
        Assert.Equal(start, row.CreatedAt);
        Assert.Empty(await reads.GetAsOfPageAsync(revised, 1, 25, ct, "map"));
        Assert.Equal(other.Id, Assert.Single(await reads.GetAsOfPageAsync(deleted, 1, 25, ct)).Id);
        var titled = Assert.Single(await reads.GetAsOfPageAsync(revised, 1, 25, ct, "atlas", " ARB "));
        Assert.Equal("Harbour", titled.Title);
        Assert.Equal(photo.Id, titled.Id);
        Assert.Empty(await reads.GetAsOfPageAsync(revised, 1, 25, ct, "map", "harbour"));
        var beyond = await reads.GetAsOfPageAsync(deleted, int.MaxValue, 50, ct);
        Assert.Empty(beyond);
        Assert.Equal(1, beyond.TotalCount);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    /// <summary>
    /// Rejects invalid page selections and unsupported ordering before querying the database.
    /// </summary>
    [Theory]
    [InlineData(0, 25, "filePath")]
    [InlineData(1, -1, "created")]
    [InlineData(1, 25, "latitude")]
    public async Task RejectsInvalidParameters(int page, int size, string sorting)
    {
        await using var context = new SqliteDataContextFactory().CreateDbContext([]);
        var handler = new ListPhotos.Handler(new PhotoReadService(context));
        var parameters = new PhotosParams { PageNumber = page, PageSize = size, Sorting = sorting };
        var result = await handler.Handle(new ListPhotos.Query(parameters), CancellationToken.None);
        Assert.False(result.IsSuccess);
    }
}
