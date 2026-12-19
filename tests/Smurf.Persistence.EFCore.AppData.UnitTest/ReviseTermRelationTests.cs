using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Checks term relation revisions on migrated SQLite.
/// </summary>
public sealed class ReviseTermRelationTests
{
    /// <summary>
    /// Preserves direction and earlier snapshots and rejects invalid or stale revisions.
    /// </summary>
    [Fact]
    public async Task RevisesDescriptionAndPreservesHistory()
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
        var now = DateTimeOffset.UtcNow;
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
        var handler = new ReviseTermRelation.Handler(factory);

        Task<ReviseTermRelation.Outcome> Revise(Guid id, Guid archiveId, string description = " contains ") =>
            handler.Handle(new(id, new(archiveId, description)), ct);

        Assert.NotNull((await Revise(first.Id, Guid.Empty)).Error);
        Assert.NotNull((await Revise(first.Id, first.ArchiveId, " ")).Error);
        Assert.True((await Revise(Guid.NewGuid(), first.ArchiveId)).Missing);
        var saved = (await Revise(first.Id, first.ArchiveId)).Relation;
        Assert.NotNull(saved);
        Assert.Equal(first.Id, saved.Id);
        Assert.NotEqual(first.ArchiveId, saved.ArchiveId);
        Assert.True((await Revise(first.Id, first.ArchiveId, "stale")).Conflict);
        var current = await context.TermRelationVersions.SingleAsync(v => v.ArchiveId == saved.ArchiveId, ct);
        var reads = new TermReadService(context);
        var before = Assert.Single((await reads.FindRelationsAsync(subject.Id, current.RecordedAt.AddTicks(-1), ct))!);
        Assert.Equal(first.ArchiveId, before.ArchiveId);
        Assert.Equal("lists", before.Description);
        var after = Assert.Single((await reads.FindRelationsAsync(target.Id, current.RecordedAt, ct))!);
        Assert.Equal(new TermRelationDto(first.Id, saved.ArchiveId, subject.Id, target.Id,
            "contains", "Atlas", "Map"), after);

        var delete = new DeleteTermRelation.Handler(factory);
        Assert.True((await delete.Handle(new(first.Id), ct)).IsSuccess);
        Assert.True((await Revise(first.Id, saved.ArchiveId)).Missing);
        Assert.Equal(2, await context.TermRelationVersions.CountAsync(ct));
    }
}
