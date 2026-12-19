using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises transaction-time term persistence on a migrated SQLite database.
/// </summary>
public sealed class TermRepositoryTests
{
    /// <summary>
    /// Checks staged creation, replacement, stale writes and repeated soft deletion across sessions.
    /// </summary>
    [Fact]
    public async Task RevisionsPreserveHistoryAndDeletionHidesTheTerm()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        var ct = CancellationToken.None;
        var start = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var term = new Term { CreatedAt = start };
        var first = new TermVersion(term) { RecordedAt = start, Name = "Atlas" };
        await using var reader = new SqliteDataContext(options);
        await reader.Database.MigrateAsync(ct);
        await using (var creation = new UnitOfWork(new SqliteDataContext(options)))
        {
            await creation.Terms.AddAsync(first, ct);
            Assert.False(await reader.Terms.AnyAsync(ct));
            await creation.CompleteAsync(ct);
        }

        await using var session = new UnitOfWork(new SqliteDataContext(options));
        var terms = session.Terms;
        Assert.True(await terms.IsActiveAsync(term.Id, ct));
        var original = await terms.FindLatestVersionAsync(term.Id, ct);
        Assert.NotNull(original);
        Assert.Equal(term.Id, original.Term.Id);
        Assert.Null(original.Description);
        Assert.Null(original.Category);
        Assert.Null(original.Source);
        var revision = new TermVersion(original.Term)
        {
            RecordedAt = start.AddDays(1),
            Name = "World atlas",
            Description = "A collection of maps",
            Category = "Geography",
            Source = "Library catalogue"
        };
        Assert.True(await terms.ReplaceVersionAsync(first.ArchiveId, revision, ct));
        var current = await terms.FindLatestVersionAsync(term.Id, ct);
        Assert.NotNull(current);
        Assert.Equal(revision.ArchiveId, current.ArchiveId);
        Assert.Equal(revision.Name, current.Name);
        Assert.Equal(revision.Description, current.Description);
        var stored = await reader.TermVersions.AsNoTracking().SingleAsync(row => row.ArchiveId == revision.ArchiveId, ct);
        Assert.Equal(revision.Category, stored.Category);
        Assert.Equal(revision.Source, stored.Source);
        var stale = new TermVersion(original.Term) { RecordedAt = start.AddDays(2), Name = "Stale" };
        Assert.False(await terms.ReplaceVersionAsync(first.ArchiveId, stale, ct));
        Assert.False(await terms.ReplaceVersionAsync(revision.ArchiveId, first, ct));

        var deletedAt = start.AddDays(3);
        Assert.True(await terms.SoftDeleteAsync(term.Id, deletedAt, ct));
        Assert.True(await terms.SoftDeleteAsync(term.Id, deletedAt.AddDays(1), ct));
        Assert.False(await terms.SoftDeleteAsync(Guid.NewGuid(), deletedAt, ct));
        Assert.False(await terms.IsActiveAsync(term.Id, ct));
        Assert.Null(await terms.FindLatestVersionAsync(term.Id, ct));
        Assert.False(await terms.ReplaceVersionAsync(revision.ArchiveId, stale, ct));
        Assert.Equal(deletedAt, (await reader.Terms.SingleAsync(ct)).DeletedAt);
        var history = await reader.TermVersions.ToListAsync(ct);
        Assert.Equal(2, history.Count);
        Assert.Equal(revision.RecordedAt, history.Single(row => row.ArchiveId == first.ArchiveId).SupersededAt);
        Assert.Equal(DateTimeOffset.MaxValue, history.Single(row => row.ArchiveId == revision.ArchiveId).SupersededAt);
    }

    /// <summary>
    /// Ensures a term cannot have two current versions or lose its identity while history exists.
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
        var term = new Term { CreatedAt = now };
        context.TermVersions.Add(new TermVersion(term) { RecordedAt = now, Name = "Atlas" });
        await context.SaveChangesAsync();
        context.TermVersions.Add(new TermVersion(term) { RecordedAt = now.AddDays(1), Name = "Duplicate" });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        await Assert.ThrowsAsync<SqliteException>(() => context.Terms.ExecuteDeleteAsync());
        Assert.Equal(1, await context.TermVersions.CountAsync());
    }
}
