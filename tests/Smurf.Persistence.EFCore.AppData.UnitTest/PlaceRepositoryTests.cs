using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises transaction-time place persistence on a migrated SQLite database.
/// </summary>
public sealed class PlaceRepositoryTests
{
    /// <summary>
    /// Checks staged creation, replacement, stale writes and repeated soft deletion across sessions.
    /// </summary>
    [Fact]
    public async Task RevisionsPreserveHistoryAndDeletionHidesThePlace()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        var ct = CancellationToken.None;
        var start = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var place = new Place { CreatedAt = start };
        var first = new PlaceVersion(place) { RecordedAt = start, Name = "Copenhagen" };
        await using var reader = new SqliteDataContext(options);
        await reader.Database.MigrateAsync(ct);
        await using (var creation = new UnitOfWork(new SqliteDataContext(options)))
        {
            await creation.Places.AddAsync(first, ct);
            Assert.False(await reader.Places.AnyAsync(ct));
            await creation.CompleteAsync(ct);
        }

        await using var session = new UnitOfWork(new SqliteDataContext(options));
        var places = session.Places;
        Assert.True(await places.IsActiveAsync(place.Id, ct));
        var original = await places.FindLatestVersionAsync(place.Id, ct);
        Assert.NotNull(original);
        Assert.Equal(place.Id, original.Place.Id);
        Assert.Null(original.Latitude);
        Assert.Null(original.Longitude);
        var revision = new PlaceVersion(original.Place)
        {
            RecordedAt = start.AddDays(1),
            Name = "København",
            Latitude = 55.6761,
            Longitude = 12.5683
        };
        Assert.True(await places.ReplaceVersionAsync(first.ArchiveId, revision, ct));
        var current = await places.FindLatestVersionAsync(place.Id, ct);
        Assert.NotNull(current);
        Assert.Equal(revision.ArchiveId, current.ArchiveId);
        Assert.Equal(revision.Name, current.Name);
        Assert.Equal(revision.Latitude, current.Latitude);
        Assert.Equal(revision.Longitude, current.Longitude);
        var stale = new PlaceVersion(original.Place) { RecordedAt = start.AddDays(2), Name = "Stale" };
        Assert.False(await places.ReplaceVersionAsync(first.ArchiveId, stale, ct));
        Assert.False(await places.ReplaceVersionAsync(revision.ArchiveId, first, ct));

        var deletedAt = start.AddDays(3);
        Assert.True(await places.SoftDeleteAsync(place.Id, deletedAt, ct));
        Assert.True(await places.SoftDeleteAsync(place.Id, deletedAt.AddDays(1), ct));
        Assert.False(await places.SoftDeleteAsync(Guid.NewGuid(), deletedAt, ct));
        Assert.False(await places.IsActiveAsync(place.Id, ct));
        Assert.Null(await places.FindLatestVersionAsync(place.Id, ct));
        Assert.False(await places.ReplaceVersionAsync(revision.ArchiveId, stale, ct));
        Assert.Equal(deletedAt, (await reader.Places.SingleAsync(ct)).DeletedAt);
        var history = await reader.PlaceVersions.ToListAsync(ct);
        Assert.Equal(2, history.Count);
        Assert.Null(history.Single(row => row.ArchiveId == first.ArchiveId).Latitude);
        Assert.Equal(revision.RecordedAt, history.Single(row => row.ArchiveId == first.ArchiveId).SupersededAt);
        Assert.Equal(DateTimeOffset.MaxValue, history.Single(row => row.ArchiveId == revision.ArchiveId).SupersededAt);
    }

    /// <summary>
    /// Ensures a place cannot have two current versions or lose its identity while history exists.
    /// </summary>
    [Fact]
    public async Task DatabaseEnforcesCurrentVersionAndIdentityConstraints()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        await context.Database.MigrateAsync();
        var now = DateTimeOffset.UtcNow;
        var place = new Place { CreatedAt = now };
        context.PlaceVersions.Add(new PlaceVersion(place) { RecordedAt = now, Name = "Copenhagen" });
        await context.SaveChangesAsync();
        context.PlaceVersions.Add(new PlaceVersion(place) { RecordedAt = now.AddDays(1), Name = "Duplicate" });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        await Assert.ThrowsAsync<SqliteException>(() => context.Places.ExecuteDeleteAsync());
        Assert.Equal(1, await context.PlaceVersions.CountAsync());
    }
}
