using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Checks term relationship persistence on migrated SQLite.
/// </summary>
public sealed class TermRelationRepositoryTests
{
    /// <summary>
    /// Verifies participant checks, stale corrections, cascading soft deletion and native round trips.
    /// </summary>
    [Fact]
    public async Task PersistsTermRelationshipsAcrossRevisionsDeletionAndRestore()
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
        var clear = new ClearEncyclopedia.Handler(factory);
        var restore = new ImportEncyclopedia.Handler(factory);
        var reads = new PersonReadService(context);
        var now = DateTimeOffset.UtcNow;
        var start = now.AddDays(-2);
        var subject = new Term { CreatedAt = start };
        var other = new Term { CreatedAt = start };
        context.TermVersions.AddRange(new TermVersion(subject) { RecordedAt = start, Name = "Atlas" },
            new TermVersion(other) { RecordedAt = start, Name = "Map" });
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();
        var relation = new TermRelation { CreatedAt = start };
        TermRelationVersion Assertion(Guid target, DateTimeOffset recorded) => new(relation)
        {
            SubjectTermId = subject.Id,
            ObjectTermId = target,
            Description = recorded == start ? "contains" : "includes",
            RecordedAt = recorded
        };

        await using var unit = factory.CreateUnitOfWork();
        var terms = unit.Terms;
        Assert.False(await terms.TryCreateRelationAsync(Assertion(subject.Id, start), ct));
        Assert.False(await terms.TryCreateRelationAsync(Assertion(Guid.NewGuid(), start), ct));
        var first = Assertion(other.Id, start);
        Assert.True(await terms.TryCreateRelationAsync(first, ct));
        var next = Assertion(other.Id, start.AddDays(1));
        Assert.False(await terms.ReplaceRelationAsync(first.ArchiveId, Assertion(other.Id, start), ct));
        Assert.True(await terms.ReplaceRelationAsync(first.ArchiveId, next, ct));
        Assert.False(await terms.ReplaceRelationAsync(first.ArchiveId, Assertion(other.Id, now), ct));
        Assert.Equal(next.ArchiveId, (await terms.FindCurrentRelationAsync(relation.Id, ct))?.ArchiveId);
        Assert.Equal(next.RecordedAt, (await context.TermRelationVersions.SingleAsync(v => v.ArchiveId == first.ArchiveId, ct)).SupersededAt);
        var second = new TermRelation { CreatedAt = start };
        Assert.True(await terms.TryCreateRelationAsync(new TermRelationVersion(second)
        {
            RecordedAt = start,
            SubjectTermId = other.Id,
            ObjectTermId = subject.Id,
            Description = "appears in"
        }, ct));
        Assert.True(await terms.SoftDeleteRelationAsync(second.Id, start.AddHours(1), ct));
        Assert.Null(await terms.FindCurrentRelationAsync(second.Id, ct));
        Assert.NotNull(await terms.FindCurrentRelationAsync(relation.Id, ct));
        Assert.True(await terms.SoftDeleteAsync(other.Id, now, ct));
        Assert.Null(await terms.FindCurrentRelationAsync(relation.Id, ct));
        Assert.True(await terms.SoftDeleteRelationAsync(relation.Id, now.AddHours(1), ct));
        Assert.Equal(now, (await context.TermRelations.AsNoTracking().SingleAsync(row => row.Id == relation.Id, ct)).DeletedAt);
        Assert.False(await terms.TryCreateRelationAsync(Assertion(other.Id, start), ct));
        Assert.Null((await reads.ExportAsync(ct, DataScope.Places)).TermRelations);

        foreach (var selection in new[] { DataScope.Glossary, DataScope.Entire })
        {
            var snapshot = await reads.ExportAsync(ct, selection);
            Assert.Equal(6, snapshot.FormatVersion);
            Assert.Equal(3, snapshot.TermRelationVersions?.Count);
            var counts = await clear.Handle(new(selection), ct);
            Assert.Equal(2, counts.TermRelations);
            Assert.Equal(3, counts.TermRelationVersions);
            var invalid = snapshot with { TermRelations = [] };
            Assert.NotEmpty((await restore.Handle(new(invalid, true, selection), ct)).Issues);
            var json = JsonSerializer.Serialize(snapshot, JsonSerializerOptions.Web);
            var input = JsonSerializer.Deserialize<EncyclopediaExport>(json, JsonSerializerOptions.Web)!;
            var preview = await restore.Handle(new(input, true, selection), ct);
            Assert.Empty(preview.Issues);
            Assert.Equal(2, preview.Received.TermRelations);
            Assert.Equal(3, preview.Received.TermRelationVersions);
            var result = await restore.Handle(new(input, false, selection), ct);
            Assert.True(result.Restored);
            Assert.Equal(preview.Received, result.Received);
            Assert.Equal(JsonSerializer.Serialize(snapshot), JsonSerializer.Serialize(await reads.ExportAsync(ct, selection)));
        }
    }
}
