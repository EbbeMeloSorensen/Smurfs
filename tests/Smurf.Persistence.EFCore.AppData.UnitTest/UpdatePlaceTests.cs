using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises place updates using the migrated SQLite store.
/// </summary>
public sealed class UpdatePlaceTests
{
    /// <summary>
    /// Checks validation, version conflicts, historical visibility and deletion.
    /// </summary>
    [Fact]
    public async Task ReplacesCurrentPlaceAndPreservesEarlierKnowledge()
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
        var create = new CreatePlace.Handler(factory);
        var created = await create.Handle(new CreatePlace.Command { Name = "Oslo", Latitude = 59, Longitude = 10 }, ct);
        var reads = new PlaceReadService(context);
        var first = await reads.FindAsync(created.Value, ct);
        Assert.NotNull(first);
        var handler = new UpdatePlace.Handler(factory);

        Task<UpdatePlace.Outcome> Update(Guid archiveId, string name, double? latitude = null, double? longitude = null)
        {
            var content = new UpdatePlace.PlaceRequest
            {
                ExpectedArchiveId = archiveId,
                Name = name,
                Latitude = latitude,
                Longitude = longitude
            };
            return handler.Handle(new UpdatePlace.Command(first.Id, content), ct);
        }

        Assert.NotNull((await Update(Guid.Empty, "New")).Error);
        Assert.NotNull((await Update(first.ArchiveId, " ")).Error);
        Assert.NotNull((await Update(first.ArchiveId, " Oslo ", 59, 10)).Error);
        Assert.NotNull((await Update(first.ArchiveId, "Oslo", 91, 10)).Error);
        Assert.NotNull((await Update(first.ArchiveId, "Oslo", 59, -181)).Error);
        var result = await Update(first.ArchiveId, " Oslo ", 59.91, 10.75);
        Assert.NotNull(result.Version);
        Assert.Equal(first.Id, result.Version.Id);
        Assert.NotEqual(first.ArchiveId, result.Version.ArchiveId);
        Assert.True((await Update(first.ArchiveId, "Stale")).Conflict);
        var second = await reads.FindAsync(first.Id, ct);
        Assert.NotNull(second);
        Assert.Equal("Oslo", second.Name);
        Assert.Equal(59.91, second.Latitude);
        Assert.Equal(10.75, second.Longitude);
        Assert.Equal(result.Version.ArchiveId, second.ArchiveId);
        Assert.Equal(first.ArchiveId, (await reads.FindAsync(first.Id, ct, second.RecordedAt.AddTicks(-1)))?.ArchiveId);
        Assert.Equal(second.ArchiveId, (await reads.FindAsync(first.Id, ct, second.RecordedAt))?.ArchiveId);

        var cleared = await Update(second.ArchiveId, " Oslo city ");
        Assert.NotNull(cleared.Version);
        var latest = await reads.FindAsync(first.Id, ct);
        Assert.NotNull(latest);
        Assert.Equal("Oslo city", latest.Name);
        Assert.Null(latest.Latitude);
        Assert.Null(latest.Longitude);
        await using var unit = factory.CreateUnitOfWork();
        Assert.True(await unit.Places.SoftDeleteAsync(first.Id, DateTimeOffset.UtcNow, ct));
        Assert.True((await Update(latest.ArchiveId, "Deleted")).MissingPlace);
        Assert.Equal(3, await context.PlaceVersions.CountAsync(ct));
    }
}
