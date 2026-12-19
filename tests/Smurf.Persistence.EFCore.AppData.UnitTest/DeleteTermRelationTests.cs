using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Checks term relation deletion on migrated SQLite.
/// </summary>
public sealed class DeleteTermRelationTests
{
    /// <summary>
    /// Checks repeated deletion, current visibility and historical reads from both terms.
    /// </summary>
    [Fact]
    public async Task SoftDeletePreservesTermRelationHistory()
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
        var now = DateTimeOffset.UtcNow.AddDays(-1);
        var subject = new Term { CreatedAt = now };
        var target = new Term { CreatedAt = now };
        context.TermVersions.AddRange(
            new TermVersion(subject) { RecordedAt = now, Name = "Atlas" },
            new TermVersion(target) { RecordedAt = now, Name = "Map" });
        await context.SaveChangesAsync(ct);
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var created = await new CreateTermRelation.Handler(factory).Handle(new()
        {
            SubjectTermId = subject.Id,
            ObjectTermId = target.Id,
            Description = "lists"
        }, ct);
        var first = created.Value;
        Assert.NotNull(first);
        var handler = new DeleteTermRelation.Handler(factory);
        Assert.False((await handler.Handle(new(first.ArchiveId), ct)).IsSuccess);
        Assert.True((await handler.Handle(new(first.Id), ct)).IsSuccess);
        var deletedAt = (await context.TermRelations.AsNoTracking().SingleAsync(ct)).DeletedAt;
        Assert.NotNull(deletedAt);
        Assert.True((await handler.Handle(new(first.Id), ct)).IsSuccess);
        Assert.Equal(deletedAt, (await context.TermRelations.AsNoTracking().SingleAsync(ct)).DeletedAt);

        var reads = new TermReadService(context);
        var version = await context.TermRelationVersions.SingleAsync(ct);
        foreach (var id in new[] { subject.Id, target.Id })
        {
            Assert.NotNull(await reads.FindAsync(id, ct));
            Assert.Empty((await reads.FindRelationsAsync(id, deletedAt.Value, ct))!);
            var prior = await reads.FindRelationsAsync(id, version.RecordedAt, ct);
            Assert.Equal(first.ArchiveId, Assert.Single(prior!).ArchiveId);
        }
    }
}
