using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies prospective profile replacement through the migrated SQLite model.
/// </summary>
public sealed class ProspectivePersonUpdateTests
{
    /// <summary>
    /// Checks rollback, history, validity boundaries, and stale archive IDs.
    /// </summary>
    [Theory]
    [InlineData(-30, true)]
    [InlineData(-10, false)]
    public async Task SplitsOnlyTheLatestVersionAndPreservesHistory(int latestStartOffset, bool withBounds)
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
        var before = DateTimeOffset.UtcNow.AddDays(-1);
        var today = DateOnly.FromDateTime(before.UtcDateTime).AddDays(1);
        var latestStart = today.AddDays(latestStartOffset);
        var effective = latestStart.AddDays(10);
        var end = latestStart.AddYears(1);

        DateOnly? birth = withBounds ? effective.AddDays(-2) : null;
        DateOnly? death = withBounds ? effective : null;
        var person = new Person { CreatedAt = before };
        var original = new PersonVersion(person)
        {
            RecordedAt = before,
            ValidFrom = today.AddYears(-1),
            ValidTo = latestStart,
            FirstName = "Ada",
            City = "Original",
            Nickname = "Former nickname"
        };
        var scheduled = new PersonVersion(person)
        {
            RecordedAt = before,
            ValidFrom = latestStart,
            ValidTo = end,
            FirstName = "Ada",
            City = "Latest",
            Nickname = "Latest nickname",
            LatestPossibleBirthDate = birth,
            EarliestPossibleDeathDate = death
        };
        context.PersonVersions.AddRange(original, scheduled);
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var handler = new ProspectivePersonUpdate.Handler(factory);
        ProspectivePersonUpdate.ProfileRequest Request(Guid archiveId, DateOnly date, string city) => new()
        {
            ExpectedArchiveId = archiveId,
            ValidFrom = date,
            City = city,
            FirstName = "Ada"
        };

        Assert.True((await handler.Handle(new(Guid.NewGuid(), Request(original.ArchiveId, effective, "New")), ct)).MissingPerson);
        Assert.NotNull((await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, latestStart.AddDays(-1), "New")), ct)).Error);
        Assert.NotNull((await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, latestStart, "New")), ct)).Error);
        Assert.NotNull((await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, end, "New")), ct)).Error);
        var future = await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, today.AddDays(1), "New")), ct);
        Assert.Equal("ValidFrom must be on or before today's UTC date.", future.Error);
        Assert.Null(future.Version);
        Assert.NotNull((await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, DateOnly.MaxValue, "New")), ct)).Error);
        Assert.True((await handler.Handle(new(person.Id, Request(original.ArchiveId, effective, "New")), ct)).Conflict);
        Assert.True((await handler.Handle(new(person.Id, Request(Guid.NewGuid(), effective, "New")), ct)).Conflict);

        if (withBounds)
        {
            foreach (var date in new[] { effective.AddDays(-3), effective.AddDays(-2) })
            {
                var tooEarly = await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, date, "New")), ct);
                Assert.Contains("after LatestPossibleBirthDate", tooEarly.Error);
            }

            var tooLate = await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, effective.AddDays(1), "New")), ct);
            Assert.Contains("on or before EarliestPossibleDeathDate", tooLate.Error);
        }

        var unchanged = await handler.Handle(new(person.Id, new()
        {
            ExpectedArchiveId = scheduled.ArchiveId,
            ValidFrom = effective,
            FirstName = scheduled.FirstName,
            City = scheduled.City,
            Nickname = scheduled.Nickname
        }), ct);
        Assert.Contains("Change at least one profile field", unchanged.Error);
        Assert.Equal(2, await context.PersonVersions.CountAsync(ct));

        await context.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectProfileInsert BEFORE INSERT ON PersonVersions
            WHEN NEW.City = 'Reject'
            BEGIN SELECT RAISE(ABORT, 'test rollback'); END;
            """, ct);
        await Assert.ThrowsAsync<DbUpdateException>(
            () => handler.Handle(new(person.Id, Request(scheduled.ArchiveId, effective, "Reject")), ct));
        Assert.Equal(2, await context.PersonVersions.CountAsync(ct));
        Assert.Equal(DateTimeOffset.MaxValue, await context.PersonVersions.Where(row => row.ArchiveId == scheduled.ArchiveId)
            .Select(row => row.SupersededAt).SingleAsync(ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectProfileInsert", ct);

        var outcome = await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, effective, "New")), ct);
        Assert.NotNull(outcome.Version);
        var reads = new PersonReadService(context);
        var history = await reads.FindAsync(person.Id, ct, effective, before);
        Assert.Equal(scheduled.ArchiveId, history?.ArchiveId);
        Assert.Equal(end, history?.ValidTo);
        var prefix = await reads.FindAsync(person.Id, ct, effective.AddDays(-1));
        Assert.Equal("Latest", prefix?.City);
        Assert.Equal("Latest nickname", prefix?.Nickname);
        Assert.Equal(effective, prefix?.ValidTo);
        var replacement = await reads.FindAsync(person.Id, ct, effective);
        Assert.Equal(outcome.Version.ArchiveId, replacement?.ArchiveId);
        Assert.Equal("New", replacement?.City);
        Assert.Null(replacement?.Nickname);
        Assert.Equal(end, replacement?.ValidTo);
        Assert.Equal(original.ArchiveId, (await reads.FindAsync(person.Id, ct, latestStart.AddDays(-1)))?.ArchiveId);
        Assert.Equal("New", (await reads.FindAsync(person.Id, ct))?.City);
        Assert.Equal(4, await context.PersonVersions.CountAsync(ct));

        Assert.True((await handler.Handle(new(person.Id, Request(scheduled.ArchiveId, effective, "Stale")), ct)).Conflict);
        var atStart = await handler.Handle(new(person.Id, Request(outcome.Version.ArchiveId, effective, "Changed")), ct);
        Assert.Null(atStart.Version);
        Assert.NotNull(atStart.Error);
        Assert.Equal(4, await context.PersonVersions.CountAsync(ct));
        Assert.Equal("New", (await reads.FindAsync(person.Id, ct, effective))?.City);

        var timeline = await reads.FindVersionsAsync(person.Id, ct);
        Assert.NotNull(timeline);
        Assert.Equal(new[] { original.ArchiveId, prefix!.ArchiveId, outcome.Version.ArchiveId },
            timeline.Select(version => version.ArchiveId));
        Assert.Equal(new[] { original.ValidFrom, latestStart, effective },
            timeline.Select(version => version.ValidFrom!.Value));
        Assert.Equal(before, timeline[0].RecordedAt);
        Assert.Equal(replacement?.RecordedAt, timeline[2].RecordedAt);
        Assert.Equal("Latest nickname", timeline[1].Nickname);
        Assert.Null(await reads.FindVersionsAsync(Guid.NewGuid(), ct));
        await context.People.Where(row => row.Id == person.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.DeletedAt, DateTimeOffset.UtcNow), ct);
        Assert.Null(await reads.FindVersionsAsync(person.Id, ct));

        var empty = new Person { CreatedAt = before };
        context.People.Add(empty);
        await context.SaveChangesAsync(ct);
        Assert.Empty((await reads.FindVersionsAsync(empty.Id, ct))!);
    }
}
