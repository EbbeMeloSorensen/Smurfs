using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises photo updates using the migrated SQLite store.
/// </summary>
public sealed class UpdatePhotoTests
{
    /// <summary>
    /// Checks validation, version conflicts, historical visibility and deletion.
    /// </summary>
    [Fact]
    public async Task ReplacesCurrentPhotoAndPreservesEarlierKnowledge()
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
        var create = new CreatePhoto.Handler(factory);
        var created = await create.Handle(new CreatePhoto.Command { FilePath = "oslo.jpg", Latitude = 59, Longitude = 10 }, ct);
        var reads = new PhotoReadService(context);
        var first = await reads.FindAsync(created.Value, ct);
        Assert.NotNull(first);
        var handler = new UpdatePhoto.Handler(factory);

        Task<UpdatePhoto.Outcome> Update(Guid archiveId, string filePath, double? latitude = null, double? longitude = null,
            string? title = null)
        {
            var content = new UpdatePhoto.PhotoRequest
            {
                ExpectedArchiveId = archiveId,
                FilePath = filePath,
                Latitude = latitude,
                Title = title,
                Longitude = longitude
            };
            return handler.Handle(new UpdatePhoto.Command(first.Id, content), ct);
        }

        Assert.NotNull((await Update(Guid.Empty, "New")).Error);
        Assert.NotNull((await Update(first.ArchiveId, " ")).Error);
        Assert.NotNull((await Update(first.ArchiveId, " oslo.jpg ", 59, 10)).Error);
        Assert.NotNull((await Update(first.ArchiveId, "oslo.jpg", 91, 10)).Error);
        Assert.NotNull((await Update(first.ArchiveId, "oslo.jpg", 59, -181)).Error);
        var result = await Update(first.ArchiveId, " oslo.jpg ", 59.91, 10.75);
        Assert.NotNull(result.Version);
        Assert.Equal(first.Id, result.Version.Id);
        Assert.NotEqual(first.ArchiveId, result.Version.ArchiveId);
        Assert.True((await Update(first.ArchiveId, "Stale")).Conflict);
        var second = await reads.FindAsync(first.Id, ct);
        Assert.NotNull(second);
        Assert.Equal("oslo.jpg", second.FilePath);
        Assert.Equal(59.91, second.Latitude);
        Assert.Equal(10.75, second.Longitude);
        Assert.Equal(result.Version.ArchiveId, second.ArchiveId);
        Assert.Equal(first.ArchiveId, (await reads.FindAsync(first.Id, ct, second.RecordedAt.AddTicks(-1)))?.ArchiveId);
        Assert.Equal(second.ArchiveId, (await reads.FindAsync(first.Id, ct, second.RecordedAt))?.ArchiveId);

        var metadata = await Update(second.ArchiveId, "oslo.jpg", 59.91, 10.75, "Harbour");
        Assert.NotNull(metadata.Version);
        var titled = await reads.FindAsync(first.Id, ct);
        Assert.NotNull(titled);
        Assert.Equal("Harbour", titled.Title);
        Assert.NotNull((await Update(titled.ArchiveId, "oslo.jpg", 59.91, 10.75, "Harbour")).Error);

        var cleared = await Update(titled.ArchiveId, " city.jpg ");
        Assert.NotNull(cleared.Version);
        var latest = await reads.FindAsync(first.Id, ct);
        Assert.NotNull(latest);
        Assert.Equal("city.jpg", latest.FilePath);
        Assert.Null(latest.Title);
        Assert.Null(latest.Latitude);
        Assert.Null(latest.Longitude);
        await using var unit = factory.CreateUnitOfWork();
        Assert.True(await unit.Photos.SoftDeleteAsync(first.Id, DateTimeOffset.UtcNow, ct));
        Assert.True((await Update(latest.ArchiveId, "Deleted")).MissingPhoto);
        Assert.Equal(4, await context.PhotoVersions.CountAsync(ct));
    }
}
