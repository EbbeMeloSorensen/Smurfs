using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies directed term relations at transaction-time boundaries on migrated SQLite.
/// </summary>
public sealed class TermRelationReadTests
{
    /// <summary>
    /// Checks both directions, stable pages, historical names, corrected wording and deletions.
    /// </summary>
    [Fact]
    public async Task PagesVisibleAssertionsWithBothTermNames()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);
        var start = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var change = start.AddTicks(12345);
        var deleted = start.AddDays(1);
        var atlas = new Term { CreatedAt = start };
        var map = new Term(Guid.NewGuid(), deleted) { CreatedAt = start };
        context.TermVersions.AddRange(
            new TermVersion(atlas) { RecordedAt = start, Name = "Atlas" },
            new TermVersion(map, Guid.NewGuid(), change) { RecordedAt = start, Name = "Chart" },
            new TermVersion(map) { RecordedAt = change, Name = "Map" });
        var relation = new TermRelation(Guid.NewGuid(), deleted.AddHours(-1)) { CreatedAt = start };
        var first = new TermRelationVersion(relation, Guid.NewGuid(), change)
        {
            SubjectTermId = atlas.Id,
            ObjectTermId = map.Id,
            Description = "lists",
            RecordedAt = start
        };
        var revised = new TermRelationVersion(relation)
        {
            SubjectTermId = atlas.Id,
            ObjectTermId = map.Id,
            Description = "contains",
            RecordedAt = change
        };
        var incoming = new TermRelationVersion(new TermRelation { CreatedAt = change })
        {
            SubjectTermId = map.Id,
            ObjectTermId = atlas.Id,
            Description = "appears in",
            RecordedAt = change
        };
        context.TermRelationVersions.AddRange(first, revised, incoming);
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var reads = new TermReadService(context);
        Assert.Null(await reads.FindRelationsAsync(atlas.Id, start.AddTicks(-1), ct));
        var previous = Assert.Single((await reads.FindRelationsAsync(map.Id, change.AddTicks(-1), ct))!);
        Assert.Equal(first.ArchiveId, previous.ArchiveId);
        Assert.Equal("Chart", previous.ObjectName);
        Assert.Equal("lists", previous.Description);

        var handler = new ListTermRelations.Handler(reads);
        var parameters = new ListTermRelations.RelationParams { KnownAt = change.ToOffset(TimeSpan.FromHours(2)), PageSize = 1 };
        var query = new ListTermRelations.Query(atlas.Id, parameters);
        var page = (await handler.Handle(query, ct))?.Value;
        Assert.NotNull(page);
        Assert.Equal(2, page.TotalCount);
        parameters.PageNumber = 2;
        var second = (await handler.Handle(query, ct))?.Value;
        Assert.NotNull(second);
        var rows = new[] { Assert.Single(page), Assert.Single(second) };
        var current = Assert.Single(rows, row => row.Id == relation.Id);
        Assert.Equal(new TermRelationDto(relation.Id, revised.ArchiveId, atlas.Id, map.Id,
            "contains", "Atlas", "Map"), current);
        Assert.Contains(rows, row => row.ArchiveId == incoming.ArchiveId && row.SubjectName == "Map");
        parameters.PageNumber = 0;
        Assert.False((await handler.Handle(query, ct))!.IsSuccess);
        var remaining = await reads.FindRelationsAsync(atlas.Id, deleted.AddHours(-1), ct);
        Assert.Equal(incoming.ArchiveId, Assert.Single(remaining!).ArchiveId);
        Assert.Empty((await reads.FindRelationsAsync(atlas.Id, deleted, ct))!);
        Assert.Null(await reads.FindRelationsAsync(map.Id, deleted, ct));
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
