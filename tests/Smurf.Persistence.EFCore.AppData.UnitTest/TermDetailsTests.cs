using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies glossary detail reads across transaction-time boundaries.
/// </summary>
public sealed class TermDetailsTests
{
    /// <summary>
    /// Selects the recorded version by stable ID and hides terms outside their recorded lifetime.
    /// </summary>
    [Fact]
    public async Task FindsTermAtKnowledgeInstant()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);
        var start = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var revised = start.AddTicks(12345);
        var deleted = start.AddDays(1);
        var term = new Term(Guid.NewGuid(), deleted) { CreatedAt = start };
        var first = new TermVersion(term, Guid.NewGuid(), revised) { RecordedAt = start, Name = "Map" };
        var second = new TermVersion(term) { RecordedAt = revised, Name = "Atlas", Description = "Maps" };
        context.TermVersions.AddRange(first, second);
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var handler = new TermDetails.Handler(new TermReadService(context));
        Assert.False((await handler.Handle(new TermDetails.Query(term.Id, start.AddTicks(-1)), ct)).IsSuccess);
        Assert.False((await handler.Handle(new TermDetails.Query(first.ArchiveId, start), ct)).IsSuccess);
        var original = (await handler.Handle(new TermDetails.Query(term.Id, revised.AddTicks(-1)), ct)).Value;
        Assert.NotNull(original);
        Assert.Equal(first.ArchiveId, original.ArchiveId);
        Assert.Equal("Map", original.Name);
        var query = new TermDetails.Query(term.Id, revised.ToOffset(TimeSpan.FromHours(2)));
        var current = (await handler.Handle(query, ct)).Value;
        Assert.NotNull(current);
        Assert.Equal(term.Id, current.Id);
        Assert.Equal(second.ArchiveId, current.ArchiveId);
        Assert.Equal("Maps", current.Description);
        Assert.False((await handler.Handle(new TermDetails.Query(term.Id, deleted), ct)).IsSuccess);
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
