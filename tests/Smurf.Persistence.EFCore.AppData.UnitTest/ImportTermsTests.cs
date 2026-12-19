using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises legacy glossary JSON against the migrated SQLite database.
/// </summary>
public sealed class ImportTermsTests
{
    private const string Input = """
        {
          "Records": [
            {"Id":"08ce6756-f497-449b-acfc-b9baff23e674","Term":"API","Description":"Line one\r\nÆble",
             "Category":"Software","Source":"Reference","Created":"2020-07-29T11:02:19.804282+02:00"},
            {"Id":2,"Term":"Application Programming Interface","Created":"2020-07-29T09:02:19"}
          ],
          "RecordAssociations": [
            {"Id":1,"SubjectRecordId":"08ce6756-f497-449b-acfc-b9baff23e674","ObjectRecordId":2,
             "Description":"is an abbreviation for","Created":"2020-07-29T09:02:20.798282Z"}
          ]
        }
        """;

    /// <summary>
    /// Checks preview, atomic rejection, mapping, native restore, local changes and repeat imports.
    /// </summary>
    [Fact]
    public async Task ImportsDirectedGlossaryAndClassifiesReruns()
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
        var handler = new ImportTerms.Handler(factory);
        var ct = CancellationToken.None;
        var data = JsonSerializer.Deserialize<ImportTerms.Dataset>(Input, JsonSerializerOptions.Web)!;
        var command = new ImportTerms.Command(" Glossary ", false, data.Records, data.RecordAssociations);
        var first = data.Records[0]!;
        var link = data.RecordAssociations[0]!;
        var invalid = await handler.Handle(command with { Records = [first] }, ct);
        var issue = Assert.Single(invalid.Issues);
        Assert.Equal("RecordAssociations", issue.Collection);
        Assert.Equal(1, issue.Record);
        Assert.Equal(link.Id, issue.SourceId);
        Assert.NotEmpty((await handler.Handle(command with { Records = [first, first] }, ct)).Issues);
        Assert.NotEmpty((await handler.Handle(command with { Associations = [link, link] }, ct)).Issues);
        Assert.NotEmpty((await handler.Handle(command with { Source = "bad source" }, ct)).Issues);
        var preview = await handler.Handle(command with { DryRun = true }, ct);
        Assert.Empty(preview.Issues);
        Assert.Equal(2, preview.NewRecords);
        Assert.Equal(0, preview.Imported);
        Assert.Equal(1, preview.RecordAssociations?.NewRecords);
        Assert.False(await context.Terms.AnyAsync(ct));

        await context.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER FailLink BEFORE INSERT ON TermRelations BEGIN SELECT RAISE(ABORT, 'stop'); END;", ct);
        await Assert.ThrowsAsync<DbUpdateException>(() => handler.Handle(command, ct));
        Assert.False(await context.Terms.AnyAsync(ct));
        await context.Database.ExecuteSqlRawAsync("DROP TRIGGER FailLink", ct);
        var result = await handler.Handle(command, ct);
        Assert.Equal(2, result.Imported);
        Assert.Equal(1, result.RecordAssociations?.Imported);
        var relation = await context.TermRelationVersions.AsNoTracking().SingleAsync(ct);
        var versions = await context.TermVersions.AsNoTracking().ToDictionaryAsync(v => v.TermId, ct);
        var subject = versions[relation.SubjectTermId];
        Assert.Equal("API", subject.Name);
        Assert.Equal("Reference", subject.Source);
        Assert.Equal("Software", subject.Category);
        Assert.Equal("Line one\r\nÆble", subject.Description);
        Assert.Equal(first.Created!.Value.ToUniversalTime(), subject.RecordedAt);
        Assert.Equal("Application Programming Interface", versions[relation.ObjectTermId].Name);
        Assert.Equal(link.Description, relation.Description);
        Assert.Equal(link.Created, relation.RecordedAt);

        var reads = new TermReadService(context);
        var outgoing = await reads.FindRelationsAsync(subject.TermId, DateTimeOffset.UtcNow, ct);
        var incoming = await reads.FindRelationsAsync(relation.ObjectTermId, DateTimeOffset.UtcNow, ct);
        Assert.NotNull(outgoing);
        Assert.NotNull(incoming);
        Assert.Equal(relation.RelationId, Assert.Single(outgoing).Id);
        Assert.Equal(relation.RelationId, Assert.Single(incoming).Id);

        var snapshot = await new PersonReadService(context).ExportAsync(ct, DataScope.Glossary);
        await new ClearEncyclopedia.Handler(factory).Handle(new(DataScope.Glossary), ct);
        var restored = await new ImportEncyclopedia.Handler(factory).Handle(new(snapshot, false, DataScope.Glossary), ct);
        Assert.True(restored.Restored);
        var edit = new UpdateTerm.TermRequest { ExpectedArchiveId = subject.ArchiveId, Name = "Local" };
        Assert.NotNull((await new UpdateTerm.Handler(factory).Handle(new(subject.TermId, edit), ct)).Version);
        var repeat = await handler.Handle(command with { Source = "glossary" }, ct);
        Assert.Equal(2, repeat.Unchanged);
        Assert.Equal(1, repeat.RecordAssociations?.Skipped);
        Assert.Equal(0, repeat.Imported);
        var changed = await handler.Handle(command with { Records = [first with { Category = "Other" }, data.Records[1]] }, ct);
        Assert.Equal(first.Id, Assert.Single(changed.ChangedSourceIds));
        Assert.Equal(3, await context.TermVersions.CountAsync(ct));
        Assert.Equal(2, (await handler.Handle(command with { Source = "other", DryRun = true }, ct)).NewRecords);

        await using var unit = factory.CreateUnitOfWork();
        Assert.True(await unit.Terms.SoftDeleteAsync(subject.TermId, DateTimeOffset.UtcNow, ct));
        var deleted = await handler.Handle(command, ct);
        Assert.Equal(first.Id, Assert.Single(deleted.DeletedSourceIds));
        Assert.Equal(1, deleted.RecordAssociations?.Skipped);
        var rejected = await handler.Handle(command with { Associations = [link with { Id = Guid.NewGuid() }] }, ct);
        Assert.Single(rejected.Issues);
        Assert.Single(await context.TermRelations.ToListAsync(ct));
    }

    /// <summary>
    /// Checks that a complete file can supply missing associations after a records-only import.
    /// </summary>
    [Fact]
    public async Task AddsMissingRelationsBetweenPreviouslyImportedTerms()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>();
        var handler = new ImportTerms.Handler(new UnitOfWorkFactory(factory));
        var ct = CancellationToken.None;
        var data = JsonSerializer.Deserialize<ImportTerms.Dataset>(Input, JsonSerializerOptions.Web)!;
        var records = new ImportTerms.Command("legacy", false, data.Records);
        Assert.Equal(2, (await handler.Handle(records, ct)).Imported);
        var full = records with { Associations = data.RecordAssociations };
        var preview = await handler.Handle(full with { DryRun = true }, ct);
        Assert.Equal(1, preview.RecordAssociations?.NewRecords);
        Assert.False(await context.TermRelations.AnyAsync(ct));
        var committed = await handler.Handle(full, ct);
        Assert.Equal(0, committed.Imported);
        Assert.Equal(1, committed.RecordAssociations?.Imported);
        Assert.Equal(1, (await handler.Handle(full, ct)).RecordAssociations?.Skipped);
        Assert.Equal(2, await context.Terms.CountAsync(ct));
        Assert.Single(await context.TermRelationVersions.ToListAsync(ct));
    }
}
