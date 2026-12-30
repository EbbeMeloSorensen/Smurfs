using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Infrastructure.Encyclopedia;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies the creation of relationship assertions on a migrated database.
/// </summary>
public sealed class CreatePersonRelationTests
{
    /// <summary>
    /// Rejects invalid assertions and persists the identity, participants, and both time intervals.
    /// </summary>
    [Fact]
    public async Task CreatesFirstAssertionAndRejectsInvalidRelationships()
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
        var now = DateTimeOffset.UtcNow;
        var subject = new Person { CreatedAt = now };
        var target = new Person { CreatedAt = now };
        var deleted = new Person { CreatedAt = now };
        context.People.AddRange(subject, target, deleted);
        context.Entry(deleted).Property(person => person.DeletedAt).CurrentValue = now;
        await context.SaveChangesAsync(ct);

        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var handler = new CreatePersonRelation.Handler(factory);
        var start = new DateOnly(1960, 1, 1);
        var end = new DateOnly(1980, 1, 1);
        Assert.False((await handler.Handle(new()
        {
            SubjectPersonId = subject.Id,
            ObjectPersonId = subject.Id,
            Description = "same"
        }, ct)).IsSuccess);
        Assert.False((await handler.Handle(new()
        {
            SubjectPersonId = subject.Id,
            ObjectPersonId = target.Id,
            Description = " "
        }, ct)).IsSuccess);
        Assert.False((await handler.Handle(new()
        {
            SubjectPersonId = subject.Id,
            ObjectPersonId = target.Id,
            Description = "was married to",
            ValidFrom = end,
            ValidTo = end
        }, ct)).IsSuccess);
        Assert.False((await handler.Handle(new()
        {
            SubjectPersonId = Guid.NewGuid(),
            ObjectPersonId = Guid.NewGuid(),
            Description = "is a parent of"
        }, ct)).IsSuccess);
        foreach (var unavailable in new[] { deleted.Id, Guid.NewGuid() })
        {
            Assert.False((await handler.Handle(new()
            {
                SubjectPersonId = subject.Id,
                ObjectPersonId = unavailable,
                Description = "is a parent of"
            }, ct)).IsSuccess);
        }

        Assert.Empty(await context.PersonRelations.ToListAsync(ct));
        Assert.Empty(await context.PersonRelationVersions.ToListAsync(ct));
        var created = await handler.Handle(new()
        {
            SubjectPersonId = subject.Id,
            ObjectPersonId = target.Id,
            Description = " was married to ",
            ValidFrom = start,
            ValidTo = end
        }, ct);
        Assert.True(created.IsSuccess);
        var assertion = await context.PersonRelationVersions.AsNoTracking()
            .Include(version => version.Relation)
            .Include(version => version.SubjectPerson)
            .Include(version => version.ObjectPerson)
            .SingleAsync(ct);
        Assert.Equal(created.Value.ArchiveId, assertion.ArchiveId);
        Assert.Equal(created.Value.Id, assertion.RelationId);
        Assert.Equal(subject.Id, assertion.SubjectPerson.Id);
        Assert.Equal(target.Id, assertion.ObjectPerson.Id);
        Assert.Equal("was married to", assertion.Description);
        Assert.Equal(start, assertion.ValidFrom);
        Assert.Equal(end, assertion.ValidTo);
        Assert.Equal(assertion.Relation.CreatedAt, assertion.RecordedAt);
        Assert.Equal(TimeSpan.Zero, assertion.RecordedAt.Offset);
        Assert.Equal(DateTimeOffset.MaxValue, assertion.SupersededAt);
        Assert.Null(assertion.Relation.DeletedAt);

        var open = await handler.Handle(new()
        {
            SubjectPersonId = subject.Id,
            ObjectPersonId = target.Id,
            Description = "is a parent of",
            ValidTo = DateOnly.MaxValue
        }, ct);
        Assert.True(open.IsSuccess);
        var openAssertion = await context.PersonRelationVersions.SingleAsync(version => version.ArchiveId == open.Value.ArchiveId, ct);
        Assert.Null(openAssertion.ValidFrom);
        Assert.Equal(DateOnly.MaxValue, openAssertion.ValidTo);

        context.PersonVersions.AddRange(new PersonVersion(subject)
        {
            RecordedAt = now,
            ValidFrom = start,
            FirstName = "Ada"
        }, new PersonVersion(target)
        {
            RecordedAt = now,
            ValidFrom = start,
            FirstName = "Grace"
        });
        await context.SaveChangesAsync(ct);

        var revise = new RevisePersonRelation.Handler(factory);
        var revision = new RevisePersonRelation.Revision(assertion.ArchiveId, "was married to", start, end.AddYears(-1));
        var result = await revise.Handle(new(assertion.RelationId, revision), ct);
        Assert.NotNull(result.Relation);
        Assert.Equal(assertion.RelationId, result.Relation.Id);
        Assert.NotEqual(assertion.ArchiveId, result.Relation.ArchiveId);
        Assert.True((await revise.Handle(new(assertion.RelationId, revision), ct)).Conflict);
        var reopened = await context.PersonRelationVersions.AsNoTracking()
            .SingleAsync(version => version.ArchiveId == result.Relation.ArchiveId, ct);
        var reads = new PersonReadService(context);
        var oldView = await reads.FindRelationsAsync(subject.Id, end.AddMonths(-1), assertion.RecordedAt, ct);
        Assert.NotNull(oldView);
        Assert.Equal(assertion.ArchiveId, Assert.Single(oldView).ArchiveId);
        var afterEnd = await reads.FindRelationsAsync(subject.Id, end.AddMonths(-1), reopened.RecordedAt, ct);
        Assert.NotNull(afterEnd);
        var ended = Assert.Single(afterEnd, row => row.Id == assertion.RelationId);
        Assert.Equal(reopened.ArchiveId, ended.ArchiveId);
        Assert.Equal(end.AddYears(-1), ended.ValidTo);
        var currentView = await reads.FindRelationsAsync(target.Id, start, reopened.RecordedAt, ct);
        Assert.NotNull(currentView);
        var revised = Assert.Single(currentView, row => row.Id == assertion.RelationId);
        Assert.Equal(result.Relation.ArchiveId, revised.ArchiveId);
        Assert.Equal("Ada", revised.SubjectName);
        Assert.Equal("Grace", revised.ObjectName);

        var delete = new DeletePersonRelation.Handler(factory);
        Assert.False((await delete.Handle(new(Guid.NewGuid()), ct)).IsSuccess);
        Assert.True((await delete.Handle(new(assertion.RelationId), ct)).IsSuccess);
        var deletedAt = await context.PersonRelations.Where(relation => relation.Id == assertion.RelationId)
            .Select(relation => relation.DeletedAt).SingleAsync(ct);
        Assert.NotNull(deletedAt);
        Assert.True((await delete.Handle(new(assertion.RelationId), ct)).IsSuccess);
        Assert.Equal(deletedAt, await context.PersonRelations.Where(relation => relation.Id == assertion.RelationId)
            .Select(relation => relation.DeletedAt).SingleAsync(ct));
        var beforeDelete = await reads.FindRelationsAsync(target.Id, start, reopened.RecordedAt, ct);
        var afterDelete = await reads.FindRelationsAsync(target.Id, start, deletedAt.Value, ct);
        Assert.NotNull(beforeDelete);
        Assert.NotNull(afterDelete);
        Assert.Contains(beforeDelete, relation => relation.Id == assertion.RelationId);
        Assert.DoesNotContain(afterDelete, relation => relation.Id == assertion.RelationId);
        Assert.Contains(afterDelete, relation => relation.Id == open.Value.Id);
    }
}
