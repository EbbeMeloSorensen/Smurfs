using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies place detail reads across transaction-time boundaries.
/// </summary>
public sealed class PlaceDetailsTests
{
    /// <summary>
    /// Selects the recorded version by stable ID and hides places outside their recorded lifetime.
    /// </summary>
    [Fact]
    public async Task FindsPlaceAtKnowledgeInstant()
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
        var place = new Place(Guid.NewGuid(), deleted) { CreatedAt = start };
        var first = new PlaceVersion(place, Guid.NewGuid(), revised) { RecordedAt = start, Name = "Copenhagen" };
        var second = new PlaceVersion(place) { RecordedAt = revised, Name = "Copenhagen", Latitude = 55.6761, Longitude = 12.5683 };
        context.PlaceVersions.AddRange(first, second);
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var handler = new PlaceDetails.Handler(new PlaceReadService(context));
        Assert.False((await handler.Handle(new PlaceDetails.Query(place.Id, start.AddTicks(-1)), ct)).IsSuccess);
        Assert.False((await handler.Handle(new PlaceDetails.Query(first.ArchiveId, start), ct)).IsSuccess);
        var original = (await handler.Handle(new PlaceDetails.Query(place.Id, revised.AddTicks(-1)), ct)).Value;
        Assert.NotNull(original);
        Assert.Equal(first.ArchiveId, original.ArchiveId);
        Assert.Equal("Copenhagen", original.Name);
        var query = new PlaceDetails.Query(place.Id, revised.ToOffset(TimeSpan.FromHours(2)));
        var current = (await handler.Handle(query, ct)).Value;
        Assert.NotNull(current);
        Assert.Equal(place.Id, current.Id);
        Assert.Equal(second.ArchiveId, current.ArchiveId);
        Assert.Null(original.Latitude);
        Assert.Null(original.Longitude);
        Assert.Equal(55.6761, current.Latitude);
        Assert.Equal(12.5683, current.Longitude);
        Assert.False((await handler.Handle(new PlaceDetails.Query(place.Id, deleted), ct)).IsSuccess);
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
