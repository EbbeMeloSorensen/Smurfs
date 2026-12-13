using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises the Encyclopedia read queries on a migrated SQLite database.
/// </summary>
public sealed class PersonReadServiceTests
{
    /// <summary>
    /// Verifies version selection, filtering, ordering, page boundaries, and missing profiles.
    /// </summary>
    [Fact]
    public async Task ReadsSelectedProfilesWithFilteringSortingAndPaging()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);

        var now = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var date = new DateOnly(2020, 1, 1);
        var ada = new Person { CreatedAt = now };
        var grace = new Person { CreatedAt = now.AddMilliseconds(1) };
        var supersededOnly = new Person { CreatedAt = now };
        var old = new PersonVersion(ada) { RecordedAt = now, ValidFrom = date, FirstName = "Old name" };
        var winner = new PersonVersion(ada)
        {
            RecordedAt = now,
            ValidFrom = date.AddDays(1),
            ValidTo = date.AddYears(1),
            FirstName = "Ada",
            Surname = "Lovelace",
            Nickname = "Analyst",
            Category = "Example category",
            Description = "Example description",
            Gender = Gender.Female
        };
        var superseded = new PersonVersion(ada)
        {
            RecordedAt = now,
            ValidFrom = date.AddYears(1),
            FirstName = "Superseded"
        };
        var graceVersion = new PersonVersion(grace)
        {
            RecordedAt = now,
            ValidFrom = date,
            FirstName = "Grace",
            Surname = "Hopper"
        };
        var invisible = new PersonVersion(supersededOnly) { RecordedAt = now, ValidFrom = date };
        context.PersonVersions.AddRange(old, winner, superseded, graceVersion, invisible);
        context.Entry(superseded).Property(version => version.SupersededAt).CurrentValue = now;
        context.Entry(invisible).Property(version => version.SupersededAt).CurrentValue = now;
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var service = new PersonReadService(context);
        var validOn = date.AddDays(10);
        var alphabetical = await service.GetAsOfPageAsync(validOn, now, 1, 1, false, ct);
        Assert.Equal(2, alphabetical.TotalCount);
        Assert.Equal(ada.Id, Assert.Single(alphabetical).Id);
        var secondPage = await service.GetAsOfPageAsync(validOn, now, 2, 1, false, ct);
        Assert.Equal(grace.Id, Assert.Single(secondPage).Id);
        var newest = await service.GetAsOfPageAsync(validOn, now, 1, 1, false, ct, newestFirst: true);
        Assert.Equal(grace.Id, Assert.Single(newest).Id);
        var fullName = await service.GetAsOfPageAsync(validOn, now, 1, 5, false, ct, name: "  ADA LOVELACE ");
        Assert.Equal(1, fullName.TotalCount);
        Assert.Equal(winner.ArchiveId, Assert.Single(fullName).ArchiveId);
        Assert.Single(await service.GetAsOfPageAsync(validOn, now, 1, 5, false, ct, name: "analyst"));
        var handler = new ListPeople.Handler(service);
        var firstAndLast = await handler.Handle(new ListPeople.Query(new PeopleParams { ValidOn = validOn, KnownAt = now, FullName = "ada lovelace" }), ct);
        Assert.Equal(ada.Id, Assert.Single(firstAndLast.Value!).Id);
        var nicknameOnly = await handler.Handle(new ListPeople.Query(new PeopleParams { ValidOn = validOn, KnownAt = now, FullName = "analyst" }), ct);
        Assert.Empty(nicknameOnly.Value!);
        Assert.Empty(await service.GetAsOfPageAsync(validOn, now, 1, 5, false, ct, name: "Old name"));
        Assert.Empty(await service.GetAsOfPageAsync(validOn, now, 1, 5, false, ct, name: "%"));
        var beyondEnd = await service.GetAsOfPageAsync(validOn, now, int.MaxValue, 100, false, ct);
        Assert.Empty(beyondEnd);
        Assert.Equal(2, beyondEnd.TotalCount);

        var detail = await service.FindAsync(ada.Id, ct, validOn, now);
        Assert.NotNull(detail);
        Assert.Equal(winner.ArchiveId, detail.ArchiveId);
        Assert.Equal(winner.ValidTo, detail.ValidTo);
        Assert.Equal(Gender.Female, detail.Gender);
        Assert.Equal(winner.Category, detail.Category);
        Assert.Equal(winner.Description, detail.Description);
        Assert.Null(await service.FindAsync(supersededOnly.Id, ct));
        Assert.Null(await service.FindAsync(Guid.NewGuid(), ct));
        Assert.Empty(context.ChangeTracker.Entries());

        var listHandler = new ListPeople.Handler(service);
        var invalidPage = await listHandler.Handle(new ListPeople.Query(new PeopleParams { PageNumber = 0 }), ct);
        var invalidSort = await listHandler.Handle(new ListPeople.Query(new PeopleParams { Sorting = "bad" }), ct);
        Assert.False(invalidPage.IsSuccess);
        Assert.False(invalidSort.IsSuccess);
    }
}
