using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Domain.VillageLife;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;
using SmurfEntity = Smurfs.Domain.VillageLife.Smurf;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises the clear operation through the migrated SQLite AppData model.
/// </summary>
public sealed class ClearEncyclopediaTests
{
    /// <summary>
    /// Verifies rollback, historical row removal, repeatability, and preservation of the rest of AppData.
    /// </summary>
    [Fact]
    public async Task ClearsOnlyEncyclopediaAndRollsBackOnFailure()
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
        var migrations = await context.Database.GetAppliedMigrationsAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var importer = new ImportPeople.Handler(factory);
        var source = new ImportPeople.SourcePerson(Guid.NewGuid(), "Ada", null, null, null, null, null,
            null, null, null, null, now);
        Assert.Equal(1, (await importer.Handle(new("legacy", false, [source]), ct)).Imported);

        var old = await context.PersonVersions.Include(version => version.Person).SingleAsync(ct);
        context.Entry(old).Property(version => version.SupersededAt).CurrentValue = now;
        context.Entry(old.Person).Property(person => person.DeletedAt).CurrentValue = now;
        context.PersonVersions.Add(new PersonVersion(old.Person)
        {
            RecordedAt = now,
            ValidFrom = old.ValidFrom,
            FirstName = "Ada"
        });
        var other = new Person { CreatedAt = now };
        context.People.Add(other);
        var relation = new PersonRelation { CreatedAt = now };
        var assertion = new PersonRelationVersion(relation)
        {
            SubjectPersonId = old.PersonId,
            ObjectPersonId = other.Id,
            Description = "is a parent of",
            RecordedAt = now
        };
        context.PersonRelationVersions.Add(assertion);
        context.Entry(assertion).Property(version => version.SupersededAt).CurrentValue = now;
        context.Entry(relation).Property(identity => identity.DeletedAt).CurrentValue = now;

        var village = new Village { Name = "Village" };
        village.Smurfs.Add(new SmurfEntity { Name = "Smurf", Pet = new Pet { Name = "Pet" } });
        context.Villages.Add(village);
        await context.SaveChangesAsync(ct);
        context.ChangeTracker.Clear();

        await context.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER RejectPeopleDelete BEFORE DELETE ON People
            BEGIN
                SELECT RAISE(ABORT, 'test rollback');
            END;
            """, ct);

        var handler = new ClearEncyclopedia.Handler(factory);
        await Assert.ThrowsAsync<SqliteException>(() => handler.Handle(new(), ct));
        Assert.Equal(2, await context.People.CountAsync(ct));
        Assert.Equal(2, await context.PersonVersions.CountAsync(ct));
        Assert.Single(await context.PersonRelations.ToListAsync(ct));
        Assert.Single(await context.PersonRelationVersions.ToListAsync(ct));
        var preview = await importer.Handle(new("legacy", true, [source]), ct);
        Assert.Equal(source.Id, Assert.Single(preview.DeletedSourceIds));

        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectPeopleDelete", ct);
        Assert.Equal(new EncyclopediaClearResult(2, 2, 1, 1, 1), await handler.Handle(new(), ct));
        Assert.Empty(await context.People.ToListAsync(ct));
        Assert.Empty(await context.PersonVersions.ToListAsync(ct));
        Assert.Empty(await context.PersonRelations.ToListAsync(ct));
        Assert.Empty(await context.PersonRelationVersions.ToListAsync(ct));
        Assert.Equal(1, await context.Smurfs.CountAsync(ct));
        Assert.Equal(1, await context.Villages.CountAsync(ct));
        Assert.Equal(1, await context.Pets.CountAsync(ct));
        Assert.Equal(migrations, await context.Database.GetAppliedMigrationsAsync(ct));
        Assert.Equal(new EncyclopediaClearResult(0, 0, 0, 0, 0), await handler.Handle(new(), ct));
        Assert.Equal(1, (await importer.Handle(new("legacy", false, [source]), ct)).Imported);
    }
}
