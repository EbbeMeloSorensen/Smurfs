using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies the term creation contract and persistence on migrated SQLite.
/// </summary>
public sealed class CreateTermTests
{
    /// <summary>
    /// Rejects missing names and fields controlled by the server.
    /// </summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"name":"Atlas","recordedAt":"2020-01-01T00:00:00Z"}""")]
    [InlineData("""{"name":"Atlas","validFrom":"2020-01-01"}""")]
    public void RejectsInvalidBody(string body)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CreateTerm.Command>(body, JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Checks that blank names create no rows and a valid request commits one linked pair.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("A collection of maps")]
    public async Task CreatesTermAndInitialVersion(string? description)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var handler = new CreateTerm.Handler(new UnitOfWorkFactory(
            scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>()));
        var ct = CancellationToken.None;

        var invalid = await handler.Handle(new CreateTerm.Command { Name = "  " }, ct);
        Assert.False(invalid.IsSuccess);
        Assert.False(await context.Terms.AnyAsync(ct));
        Assert.False(await context.TermVersions.AnyAsync(ct));

        var result = await handler.Handle(new CreateTerm.Command { Name = " Atlas ", Description = description }, ct);
        Assert.True(result.IsSuccess);
        var term = await context.Terms.SingleAsync(ct);
        var version = await context.TermVersions.SingleAsync(ct);
        Assert.Equal(term.Id, result.Value);
        Assert.Equal(term.Id, version.TermId);
        Assert.Equal(term.CreatedAt, version.RecordedAt);
        Assert.Equal(DateTimeOffset.MaxValue, version.SupersededAt);
        Assert.Equal("Atlas", version.Name);
        Assert.Equal(description, version.Description);
    }
}
