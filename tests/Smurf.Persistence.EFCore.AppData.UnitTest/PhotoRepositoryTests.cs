using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises transaction-time photo persistence on a migrated SQLite database.
/// </summary>
public sealed class PhotoRepositoryTests
{
    /// <summary>
    /// Checks staged creation, replacement, stale writes and repeated soft deletion across sessions.
    /// </summary>
    [Fact]
    public async Task RevisionsPreserveHistoryAndDeletionHidesThePhoto()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        var ct = CancellationToken.None;
        var start = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var photo = new Photo { CreatedAt = start };
        var first = new PhotoVersion(photo) { RecordedAt = start, FilePath = "Copenhagen.jpg" };
        await using var reader = new SqliteDataContext(options);
        await reader.Database.MigrateAsync(ct);
        await using (var creation = new UnitOfWork(new SqliteDataContext(options)))
        {
            await creation.Photos.AddAsync(first, ct);
            Assert.False(await reader.Photos.AnyAsync(ct));
            await creation.CompleteAsync(ct);
        }

        await using var session = new UnitOfWork(new SqliteDataContext(options));
        var photos = session.Photos;
        Assert.True(await photos.IsActiveAsync(photo.Id, ct));
        var original = await photos.FindLatestVersionAsync(photo.Id, ct);
        Assert.NotNull(original);
        Assert.Equal(photo.Id, original.Photo.Id);
        Assert.Null(original.DateTaken);
        Assert.Null(original.UtcOffset);
        Assert.Null(original.Latitude);
        Assert.Null(original.Longitude);
        var revision = new PhotoVersion(original.Photo)
        {
            RecordedAt = start.AddDays(1),
            FilePath = "København.jpg",
            Title = "Harbour",
            Description = "A winter morning",
            Category = "Travel",
            Source = "Archive",
            Photographer = "Ada",
            Copyright = "Ada 2024",
            DateTaken = new DateTime(2024, 12, 31, 10, 15, 30, DateTimeKind.Unspecified),
            UtcOffset = TimeSpan.FromHours(-3.5),
            Altitude = -1.5,
            Width = 4000,
            Height = 3000,
            Orientation = 6,
            FileSize = 5_000_000_000L,
            FileType = "JPEG",
            CameraMake = "Example",
            CameraModel = "X1",
            FileHash = new string('a', 64),
            Latitude = 55.6761,
            Longitude = 12.5683
        };
        Assert.True(await photos.ReplaceVersionAsync(first.ArchiveId, revision, ct));
        var current = await photos.FindLatestVersionAsync(photo.Id, ct);
        Assert.NotNull(current);
        Assert.Equal(revision.ArchiveId, current.ArchiveId);
        Assert.Equal(revision.FilePath, current.FilePath);
        Assert.Equal(revision.Title, current.Title);
        Assert.Equal(revision.Description, current.Description);
        Assert.Equal(revision.Category, current.Category);
        Assert.Equal(revision.Source, current.Source);
        Assert.Equal(revision.Photographer, current.Photographer);
        Assert.Equal(revision.Copyright, current.Copyright);
        Assert.Equal(revision.DateTaken, current.DateTaken);
        Assert.Equal(revision.UtcOffset, current.UtcOffset);
        Assert.Equal(revision.Altitude, current.Altitude);
        Assert.Equal(revision.Width, current.Width);
        Assert.Equal(revision.Height, current.Height);
        Assert.Equal(revision.Orientation, current.Orientation);
        Assert.Equal(revision.FileSize, current.FileSize);
        Assert.Equal(revision.FileType, current.FileType);
        Assert.Equal(revision.CameraMake, current.CameraMake);
        Assert.Equal(revision.CameraModel, current.CameraModel);
        Assert.Equal(revision.FileHash, current.FileHash);
        Assert.Equal(revision.Latitude, current.Latitude);
        Assert.Equal(revision.Longitude, current.Longitude);
        var stale = new PhotoVersion(original.Photo) { RecordedAt = start.AddDays(2), FilePath = "Stale.jpg" };
        Assert.False(await photos.ReplaceVersionAsync(first.ArchiveId, stale, ct));
        Assert.False(await photos.ReplaceVersionAsync(revision.ArchiveId, first, ct));

        var deletedAt = start.AddDays(3);
        Assert.True(await photos.SoftDeleteAsync(photo.Id, deletedAt, ct));
        Assert.True(await photos.SoftDeleteAsync(photo.Id, deletedAt.AddDays(1), ct));
        Assert.False(await photos.SoftDeleteAsync(Guid.NewGuid(), deletedAt, ct));
        Assert.False(await photos.IsActiveAsync(photo.Id, ct));
        Assert.Null(await photos.FindLatestVersionAsync(photo.Id, ct));
        Assert.False(await photos.ReplaceVersionAsync(revision.ArchiveId, stale, ct));
        Assert.Equal(deletedAt, (await reader.Photos.SingleAsync(ct)).DeletedAt);
        var history = await reader.PhotoVersions.ToListAsync(ct);
        Assert.Equal(2, history.Count);
        Assert.Null(history.Single(row => row.ArchiveId == first.ArchiveId).Latitude);
        Assert.Equal(revision.RecordedAt, history.Single(row => row.ArchiveId == first.ArchiveId).SupersededAt);
        Assert.Equal(DateTimeOffset.MaxValue, history.Single(row => row.ArchiveId == revision.ArchiveId).SupersededAt);
    }

    /// <summary>
    /// Ensures a photo cannot have two current versions or lose its identity while history exists.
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
        var photo = new Photo { CreatedAt = now };
        context.PhotoVersions.Add(new PhotoVersion(photo) { RecordedAt = now, FilePath = "Copenhagen.jpg" });
        await context.SaveChangesAsync();
        context.PhotoVersions.Add(new PhotoVersion(photo) { RecordedAt = now.AddDays(1), FilePath = "Duplicate.jpg" });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        await Assert.ThrowsAsync<SqliteException>(() => context.Photos.ExecuteDeleteAsync());
        Assert.Equal(1, await context.PhotoVersions.CountAsync());
    }
}
