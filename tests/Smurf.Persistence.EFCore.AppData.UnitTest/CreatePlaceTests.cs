using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Verifies the place creation contract and persistence on migrated SQLite.
/// </summary>
public sealed class CreatePlaceTests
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
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CreatePlace.Command>(body, JsonSerializerOptions.Web));
    }

    /// <summary>
    /// Checks that blank names and invalid coordinates create no rows and a valid request commits one linked pair.
    /// </summary>
    [Theory]
    [InlineData(null, null)]
    [InlineData(55.6761, 12.5683)]
    [InlineData(-90d, null)]
    [InlineData(null, 180d)]
    [InlineData(90d, -180d)]
    public async Task CreatesPlaceAndInitialVersion(double? latitude, double? longitude)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddAppDataPersistence<SqliteDataContext>(options => options.UseSqlite(connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        await context.Database.MigrateAsync();
        var handler = new CreatePlace.Handler(new UnitOfWorkFactory(
            scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>()));
        var ct = CancellationToken.None;

        var invalid = await handler.Handle(new CreatePlace.Command { Name = "  " }, ct);
        Assert.False(invalid.IsSuccess);
        foreach (var command in new[]
        {
            new CreatePlace.Command { Name = "Atlas", Latitude = -91 },
            new CreatePlace.Command { Name = "Atlas", Latitude = 91 },
            new CreatePlace.Command { Name = "Atlas", Longitude = -181 },
            new CreatePlace.Command { Name = "Atlas", Longitude = 181 }
        })
        {
            Assert.False((await handler.Handle(command, ct)).IsSuccess);
        }

        Assert.False(await context.Places.AnyAsync(ct));
        Assert.False(await context.PlaceVersions.AnyAsync(ct));

        var result = await handler.Handle(new CreatePlace.Command
        {
            Name = " Atlas ",
            Latitude = latitude,
            Longitude = longitude
        }, ct);
        Assert.True(result.IsSuccess);
        var place = await context.Places.SingleAsync(ct);
        var version = await context.PlaceVersions.SingleAsync(ct);
        Assert.Equal(place.Id, result.Value);
        Assert.Equal(place.Id, version.PlaceId);
        Assert.Equal(place.CreatedAt, version.RecordedAt);
        Assert.Equal(DateTimeOffset.MaxValue, version.SupersededAt);
        Assert.Equal("Atlas", version.Name);
        Assert.Equal(latitude, version.Latitude);
        Assert.Equal(longitude, version.Longitude);
    }
}
