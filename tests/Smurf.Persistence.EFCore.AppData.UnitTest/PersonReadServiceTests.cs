using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
        var old = new PersonVersion(ada) { RecordedAt = now, ValidFrom = date, ValidTo = date.AddDays(1), FirstName = "Old name" };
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

        var afterDeath = winner.ValidTo;
        Assert.Empty(await service.GetAsOfPageAsync(afterDeath, now, 1, 5, false, ct, name: "Ada Lovelace"));
        var deceased = await service.GetAsOfPageAsync(afterDeath, now, 1, 5, true, ct, name: "Ada Lovelace");
        Assert.Equal(winner.ArchiveId, Assert.Single(deceased).ArchiveId);
        Assert.Empty(await service.GetAsOfPageAsync(afterDeath, now, 1, 5, true, ct, name: "Old name"));
        Assert.Empty(await service.GetAsOfPageAsync(date.AddDays(-1), now, 1, 5, true, ct));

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

    /// <summary>
    /// Verifies snapshot restore, rollback, and historical queries with original keys and dates.
    /// </summary>
    [Fact]
    public async Task ExportsAllEncyclopediaRowsWithHistory()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        await context.Database.MigrateAsync();
        var service = new PersonReadService(context);
        var ct = CancellationToken.None;

        var empty = await service.ExportAsync(ct);
        Assert.Equal(10, empty.FormatVersion);
        Assert.Equal("People", empty.Scope);
        Assert.NotNull(empty.People);
        Assert.Empty(empty.People);
        Assert.NotNull(empty.PersonVersions);
        Assert.Empty(empty.PersonVersions);
        Assert.NotNull(empty.PersonRelations);
        Assert.Empty(empty.PersonRelations);
        Assert.NotNull(empty.PersonRelationVersions);
        Assert.Empty(empty.PersonRelationVersions);

        var recorded = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var corrected = recorded.AddDays(1);
        var deleted = corrected.AddDays(1);
        var date = new DateOnly(2000, 1, 1);
        var lowId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var middleId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var highId = Guid.Parse("00000000-0000-0000-0000-000000000003");
        var subject = new Person(lowId, null) { CreatedAt = recorded };
        var other = new Person(highId, null) { CreatedAt = recorded.AddDays(-1) };
        var oldProfile = new PersonVersion(subject, highId, corrected)
        {
            RecordedAt = recorded,
            ValidFrom = date,
            FirstName = "Ada",
            Category = "Family"
        };
        var currentProfile = new PersonVersion(subject, lowId, DateTimeOffset.MaxValue)
        {
            RecordedAt = corrected,
            ValidFrom = date,
            FirstName = "Ada",
            Surname = "Example"
        };
        var relation = new PersonRelation { CreatedAt = recorded };
        var oldRelation = new PersonRelationVersion(relation, highId, corrected)
        {
            SubjectPersonId = subject.Id,
            ObjectPersonId = other.Id,
            Description = "knows",
            RecordedAt = recorded
        };
        var currentRelation = new PersonRelationVersion(relation, lowId, DateTimeOffset.MaxValue)
        {
            SubjectPersonId = subject.Id,
            ObjectPersonId = other.Id,
            Description = "is married to",
            RecordedAt = corrected,
            ValidFrom = date,
            ValidTo = DateOnly.MaxValue
        };

        context.People.AddRange(subject, other);
        context.PersonVersions.AddRange(oldProfile, currentProfile, new PersonVersion(other, middleId, DateTimeOffset.MaxValue)
        {
            RecordedAt = recorded,
            ValidFrom = date,
            FirstName = "Grace",
            Gender = Gender.Female
        });
        context.PersonRelationVersions.AddRange(oldRelation, currentRelation);
        context.Entry(subject).Property(person => person.DeletedAt).CurrentValue = deleted;
        context.Entry(relation).Property(row => row.DeletedAt).CurrentValue = deleted;
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var snapshot = await service.ExportAsync(ct);

        Assert.NotNull(snapshot.People);
        Assert.NotNull(snapshot.PersonVersions);
        Assert.NotNull(snapshot.PersonRelations);
        Assert.NotNull(snapshot.PersonRelationVersions);
        Assert.Equal(new[] { other.Id, subject.Id }, snapshot.People.Select(row => row.Id));
        Assert.Contains(new EncyclopediaExport.IdentityRow(subject.Id, recorded, deleted), snapshot.People);
        Assert.Contains(new EncyclopediaExport.IdentityRow(other.Id, other.CreatedAt, null), snapshot.People);
        Assert.Equal(new[] { middleId, highId, lowId }, snapshot.PersonVersions.Select(row => row.ArchiveId));
        var historicalProfile = Assert.Single(snapshot.PersonVersions, row => row.ArchiveId == oldProfile.ArchiveId);
        Assert.Equal(subject.Id, historicalProfile.PersonId);
        Assert.Equal(date, historicalProfile.ValidFrom);
        Assert.Equal("Family", historicalProfile.Category);
        Assert.Equal(corrected, historicalProfile.SupersededAt);
        Assert.Equal(DateTimeOffset.MaxValue,
            Assert.Single(snapshot.PersonVersions, row => row.ArchiveId == currentProfile.ArchiveId).SupersededAt);
        Assert.Equal(new EncyclopediaExport.IdentityRow(relation.Id, recorded, deleted),
            Assert.Single(snapshot.PersonRelations));
        Assert.Equal(new[] { highId, lowId }, snapshot.PersonRelationVersions.Select(row => row.ArchiveId));
        Assert.Contains(new EncyclopediaExport.PersonRelationVersionRow(oldRelation.ArchiveId, relation.Id,
            subject.Id, other.Id, "knows", null, null, recorded, corrected), snapshot.PersonRelationVersions);
        Assert.Contains(new EncyclopediaExport.PersonRelationVersionRow(currentRelation.ArchiveId, relation.Id,
            subject.Id, other.Id, "is married to", date, DateOnly.MaxValue, corrected, DateTimeOffset.MaxValue),
            snapshot.PersonRelationVersions);
        Assert.Empty(context.ChangeTracker.Entries());

        await using var targetConnection = new SqliteConnection("Data Source=:memory:");
        await targetConnection.OpenAsync(ct);
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(targetConnection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var target = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await target.Database.MigrateAsync(ct);
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>();
        var handler = new ImportEncyclopedia.Handler(new UnitOfWorkFactory(factory));
        var targetRead = new PersonReadService(target);
        var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        jsonOptions.Converters.Add(new JsonStringEnumConverter<Gender>(allowIntegerValues: false));
        var json = JsonSerializer.Serialize(snapshot, jsonOptions);
        var input = JsonSerializer.Deserialize<EncyclopediaExport>(json, jsonOptions)!;

        Assert.NotNull(input.People);
        var invalid = await handler.Handle(new(input with
        {
            PersonRelations = [],
            People = [input.People[0], input.People[0]]
        }, false), ct);
        Assert.Contains(invalid.Issues, issue => issue.Collection == "people" && issue.Row == 2);
        Assert.Contains(invalid.Issues, issue => issue.Collection == "personRelationVersions" && issue.Row == 1);
        Assert.Empty(await target.People.ToListAsync(ct));

        var preview = await handler.Handle(new(input, true), ct);
        Assert.Empty(preview.Issues);
        Assert.Equal(new ImportEncyclopedia.NativeImportCounts(2, 3, 1, 2), preview.Received);
        Assert.False(preview.Restored);
        Assert.False(preview.TargetNotEmpty);
        Assert.Empty(await target.People.ToListAsync(ct));

        await target.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER reject_native_restore BEFORE INSERT ON PersonRelationVersions
            BEGIN SELECT RAISE(ABORT, 'test rollback'); END;
            """, ct);
        await Assert.ThrowsAsync<DbUpdateException>(() => handler.Handle(new(input, false), ct));
        var afterRollback = await targetRead.ExportAsync(ct);
        Assert.NotNull(afterRollback.People);
        Assert.Empty(afterRollback.People);
        await target.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_native_restore;", ct);

        var restored = await handler.Handle(new(input, false), ct);
        Assert.True(restored.Restored);
        Assert.Equal(json, JsonSerializer.Serialize(await targetRead.ExportAsync(ct), jsonOptions));
        Assert.True((await handler.Handle(new(input, false), ct)).TargetNotEmpty);
        Assert.True((await handler.Handle(new(input, true), ct)).TargetNotEmpty);

        var validOn = date.AddDays(1);
        var originalHistory = await service.FindAsync(subject.Id, ct, validOn, recorded);
        var restoredHistory = await targetRead.FindAsync(subject.Id, ct, validOn, recorded);
        Assert.NotNull(originalHistory);
        Assert.Equal(originalHistory.ArchiveId, restoredHistory?.ArchiveId);
        Assert.Null(await targetRead.FindAsync(subject.Id, ct, validOn, deleted));
        var historicalTimeline = await targetRead.FindVersionsAsync(subject.Id, ct, recorded);
        Assert.Equal(oldProfile.ArchiveId, Assert.Single(historicalTimeline!).ArchiveId);
        Assert.Null(await targetRead.FindVersionsAsync(subject.Id, ct, deleted));
        var originalRelations = await service.FindRelationsAsync(subject.Id, validOn, corrected, ct);
        var restoredRelations = await targetRead.FindRelationsAsync(subject.Id, validOn, corrected, ct);
        Assert.Equal(Assert.Single(originalRelations!).ArchiveId, Assert.Single(restoredRelations!).ArchiveId);
    }

    /// <summary>
    /// Checks current stored violations while excluding deleted identities and superseded history.
    /// </summary>
    [Fact]
    public async Task ChecksCurrentEncyclopediaWithoutChangingRows()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteDataContext>().UseSqlite(connection).Options;
        await using var context = new SqliteDataContext(options);
        await context.Database.MigrateAsync();
        var ct = CancellationToken.None;
        var now = DateTimeOffset.UtcNow;
        var start = new DateOnly(1900, 1, 1);
        var change = start.AddYears(20);
        var end = start.AddYears(40);
        var person = new Person { CreatedAt = now };
        var deleted = new Person(Guid.NewGuid(), now) { CreatedAt = now };
        var old = new PersonVersion(person, Guid.NewGuid(), now)
        {
            RecordedAt = now.AddDays(-1),
            ValidFrom = start,
            FirstName = "Former"
        };
        var first = new PersonVersion(person)
        {
            RecordedAt = now,
            ValidFrom = start,
            ValidTo = change,
            FirstName = "Ada",
            LatestPossibleBirthDate = change,
            EarliestPossibleDeathDate = change.AddDays(-1)
        };
        var last = new PersonVersion(person)
        {
            RecordedAt = now,
            ValidFrom = change,
            ValidTo = end,
            FirstName = "Ada",
            LatestPossibleBirthDate = change,
            EarliestPossibleDeathDate = change.AddDays(-1)
        };
        var relation = new PersonRelation { CreatedAt = now };
        var assertion = new PersonRelationVersion(relation)
        {
            SubjectPersonId = person.Id,
            ObjectPersonId = deleted.Id,
            Description = "knows",
            RecordedAt = now
        };
        context.People.AddRange(person, deleted);
        context.PersonVersions.AddRange(old, first, last);
        context.PersonRelationVersions.Add(assertion);
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        var service = new PersonReadService(context);
        var handler = new CheckEncyclopedia.Handler(service);
        var before = JsonSerializer.Serialize(await service.ExportAsync(ct));
        var report = await handler.Handle(new CheckEncyclopedia.Query(), ct);
        Assert.Equal(1, report.People);
        Assert.Equal(2, report.PersonVersions);
        Assert.Equal(1, report.Relations);
        Assert.Equal(1, report.RelationVersions);
        Assert.Equal(new[] { "person.birth-bound", "person.death-bound", "person.identical-neighbors", "relation.inactive-participant" },
            report.Findings.Select(finding => finding.Rule));
        var relationFinding = report.Findings[^1];
        Assert.Equal(relation.Id, relationFinding.RelationId);
        Assert.Equal(person.Id, relationFinding.PersonId);
        Assert.Equal(change, relationFinding.ProfileOn);
        Assert.Equal(assertion.ArchiveId, Assert.Single(relationFinding.Intervals).ArchiveId);
        Assert.Equal(before, JsonSerializer.Serialize(await service.ExportAsync(ct)));
    }
}
