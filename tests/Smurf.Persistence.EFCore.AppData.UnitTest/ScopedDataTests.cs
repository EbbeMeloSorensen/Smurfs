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
/// Verifies native data tools across independent and combined scopes.
/// </summary>
public sealed class ScopedDataTests
{
    /// <summary>
    /// Checks round trips, scope isolation and rollback when the glossary write fails.
    /// </summary>
    [Fact]
    public async Task IsolatesScopesAndRestoresHistoryAtomically()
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
        var check = new CheckEncyclopedia.Handler(reads);
        var now = DateTimeOffset.UtcNow;
        var start = now.AddDays(-2);
        var term = new Term { CreatedAt = start };
        context.TermVersions.AddRange(
            new TermVersion(term, Guid.NewGuid(), now) { RecordedAt = start, Name = "Old" },
            new TermVersion(term) { RecordedAt = now, Name = "New", Description = "Changed" },
            new TermVersion(new Term(Guid.NewGuid(), now) { CreatedAt = start }) { RecordedAt = start, Name = "Deleted" });
        context.PersonVersions.Add(new PersonVersion(new Person { CreatedAt = start })
        {
            RecordedAt = start,
            FirstName = "Ada",
            ValidFrom = new DateOnly(2000, 1, 1)
        });
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var people = await reads.ExportAsync(ct);
        var glossary = await reads.ExportAsync(ct, DataScope.Glossary);
        var all = await reads.ExportAsync(ct, DataScope.Entire);
        Assert.Null(people.Terms);
        Assert.Empty(glossary.People);
        Assert.Equal(2, glossary.Terms?.Count);
        Assert.Equal(3, all.TermVersions?.Count);
        Assert.Single(all.People);
        var report = await check.Handle(new(DataScope.Entire), ct);
        Assert.Equal(1, report.Terms);
        Assert.Equal(1, report.TermVersions);
        Assert.Equal(1, report.People);
        Assert.Equal(0, (await check.Handle(new(DataScope.Glossary), ct)).People);
        Assert.Equal(0, (await check.Handle(new(), ct)).Terms);
        Assert.NotEmpty((await restore.Handle(new(all, true, DataScope.Glossary), ct)).Issues);
        Assert.NotEmpty((await restore.Handle(new(people, true, DataScope.Entire), ct)).Issues);
        Assert.NotEmpty((await restore.Handle(new(glossary, false), ct)).Issues);
        var invalid = glossary with { TermVersions = [] };
        Assert.NotEmpty((await restore.Handle(new(invalid, true, DataScope.Glossary), ct)).Issues);

        Assert.NotNull(glossary.TermVersions);
        var broken = glossary.TermVersions.ToArray();
        broken[0] = broken[0] with { Name = " ", TermId = Guid.NewGuid() };
        var rejected = await restore.Handle(new(glossary with { TermVersions = broken }, true, DataScope.Glossary), ct);
        Assert.Contains(rejected.Issues, issue => issue.Collection == "termVersions" && issue.Row == 1);

        await clear.Handle(new(DataScope.Glossary), ct);
        Assert.Single(await context.People.ToArrayAsync(ct));
        Assert.False(await context.Terms.AnyAsync(ct));
        Assert.True((await restore.Handle(new(all, false, DataScope.Entire), ct)).TargetNotEmpty);
        Assert.False((await restore.Handle(new(glossary, true, DataScope.Glossary), ct)).TargetNotEmpty);
        Assert.False(await context.Terms.AnyAsync(ct));
        Assert.True((await restore.Handle(new(glossary, false, DataScope.Glossary), ct)).Restored);
        Assert.True((await restore.Handle(new(glossary, false, DataScope.Glossary), ct)).TargetNotEmpty);
        await clear.Handle(new(), ct);
        Assert.Equal(3, await context.TermVersions.CountAsync(ct));
        Assert.True((await restore.Handle(new(people, false), ct)).Restored);

        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER FailClear BEFORE DELETE ON Terms BEGIN SELECT RAISE(ABORT, 'stop'); END;", ct);
        await Assert.ThrowsAsync<SqliteException>(() => clear.Handle(new(DataScope.Entire), ct));
        Assert.Single(await context.People.ToArrayAsync(ct));
        Assert.Equal(3, await context.TermVersions.CountAsync(ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER FailClear", ct);
        var removed = await clear.Handle(new(DataScope.Entire), ct);
        Assert.Equal(2, removed.Terms);
        Assert.Equal(1, removed.People);
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER FailRestore BEFORE INSERT ON TermVersions BEGIN SELECT RAISE(ABORT, 'stop'); END;", ct);
        await Assert.ThrowsAsync<DbUpdateException>(() => restore.Handle(new(all, false, DataScope.Entire), ct));
        Assert.False(await context.People.AnyAsync(ct));
        Assert.False(await context.Terms.AnyAsync(ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER FailRestore", ct);
        Assert.True((await restore.Handle(new(all, false, DataScope.Entire), ct)).Restored);
        Assert.Equal(JsonSerializer.Serialize(all), JsonSerializer.Serialize(await reads.ExportAsync(ct, DataScope.Entire)));
    }
}
