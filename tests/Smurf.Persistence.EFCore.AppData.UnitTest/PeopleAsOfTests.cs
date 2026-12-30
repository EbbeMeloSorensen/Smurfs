using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises both as-of coordinates and lifespan filtering through SQLite.
/// </summary>
public sealed class PeopleAsOfTests
{
    /// <summary>
    /// Verifies profile revisions, lifespan evidence, deletion history, and filtered pagination.
    /// </summary>
    [Fact]
    public async Task ReadsPeopleAtBothTimesAndFiltersByLifespan()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        await context.Database.MigrateAsync();
        var ct = CancellationToken.None;

        var firstRecorded = new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var corrected = firstRecorded.AddTicks(12345);
        var deleted = corrected.AddHours(1);
        var validOn = new DateOnly(1990, 1, 1);
        var person = new Person { CreatedAt = firstRecorded.AddYears(-1) };
        var old = new PersonVersion(person)
        {
            RecordedAt = firstRecorded,
            ValidFrom = new DateOnly(1980, 1, 1),
            FirstName = "Previous",
            LatestPossibleBirthDate = new DateOnly(1970, 1, 1),
            EarliestPossibleDeathDate = new DateOnly(2000, 1, 1)
        };
        var next = new PersonVersion(person)
        {
            RecordedAt = corrected,
            ValidFrom = old.ValidFrom,
            FirstName = "Corrected",
            LatestPossibleBirthDate = new DateOnly(1970, 1, 1)
        };
        var unknown = new PersonVersion(new Person { CreatedAt = firstRecorded })
        {
            RecordedAt = firstRecorded,
            ValidFrom = new DateOnly(1900, 1, 1),
            FirstName = "Unknown"
        };
        var dead = new PersonVersion(new Person { CreatedAt = firstRecorded })
        {
            RecordedAt = firstRecorded,
            ValidFrom = new DateOnly(1900, 1, 1),
            FirstName = "Dead",
            ValidTo = validOn
        };
        var future = new PersonVersion(new Person { CreatedAt = firstRecorded })
        {
            RecordedAt = firstRecorded,
            ValidFrom = new DateOnly(2030, 1, 1),
            ValidTo = new DateOnly(2031, 1, 1),
            FirstName = "Future"
        };
        var firstWindowRecorded = firstRecorded.AddYears(1);
        var secondWindowRecorded = firstWindowRecorded.AddDays(1);
        var ancestor = new Person { CreatedAt = firstWindowRecorded };
        var earlier = new PersonVersion(ancestor)
        {
            RecordedAt = firstWindowRecorded,
            ValidFrom = new DateOnly(1800, 1, 1),
            ValidTo = new DateOnly(1850, 1, 1),
            FirstName = "Earlier"
        };
        var later = new PersonVersion(ancestor)
        {
            RecordedAt = secondWindowRecorded,
            ValidFrom = new DateOnly(1900, 1, 1),
            ValidTo = new DateOnly(1980, 1, 1),
            FirstName = "Later"
        };
        context.PersonVersions.AddRange(old, next, unknown, dead, future, earlier, later);
        context.Entry(old).Property(version => version.SupersededAt).CurrentValue = corrected;
        context.Entry(person).Property(identity => identity.DeletedAt).CurrentValue = deleted;
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();
        var reads = new PersonReadService(context);

        var prior = await reads.GetAsOfPageAsync(validOn, corrected.AddTicks(-1), 1, 10, false, ct);
        Assert.Equal(2, prior.TotalCount);
        Assert.Contains(prior, row => row.FirstName == "Previous");
        Assert.Contains(prior, row => row.FirstName == "Unknown");

        var atCorrection = await reads.GetAsOfPageAsync(validOn, corrected.ToOffset(TimeSpan.FromHours(1)), 1, 10, true, ct);
        Assert.Equal(3, atCorrection.TotalCount);
        Assert.Contains(atCorrection, row => row.FirstName == "Corrected");
        Assert.Contains(atCorrection, row => row.Id == dead.PersonId && row.ArchiveId == dead.ArchiveId && row.FirstName == "Dead");
        Assert.DoesNotContain(atCorrection, row => row.Id == future.PersonId);
        Assert.DoesNotContain(atCorrection, row => row.FirstName == "Previous");

        var atDeletion = await reads.GetAsOfPageAsync(validOn, deleted, 1, 1, false, ct);
        Assert.Equal(1, atDeletion.TotalCount);
        Assert.Equal("Unknown", Assert.Single(atDeletion).FirstName);
        Assert.Empty(await reads.GetAsOfPageAsync(validOn, firstRecorded.AddTicks(-1), 1, 10, true, ct));

        var futureDate = await reads.GetAsOfPageAsync(future.ValidFrom, corrected, 1, 10, false, ct);
        Assert.Contains(futureDate, row => row.FirstName == "Future");
        var futureDateWithDead = await reads.GetAsOfPageAsync(future.ValidFrom, corrected, 1, 10, true, ct);
        Assert.Contains(futureDateWithDead, row => row.FirstName == "Future");
        var endDate = await reads.GetAsOfPageAsync(future.ValidTo, corrected, 1, 10, false, ct);
        Assert.DoesNotContain(endDate, row => row.FirstName == "Future");

        var gapDate = new DateOnly(1875, 1, 1);
        var beforeExtension = await reads.GetAsOfPageAsync(gapDate, firstWindowRecorded, 1, 1, false, ct);
        Assert.Equal(0, beforeExtension.TotalCount);
        var atGap = await reads.GetAsOfPageAsync(gapDate, secondWindowRecorded, 1, 1, false, ct);
        Assert.Equal(1, atGap.TotalCount);
        var gap = Assert.Single(atGap);
        Assert.Equal(ancestor.Id, gap.Id);
        Assert.Equal(ancestor.CreatedAt, gap.CreatedAt);
        Assert.Null(gap.ArchiveId);
        Assert.Null(gap.ValidFrom);
        Assert.Null(gap.ValidTo);
        Assert.Null(gap.FirstName);

        var inside = await reads.GetAsOfPageAsync(earlier.ValidFrom, secondWindowRecorded, 1, 1, false, ct);
        Assert.Equal("Earlier", Assert.Single(inside).FirstName);
        var outside = await reads.GetAsOfPageAsync(later.ValidTo, secondWindowRecorded, 1, 50, true, ct);
        var ended = Assert.Single(outside, row => row.Id == ancestor.Id);
        Assert.Equal(later.ArchiveId, ended.ArchiveId);
        Assert.Equal("Later", ended.FirstName);
    }
}
