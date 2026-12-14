using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies creation against the migrated SQLite AppData model.
/// </summary>
public sealed class CreatePersonTests
{
    /// <summary>
    /// Rejects a relation request posted to the person creation route.
    /// </summary>
    [Fact]
    public void CreatePerson_RejectsRelationFields()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        const string body = """
            {"validFrom":"2000-01-01","description":"is a parent of",
             "subjectPersonId":"00000000-0000-0000-0000-000000000001",
             "objectPersonId":"00000000-0000-0000-0000-000000000002"}
            """;
        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CreatePerson.Command>(body, options));
        Assert.Equal("$.subjectPersonId", error.Path);
    }

    /// <summary>
    /// Creates a linked pair with an explicit or default start date and rejects an inverted range.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreatePerson_PersistsInitialVersionAndRejectsInvertedDates(bool explicitStart)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();

        var handler = new CreatePerson.Handler(new UnitOfWorkFactory(
            scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>()));
        var validFrom = new DateOnly(2020, 1, 1);
        var rejected = await handler.Handle(new CreatePerson.Command
        {
            ValidFrom = validFrom,
            ValidTo = validFrom.AddDays(-1)
        }, CancellationToken.None);

        Assert.False(rejected.IsSuccess);
        Assert.Empty(await context.People.ToListAsync());
        Assert.Empty(await context.PersonVersions.ToListAsync());

        var omittedStart = JsonSerializer.Deserialize<CreatePerson.Command>("{}",
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(omittedStart);
        Assert.Null(omittedStart.ValidFrom);

        var end = validFrom.AddYears(1);
        var start = explicitStart ? validFrom : (DateOnly?) null;
        foreach (var request in new CreatePerson.Command[]
        {
            new() { ValidFrom = start, LatestPossibleBirthDate = validFrom.AddDays(-1) },
            new() { ValidFrom = start, EarliestPossibleDeathDate = validFrom.AddDays(-1) },
            new() { ValidFrom = validFrom, ValidTo = end, LatestPossibleBirthDate = end },
            new() { ValidFrom = validFrom, ValidTo = end, EarliestPossibleDeathDate = end.AddDays(1) }
        })
        {
            Assert.False((await handler.Handle(request, CancellationToken.None)).IsSuccess);
        }

        Assert.Empty(await context.People.ToListAsync());

        var created = await handler.Handle(new CreatePerson.Command
        {
            ValidFrom = explicitStart ? validFrom : null,
            FirstName = "Ada",
            Gender = Gender.Other,
            Category = "Example category",
            Description = "Example description",
            ValidTo = explicitStart ? end : DateOnly.MaxValue,
            LatestPossibleBirthDate = explicitStart ? validFrom : null,
            EarliestPossibleDeathDate = explicitStart ? end : null
        }, CancellationToken.None);

        Assert.True(created.IsSuccess);
        var person = await context.People.SingleAsync();
        var version = await context.PersonVersions.SingleAsync();
        Assert.Equal(created.Value, person.Id);
        Assert.Equal(person.Id, version.PersonId);
        Assert.NotEqual(Guid.Empty, version.ArchiveId);
        Assert.Equal(person.CreatedAt, version.RecordedAt);
        Assert.Equal(TimeSpan.Zero, version.RecordedAt.Offset);
        Assert.Equal(DateTimeOffset.MaxValue, version.SupersededAt);
        Assert.Equal(explicitStart ? validFrom : DateOnly.FromDateTime(version.RecordedAt.UtcDateTime),
            version.ValidFrom);
        Assert.Equal(explicitStart ? end : DateOnly.MaxValue, version.ValidTo);
        Assert.Equal("Ada", version.FirstName);
        Assert.Equal(Gender.Other, version.Gender);
        Assert.Equal("Example category", version.Category);
        Assert.Equal("Example description", version.Description);
        Assert.Equal(explicitStart ? validFrom : null, version.LatestPossibleBirthDate);
        Assert.Equal(explicitStart ? end : null, version.EarliestPossibleDeathDate);
    }
}
