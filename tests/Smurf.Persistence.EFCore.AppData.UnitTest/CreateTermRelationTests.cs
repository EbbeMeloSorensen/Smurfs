using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies the creation of relationship assertions on a migrated database.
/// </summary>
public sealed class CreateTermRelationTests
{
    /// <summary>
    /// Rejects invalid assertions and persists the identity, participants, and recording interval.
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
        var subject = new Term { CreatedAt = now };
        var target = new Term { CreatedAt = now };
        var deleted = new Term { CreatedAt = now };
        context.Terms.AddRange(subject, target, deleted);
        context.Entry(deleted).Property(term => term.DeletedAt).CurrentValue = now;
        await context.SaveChangesAsync(ct);

        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var handler = new CreateTermRelation.Handler(factory);

        Task<Smurfs.Application.Core.Result<CreateTermRelation.CreatedTermRelation>> Create(
            Guid from, Guid to, string description = " contains ") =>
            handler.Handle(new() { SubjectTermId = from, ObjectTermId = to, Description = description }, ct);

        Assert.False((await Create(Guid.Empty, target.Id)).IsSuccess);
        Assert.False((await Create(subject.Id, Guid.Empty)).IsSuccess);
        Assert.False((await Create(subject.Id, subject.Id)).IsSuccess);
        Assert.False((await Create(subject.Id, target.Id, " ")).IsSuccess);
        Assert.False((await Create(Guid.NewGuid(), target.Id)).IsSuccess);
        Assert.False((await Create(subject.Id, deleted.Id)).IsSuccess);
        Assert.False(await context.TermRelations.AnyAsync(ct));
        Assert.False(await context.TermRelationVersions.AnyAsync(ct));

        var result = await Create(subject.Id, target.Id);
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        var relation = await context.TermRelations.SingleAsync(ct);
        var version = await context.TermRelationVersions.SingleAsync(ct);
        Assert.Equal(relation.Id, result.Value.Id);
        Assert.Equal(relation.Id, version.RelationId);
        Assert.Equal(version.ArchiveId, result.Value.ArchiveId);
        Assert.Equal(subject.Id, version.SubjectTermId);
        Assert.Equal(target.Id, version.ObjectTermId);
        Assert.Equal("contains", version.Description);
        Assert.Equal(relation.CreatedAt, version.RecordedAt);
        Assert.Equal(DateTimeOffset.MaxValue, version.SupersededAt);
    }
}
