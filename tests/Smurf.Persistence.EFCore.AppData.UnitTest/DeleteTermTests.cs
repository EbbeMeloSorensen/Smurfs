using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies term deletion through the application and the migrated SQLite database.
/// </summary>
public sealed class DeleteTermTests
{
    /// <summary>
    /// Checks historical visibility and the original deletion instant after repeated requests.
    /// </summary>
    [Fact]
    public async Task SoftDeletePreservesTermHistory()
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
        var create = new CreateTerm.Handler(factory);
        var created = await create.Handle(new CreateTerm.Command { Name = "Atlas" }, ct);
        var delete = new DeleteTerm.Handler(factory);
        var reads = new TermReadService(context);
        var command = new DeleteTerm.Command(created.Value);
        Assert.False((await delete.Handle(new DeleteTerm.Command(Guid.NewGuid()), ct)).IsSuccess);
        Assert.True((await delete.Handle(command, ct)).IsSuccess);
        var deletedAt = (await context.Terms.AsNoTracking().SingleAsync(ct)).DeletedAt;
        Assert.NotNull(deletedAt);
        Assert.True((await delete.Handle(command, ct)).IsSuccess);
        Assert.Equal(deletedAt, (await context.Terms.AsNoTracking().SingleAsync(ct)).DeletedAt);
        Assert.Null(await reads.FindAsync(created.Value, ct));
        Assert.Empty(await reads.GetAsOfPageAsync(deletedAt.Value, 1, 25, ct));

        var version = await context.TermVersions.SingleAsync(ct);
        var previous = await reads.FindAsync(created.Value, ct, version.RecordedAt);
        Assert.NotNull(previous);
        Assert.Equal(version.ArchiveId, previous.ArchiveId);
        Assert.Equal("Atlas", previous.Name);
    }
}
