using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies photo deletion through the application and the migrated SQLite database.
/// </summary>
public sealed class DeletePhotoTests
{
    /// <summary>
    /// Checks historical visibility and the original deletion instant after repeated requests.
    /// </summary>
    [Fact]
    public async Task SoftDeletePreservesPhotoHistory()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var ct = CancellationToken.None;
        var create = new CreatePhoto.Handler(factory);
        var created = await create.Handle(new CreatePhoto.Command { FilePath = "oslo.jpg", Latitude = 59.91, Longitude = 10.75 }, ct);
        var delete = new DeletePhoto.Handler(factory);
        var reads = new PhotoReadService(context);
        var command = new DeletePhoto.Command(created.Value);
        Assert.False((await delete.Handle(new DeletePhoto.Command(Guid.NewGuid()), ct)).IsSuccess);
        Assert.True((await delete.Handle(command, ct)).IsSuccess);
        var deletedAt = (await context.Photos.AsNoTracking().SingleAsync(ct)).DeletedAt;
        Assert.NotNull(deletedAt);
        Assert.True((await delete.Handle(command, ct)).IsSuccess);
        Assert.Equal(deletedAt, (await context.Photos.AsNoTracking().SingleAsync(ct)).DeletedAt);
        Assert.Null(await reads.FindAsync(created.Value, ct));
        Assert.Empty(await reads.GetAsOfPageAsync(deletedAt.Value, 1, 25, ct));

        var version = await context.PhotoVersions.SingleAsync(ct);
        var previous = await reads.FindAsync(created.Value, ct, version.RecordedAt);
        Assert.NotNull(previous);
        Assert.Equal(version.ArchiveId, previous.ArchiveId);
        Assert.Equal("oslo.jpg", previous.FilePath);
        Assert.Equal(59.91, previous.Latitude);
        Assert.Equal(10.75, previous.Longitude);
        var page = await reads.GetAsOfPageAsync(version.RecordedAt, 1, 25, ct);
        Assert.Equal(previous.ArchiveId, Assert.Single(page).ArchiveId);
    }
}
