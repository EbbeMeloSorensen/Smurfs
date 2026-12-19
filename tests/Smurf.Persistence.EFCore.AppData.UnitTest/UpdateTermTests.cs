using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises glossary updates using the migrated SQLite store.
/// </summary>
public sealed class UpdateTermTests
{
    /// <summary>
    /// Checks validation, version conflicts, historical visibility and deletion.
    /// </summary>
    [Fact]
    public async Task ReplacesCurrentTermAndPreservesEarlierKnowledge()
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
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        var create = new CreateTerm.Handler(factory);
        var created = await create.Handle(new CreateTerm.Command
        {
            Name = "Atlas",
            Description = "Maps",
            Category = "Geography",
            Source = "Catalogue"
        }, ct);
        var reads = new TermReadService(context);
        var first = await reads.FindAsync(created.Value, ct);
        Assert.NotNull(first);
        var handler = new UpdateTerm.Handler(factory);

        Task<UpdateTerm.Outcome> Update(Guid archiveId, string name, string? description = null)
        {
            var content = new UpdateTerm.TermRequest { ExpectedArchiveId = archiveId, Name = name, Description = description };
            return handler.Handle(new UpdateTerm.Command(first.Id, content), ct);
        }

        Assert.NotNull((await Update(Guid.Empty, "New")).Error);
        Assert.NotNull((await Update(first.ArchiveId, " ")).Error);
        Assert.NotNull((await Update(first.ArchiveId, " Atlas ", "Maps")).Error);
        var result = await Update(first.ArchiveId, " World atlas ", "Maps");
        Assert.NotNull(result.Version);
        Assert.Equal(first.Id, result.Version.Id);
        Assert.NotEqual(first.ArchiveId, result.Version.ArchiveId);
        Assert.True((await Update(first.ArchiveId, "Stale")).Conflict);
        var second = await reads.FindAsync(first.Id, ct);
        Assert.NotNull(second);
        Assert.Equal("World atlas", second.Name);
        Assert.Equal(result.Version.ArchiveId, second.ArchiveId);
        Assert.Equal(first.ArchiveId, (await reads.FindAsync(first.Id, ct, second.RecordedAt.AddTicks(-1)))?.ArchiveId);
        Assert.Equal(second.ArchiveId, (await reads.FindAsync(first.Id, ct, second.RecordedAt))?.ArchiveId);

        var cleared = await Update(second.ArchiveId, second.Name);
        Assert.NotNull(cleared.Version);
        var latest = await reads.FindAsync(first.Id, ct);
        Assert.NotNull(latest);
        Assert.Null(latest.Description);
        Assert.Equal("Geography", latest.Category);
        Assert.Equal("Catalogue", latest.Source);

        async Task<TermDto> EditMetadata(Guid archiveId, string fields)
        {
            var json = $$"""{"expectedArchiveId":"{{archiveId}}","name":"World atlas",{{fields}}}""";
            var request = JsonSerializer.Deserialize<UpdateTerm.TermRequest>(json, JsonSerializerOptions.Web);
            Assert.NotNull(request);
            var outcome = await handler.Handle(new UpdateTerm.Command(first.Id, request), ct);
            Assert.NotNull(outcome.Version);
            var saved = await reads.FindAsync(first.Id, ct);
            Assert.NotNull(saved);
            return saved;
        }

        var categorized = await EditMetadata(latest.ArchiveId, "\"category\":\"Reference\"");
        Assert.Equal("Reference", categorized.Category);
        Assert.Equal("Catalogue", categorized.Source);
        var sourced = await EditMetadata(categorized.ArchiveId, "\"source\":\"Library\"");
        Assert.Equal("Library", sourced.Source);
        var page = await reads.GetAsOfPageAsync(sourced.RecordedAt, 1, 10, ct);
        var row = Assert.Single(page);
        Assert.Equal("Reference", row.Category);
        Assert.Equal("Library", row.Source);
        var empty = await EditMetadata(sourced.ArchiveId, "\"category\":null,\"source\":null");
        Assert.Null(empty.Category);
        Assert.Null(empty.Source);
        var historical = await reads.FindAsync(first.Id, ct, latest.RecordedAt);
        Assert.NotNull(historical);
        Assert.Equal("Geography", historical.Category);
        Assert.Equal("Catalogue", historical.Source);

        await using var unit = factory.CreateUnitOfWork();
        Assert.True(await unit.Terms.SoftDeleteAsync(first.Id, DateTimeOffset.UtcNow, ct));
        Assert.True((await Update(latest.ArchiveId, "Deleted")).MissingTerm);
        Assert.Equal(6, await context.TermVersions.CountAsync(ct));
    }
}
