using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies person deletion through the application and the migrated SQLite database.
/// </summary>
public sealed class DeletePersonTests
{
    /// <summary>
    /// Preserves versions and import identity while removing the person from ordinary reads.
    /// </summary>
    [Fact]
    public async Task SoftDeleteHidesProfileAndPreventsReimport()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var importer = new ImportPeople.Handler(factory);
        var delete = new DeletePerson.Handler(factory);
        var reads = new PersonReadService(context);
        var ct = CancellationToken.None;
        var source = new ImportPeople.SourcePerson(Guid.NewGuid(), "Ada", "Example", null, null, null, null,
            null, null, null, null, DateTimeOffset.UtcNow);
        var other = source with { Id = Guid.NewGuid(), FirstName = "Grace" };
        var initial = await importer.Handle(new("legacy", false, [source, other]), ct);
        Assert.Equal(2, initial.Imported);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var profile = Assert.Single(await reads.GetAsOfPageAsync(today, DateTimeOffset.UtcNow, 1, 25, false, ct, "Ada"));
        var otherProfile = Assert.Single(await reads.GetAsOfPageAsync(today, DateTimeOffset.UtcNow, 1, 25, false, ct, "Grace"));
        var createRelation = new CreatePersonRelation.Handler(factory);
        var outgoing = await createRelation.Handle(new()
        {
            SubjectPersonId = profile.Id,
            ObjectPersonId = otherProfile.Id,
            Description = "knows"
        }, ct);
        var incoming = await createRelation.Handle(new()
        {
            SubjectPersonId = otherProfile.Id,
            ObjectPersonId = profile.Id,
            Description = "knows"
        }, ct);
        Assert.True(outgoing.IsSuccess);
        Assert.True(incoming.IsSuccess);

        var missing = await delete.Handle(new DeletePerson.Command(Guid.NewGuid()), ct);
        Assert.False(missing.IsSuccess);
        Assert.True((await delete.Handle(new DeletePerson.Command(profile.Id), ct)).IsSuccess);

        var deletedAt = await context.People.Where(person => person.Id == profile.Id)
            .Select(person => person.DeletedAt).SingleAsync(ct);
        Assert.NotNull(deletedAt);
        Assert.Equal(TimeSpan.Zero, deletedAt.Value.Offset);
        Assert.True((await delete.Handle(new DeletePerson.Command(profile.Id), ct)).IsSuccess);
        Assert.Equal(deletedAt, await context.People.Where(person => person.Id == profile.Id)
            .Select(person => person.DeletedAt).SingleAsync(ct));

        var page = await reads.GetAsOfPageAsync(today, DateTimeOffset.UtcNow, 1, 25, false, ct);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("Grace", Assert.Single(page).FirstName);
        Assert.Null(await reads.FindAsync(profile.Id, ct));
        Assert.All(await context.PersonRelations.AsNoTracking().ToListAsync(ct), relation =>
            Assert.Equal(deletedAt, relation.DeletedAt));
        var retainedRelations = await context.PersonRelationVersions.AsNoTracking().ToListAsync(ct);
        Assert.Equal(2, retainedRelations.Count);
        Assert.All(retainedRelations, version => Assert.Equal(DateTimeOffset.MaxValue, version.SupersededAt));
        var beforeDelete = await reads.FindRelationsAsync(otherProfile.Id, today, deletedAt.Value.AddTicks(-1), ct);
        Assert.NotNull(beforeDelete);
        Assert.Equal(2, beforeDelete.Count);
        var afterDelete = await reads.FindRelationsAsync(otherProfile.Id, today, deletedAt.Value, ct);
        Assert.NotNull(afterDelete);
        Assert.Empty(afterDelete);
        var retainedVersion = await context.PersonVersions.SingleAsync(version => version.ArchiveId == profile.ArchiveId, ct);
        Assert.Equal(DateTimeOffset.MaxValue, retainedVersion.SupersededAt);

        var rerun = await importer.Handle(new("legacy", false, [source with { City = "Changed" }, other]), ct);
        Assert.Equal(source.Id, Assert.Single(rerun.DeletedSourceIds));
        Assert.Equal(0, rerun.Imported);
        Assert.Equal(1, rerun.Unchanged);
        Assert.Empty(rerun.ChangedSourceIds);
        Assert.Equal(2, await context.People.CountAsync(ct));
        Assert.Equal(2, await context.PersonVersions.CountAsync(ct));
    }
}
