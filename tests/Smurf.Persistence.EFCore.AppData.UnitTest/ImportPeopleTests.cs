using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies dataset imports using the migrated SQLite application database.
/// </summary>
public sealed class ImportPeopleTests
{
    /// <summary>
    /// Verifies dry run, birth mapping, unmapped fields, validation, and safe reruns.
    /// </summary>
    [Fact]
    public async Task PreviewsImportsAndClassifiesReruns()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = CreateProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>();
        var handler = new ImportPeople.Handler(new UnitOfWorkFactory(factory));
        var cancellationToken = CancellationToken.None;
        var born = new DateTimeOffset(1950, 6, 3, 0, 0, 0, TimeSpan.FromHours(2));
        var created = new DateTimeOffset(2020, 1, 12, 0, 30, 0, TimeSpan.FromHours(1));
        var first = new ImportPeople.SourcePerson(
            Guid.NewGuid(), "Ada", "Example", null, "1 Example Street", "0012", "Example City",
            born, "Family", false, "Legacy note", created);
        var second = first with
        {
            Id = Guid.NewGuid(),
            FirstName = "Grace",
            Birthday = null,
            Category = null,
            Dead = null,
            Description = null
        };

        var preview = await handler.Handle(new(" Legacy ", true, [first, second]), cancellationToken);
        Assert.Equal(2, preview.NewRecords);
        Assert.Equal(0, preview.Imported);
        Assert.Equal(new ImportPeople.UnmappedFields(1), preview.Unmapped);
        Assert.Empty(await context.People.ToListAsync());

        var rejected = await handler.Handle(new("legacy", false, [first, first, second with { Created = null }]),
            cancellationToken);
        Assert.Equal(2, rejected.Issues.Count);
        Assert.Empty(await context.People.ToListAsync());

        var report = await handler.Handle(new("legacy", false, [first, second]), cancellationToken);
        Assert.Equal(2, report.Imported);
        var versions = await context.PersonVersions.Include(version => version.Person).ToListAsync();
        var dated = Assert.Single(versions, version => version.FirstName == "Ada");
        Assert.NotEqual(first.Id, dated.PersonId);
        Assert.Equal(born.Date, dated.ValidFrom.ToDateTime(TimeOnly.MinValue));
        Assert.Equal(dated.ValidFrom, dated.LatestPossibleBirthDate);
        Assert.Equal(DateOnly.MaxValue, dated.ValidTo);
        Assert.Equal(created.ToUniversalTime(), dated.Person.CreatedAt);
        Assert.Equal("0012", dated.PostalCode);
        Assert.Equal(first.Category, dated.Category);
        Assert.Equal(first.Description, dated.Description);
        var undated = Assert.Single(versions, version => version.FirstName == "Grace");
        Assert.Equal(new DateOnly(2020, 1, 11), undated.ValidFrom);
        Assert.Null(undated.LatestPossibleBirthDate);
        Assert.Null(undated.Category);
        Assert.Null(undated.Description);

        var rerun = await handler.Handle(new("LEGACY", false, [first, second with { City = "Changed" }]),
            cancellationToken);
        Assert.Equal(0, rerun.Imported);
        Assert.Equal(1, rerun.Unchanged);
        Assert.Equal(second.Id, Assert.Single(rerun.ChangedSourceIds));
        Assert.Equal(2, await context.People.CountAsync());
    }

    /// <summary>
    /// Verifies numeric source IDs, atomic rejection, association mapping, and safe reruns.
    /// </summary>
    [Fact]
    public async Task ImportsAssociationsBetweenNewAndPreviouslyImportedPeople()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = CreateProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>();
        var handler = new ImportPeople.Handler(new UnitOfWorkFactory(factory));
        var dataset = System.Text.Json.JsonSerializer.Deserialize<ImportPeople.Dataset>("""
            {"People":[{"Id":1,"FirstName":"Ada","Created":"2020-06-20T12:46:04.113"},
                       {"Id":2,"FirstName":"Grace","Created":"2020-06-20T12:46:04.113"}],
             "PersonAssociations":[{"Id":1,"SubjectPersonId":1,"ObjectPersonId":2,
                                   "Description":"is married to","Created":"2020-06-20T12:46:04.113"}]}
            """)!;
        var token = CancellationToken.None;
        var association = Assert.Single(dataset.PersonAssociations)!;
        var rejected = await handler.Handle(new("legacy", false, dataset.People,
            [association with { ObjectPersonId = Guid.NewGuid() }]), token);
        Assert.Equal("PersonAssociations", Assert.Single(rejected.Issues).Collection);
        Assert.Empty(await context.People.ToListAsync());

        await handler.Handle(new("legacy", false, [dataset.People[0]]), token);
        var preview = await handler.Handle(new("legacy", true, dataset.People, dataset.PersonAssociations), token);
        Assert.Equal(new ImportPeople.AssociationReport(1, 1, 0, 0), preview.PersonAssociations);
        Assert.Empty(await context.PersonRelationVersions.ToListAsync());

        var imported = await handler.Handle(new("legacy", false, dataset.People, dataset.PersonAssociations), token);
        Assert.Equal(1, imported.Imported);
        Assert.Equal(new ImportPeople.AssociationReport(1, 1, 1, 0), imported.PersonAssociations);
        var version = await context.PersonRelationVersions.Include(row => row.Relation).SingleAsync();
        var people = await context.PersonVersions.ToDictionaryAsync(row => row.FirstName!, row => row.PersonId);
        Assert.Equal(people["Ada"], version.SubjectPersonId);
        Assert.Equal(people["Grace"], version.ObjectPersonId);
        Assert.Equal("is married to", version.Description);
        Assert.Equal(DateTimeOffset.Parse("2020-06-20T12:46:04.113Z"), version.Relation.CreatedAt);
        Assert.Null(version.ValidFrom);
        Assert.Null(version.ValidTo);

        await new DeletePersonRelation.Handler(new UnitOfWorkFactory(factory)).Handle(new(version.RelationId), token);
        var rerun = await handler.Handle(new("legacy", false, dataset.People, dataset.PersonAssociations), token);
        Assert.Equal(new ImportPeople.AssociationReport(1, 0, 0, 1), rerun.PersonAssociations);
        Assert.Equal(1, await context.PersonRelationVersions.CountAsync());
    }

    /// <summary>
    /// Verifies that a conflicting source identity rolls back all rows in the competing commit.
    /// </summary>
    [Fact]
    public async Task DuplicateSourceIdentityRollsBackCompetingCommit()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = CreateProvider(connection);
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        await using var winner = factory.CreateUnitOfWork();
        await using var competitor = factory.CreateUnitOfWork();
        var sourceId = Guid.NewGuid();
        var ct = CancellationToken.None;

        await winner.People.AddImportedAsync("legacy", sourceId, "first", NewVersion(), ct);
        await competitor.People.AddImportedAsync("legacy", Guid.NewGuid(), "another", NewVersion(), ct);
        await competitor.People.AddImportedAsync("legacy", sourceId, "second", NewVersion(), ct);
        await winner.CompleteAsync(ct);

        await Assert.ThrowsAsync<PersonImportConflictException>(() => competitor.CompleteAsync(ct));
        Assert.Equal(1, await context.People.CountAsync(ct));
        Assert.Equal(1, await context.PersonVersions.CountAsync(ct));
    }

    private static ServiceProvider CreateProvider(SqliteConnection connection)
    {
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        return services.BuildServiceProvider();
    }

    private static PersonVersion NewVersion()
    {
        var now = DateTimeOffset.UtcNow;
        return new PersonVersion(new Person { CreatedAt = now })
        {
            RecordedAt = now,
            ValidFrom = new DateOnly(1900, 1, 1)
        };
    }
}
