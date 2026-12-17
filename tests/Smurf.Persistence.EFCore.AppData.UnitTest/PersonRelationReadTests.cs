using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises person-scoped relation queries through the SQLite persistence model.
/// </summary>
public sealed class PersonRelationReadTests
{
    /// <summary>
    /// Verifies directional matches, corrections, date boundaries, and soft-deletion visibility.
    /// </summary>
    [Fact]
    public async Task ReadsRelationsForEitherParticipantAtBothTimes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        var ct = CancellationToken.None;
        await context.Database.MigrateAsync(ct);

        var recorded = new DateTimeOffset(2024, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var corrected = recorded.AddTicks(12345);
        var relationDeleted = recorded.AddDays(1);
        var personDeleted = recorded.AddDays(2);
        var start = new DateOnly(1950, 6, 1);
        var end = new DateOnly(1980, 9, 1);

        var subject = new Person { CreatedAt = recorded };
        var previousObject = new Person { CreatedAt = recorded };
        var correctedObject = new Person { CreatedAt = recorded };
        var isolated = new Person { CreatedAt = recorded };
        foreach (var person in new[] { subject, previousObject, correctedObject, isolated })
        {
            // Relations can remain visible even when a participant's profile has a finite valid end.
            context.PersonVersions.Add(new PersonVersion(person)
            {
                RecordedAt = recorded,
                FirstName = person == previousObject ? "Anna" : "Erik",
                ValidFrom = person.Id == isolated.Id ? start : new DateOnly(1900, 1, 1),
                ValidTo = new DateOnly(2000, 1, 1)
            });
        }

        context.PersonVersions.Add(new PersonVersion(previousObject)
        {
            RecordedAt = corrected,
            ValidFrom = new DateOnly(2000, 1, 1),
            ValidTo = new DateOnly(2010, 1, 1),
            FirstName = "Anne",
            Surname = "Hansen"
        });

        var marriage = new PersonRelation { CreatedAt = recorded };
        var old = new PersonRelationVersion(marriage)
        {
            RecordedAt = recorded,
            SubjectPersonId = subject.Id,
            ObjectPersonId = previousObject.Id,
            Description = "was married to",
            ValidFrom = start,
            ValidTo = end
        };
        var revised = new PersonRelationVersion(marriage)
        {
            RecordedAt = corrected,
            SubjectPersonId = subject.Id,
            ObjectPersonId = correctedObject.Id,
            Description = old.Description,
            ValidFrom = start,
            ValidTo = end
        };
        var parent = new PersonRelationVersion(new PersonRelation { CreatedAt = recorded })
        {
            RecordedAt = recorded,
            SubjectPersonId = previousObject.Id,
            ObjectPersonId = subject.Id,
            Description = "is a parent of",
            ValidTo = DateOnly.MaxValue
        };
        var undated = new PersonRelationVersion(new PersonRelation { CreatedAt = recorded })
        {
            RecordedAt = recorded,
            SubjectPersonId = correctedObject.Id,
            ObjectPersonId = isolated.Id,
            Description = "is related to"
        };
        context.PersonRelationVersions.AddRange(old, revised, parent, undated);
        context.Entry(old).Property(version => version.SupersededAt).CurrentValue = corrected;
        context.Entry(marriage).Property(relation => relation.DeletedAt).CurrentValue = relationDeleted;
        context.Entry(previousObject).Property(person => person.DeletedAt).CurrentValue = personDeleted;
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var reads = new PersonReadService(context);
        var beforeCorrection = await reads.FindRelationsAsync(previousObject.Id, start, corrected.AddTicks(-1), ct);
        Assert.NotNull(beforeCorrection);
        var originalMarriage = Assert.Single(beforeCorrection, row => row.Id == marriage.Id);
        Assert.Equal(old.ArchiveId, originalMarriage.ArchiveId);
        Assert.Equal(subject.Id, originalMarriage.SubjectPersonId);
        Assert.Equal(previousObject.Id, originalMarriage.ObjectPersonId);

        var firstPage = await reads.FindRelationsAsync(subject.Id, start, corrected.AddTicks(-1), ct,
            pageNumber: 1, pageSize: 1);
        var secondPage = await reads.FindRelationsAsync(subject.Id, start, corrected.AddTicks(-1), ct,
            pageNumber: 2, pageSize: 1);
        Assert.NotNull(firstPage);
        Assert.NotNull(secondPage);
        Assert.Equal(2, firstPage.TotalCount);
        Assert.Equal(2, secondPage.TotalPages);
        Assert.NotEqual(Assert.Single(firstPage).Id, Assert.Single(secondPage).Id);

        var beforeOtherPerson = await reads.FindRelationsAsync(correctedObject.Id, start.AddDays(-1), corrected, ct);
        Assert.NotNull(beforeOtherPerson);
        Assert.Empty(beforeOtherPerson);

        var afterCorrection = await reads.FindRelationsAsync(correctedObject.Id, start, corrected.ToOffset(TimeSpan.FromHours(1)), ct);
        Assert.NotNull(afterCorrection);
        Assert.Equal(revised.ArchiveId, Assert.Single(afterCorrection, row => row.Id == marriage.Id).ArchiveId);
        var unknown = Assert.Single(afterCorrection, row => row.Id == undated.RelationId);
        Assert.Null(unknown.ValidFrom);
        Assert.Null(unknown.ValidTo);
        var previous = await reads.FindRelationsAsync(previousObject.Id, start, corrected, ct);
        Assert.NotNull(previous);
        Assert.Equal(parent.RelationId, Assert.Single(previous).Id);

        var beforeStart = await reads.FindRelationsAsync(subject.Id, start.AddDays(-1), corrected, ct);
        Assert.NotNull(beforeStart);
        Assert.Equal(parent.RelationId, Assert.Single(beforeStart).Id);

        var atEnd = await reads.FindRelationsAsync(subject.Id, end, corrected, ct);
        Assert.NotNull(atEnd);
        var ended = Assert.Single(atEnd, row => row.Id == marriage.Id);
        Assert.Equal(revised.ArchiveId, ended.ArchiveId);
        Assert.Equal(end, ended.ValidTo);
        var previouslyKnown = await reads.FindRelationsAsync(subject.Id, end.AddDays(1), corrected.AddTicks(-1), ct);
        Assert.NotNull(previouslyKnown);
        Assert.Equal(old.ArchiveId, Assert.Single(previouslyKnown, row => row.Id == marriage.Id).ArchiveId);

        var afterLife = await reads.FindRelationsAsync(subject.Id, new DateOnly(2020, 1, 1), relationDeleted, ct);
        Assert.NotNull(afterLife);
        var deceasedParent = Assert.Single(afterLife);
        Assert.Equal(parent.RelationId, deceasedParent.Id);
        Assert.Equal("Anne Hansen", deceasedParent.SubjectName);
        Assert.Equal("Erik", deceasedParent.ObjectName);

        var historical = await reads.FindRelationsAsync(subject.Id, new DateOnly(2010, 1, 1), recorded, ct);
        Assert.NotNull(historical);
        Assert.Equal("Anna", Assert.Single(historical, row => row.Id == parent.RelationId).SubjectName);

        var afterRelationDelete = await reads.FindRelationsAsync(subject.Id, start, relationDeleted, ct);
        Assert.NotNull(afterRelationDelete);
        Assert.Equal(parent.RelationId, Assert.Single(afterRelationDelete).Id);
        var afterPersonDelete = await reads.FindRelationsAsync(subject.Id, start, personDeleted, ct);
        Assert.NotNull(afterPersonDelete);
        Assert.Empty(afterPersonDelete);
        Assert.Null(await reads.FindRelationsAsync(previousObject.Id, start, personDeleted, ct));
        Assert.Null(await reads.FindRelationsAsync(subject.Id, start, recorded.AddTicks(-1), ct));
        Assert.Null(await reads.FindRelationsAsync(Guid.NewGuid(), start, corrected, ct));
        Assert.Empty(context.ChangeTracker.Entries());
    }
}
